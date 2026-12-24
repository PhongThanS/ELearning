using System.Collections.Concurrent;
using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Application.Submissions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace ELearning.ApiTests.Attempts;

/// <summary>API với bộ gửi SMTP thật nối tới máy chủ mail giả; test đổi chế độ gửi và tự chạy từng vòng worker.</summary>
public sealed class EmailApiFactory : ApiFactory
{
    public const string SmtpPassword = "mat-khau-smtp-gia";

    public FakeSmtpServer Smtp { get; } = new();

    public MutableEmailOptions Email { get; } = new();

    public LogSink Logs { get; } = new();

    public void UseMode(string mode, string? port = null) => Email.Value = new EmailOptions
    {
        Mode = mode,
        Host = "127.0.0.1",
        Port = port ?? Smtp.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Security = "NONE",
        From = "no-reply@example.test",
        Password = SmtpPassword,
        WorkerEnabled = false,
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        UseMode("SMTP");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IOptions<EmailOptions>>(Email);
            // Serilog mặc định ghi qua Log.Logger tĩnh, host test khác chạy song song sẽ chiếm mất: host này dùng logger riêng
            services.RemoveAll<ILoggerFactory>();
            services.AddSingleton<ILoggerFactory>(_ => new SerilogLoggerFactory(
                new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(Logs).CreateLogger(), dispose: true));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Smtp.Dispose();
        }
    }

    public sealed class MutableEmailOptions : IOptions<EmailOptions>
    {
        public EmailOptions Value { get; set; } = new();
    }

    public sealed class LogSink : ILogEventSink
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public IReadOnlyCollection<string> Lines => _lines;

        public void Emit(LogEvent logEvent) =>
            _lines.Enqueue(logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture) + " " + logEvent.Exception);
    }
}

/// <summary>Email bài nộp cho giáo viên chủ nhiệm (D-80; AC-520 tới AC-525).</summary>
public class SubmissionEmailFlowTests(EmailApiFactory factory) : IClassFixture<EmailApiFactory>, IDisposable
{
    private const string EssayText = "BAI-LAM-RIENG: đặt x = 60";

    private sealed record AttemptRow(Guid AttemptId, string? EmailStatus, string? EmailErrorCode);

    private sealed record ResendResult(string EmailStatus, int QueuedCount);

    private sealed record Setup(AttemptTestKit Kit, HttpClient Student, Guid StudentId, string StudentName, Guid TeacherId, string TeacherEmail, Guid ClassId);

    public void Dispose()
    {
        // Mỗi test bắt đầu với máy chủ mail nhận thư bình thường
        factory.UseMode("SMTP");
        factory.Smtp.RejectRecipient = null;
        GC.SuppressFinalize(this);
    }

    private async Task<Setup> SetupAsync(params string[] teacherPermissions)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, teacherId, email) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, teacherPermissions);
        var (student, studentId, name) = await kit.CreateStudentAsync();
        var classId = await EssaySubmissionKit.CreateClassAsync(kit, "2K11T1", teacherId, studentId);
        return new Setup(kit, student, studentId, name, teacherId, email, classId);
    }

    private static Task<ExamDetail> ExamAsync(Setup s, string kind = "GRADED", Guid[]? classIds = null) => s.Kit.CreatePublishedExamAsync(
        kind: kind, extraQuestions: [EssaySubmissionKit.Essay()], accessMode: "ASSIGNED", assignClassroomIds: classIds ?? [s.ClassId]);

    private static async Task<Guid> SubmitAsync(Setup s, ExamDetail exam, int images = 0, int imageBytes = 2000)
    {
        var attempt = await AttemptTestKit.StartAsync(s.Student, exam.Id);
        var essay = attempt.Questions.Single(q => q.Type == "ESSAY");
        await AttemptTestKit.SaveAsync(s.Student, attempt, attempt.Questions.Where(q => q.Type != "ESSAY").OrderBy(q => q.Order)
            .Select((q, i) => AttemptTestKit.Merge(AttemptTestKit.CorrectAnswers[i], q.Id, 1))
            .Append(AttemptTestKit.Merge(new { answerText = EssayText }, essay.Id, 1)));
        for (var i = 0; i < images; i++)
        {
            await EssaySubmissionKit.UploadAsync(s.Student, attempt.AttemptId, essay.Id, EssaySubmissionKit.Jpeg(imageBytes));
        }

        var (response, _) = await s.Student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return attempt.AttemptId;
    }

    private async Task RunAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISubmissionEmailService>().RunOnceAsync(CancellationToken.None);
    }

    private async Task<List<SubmissionEmail>> EmailsAsync(Guid attemptId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().SubmissionEmails.AsNoTracking()
            .Where(e => e.AttemptId == attemptId).ToListAsync();
    }

    private static Task<(HttpResponseMessage Response, Envelope<ResendResult> Body)> ResendAsync(HttpClient client, Guid attemptId) =>
        client.PostJsonAsync<ResendResult>($"/api/admin/attempts/{attemptId}/submission-email/resend");

    private static string Markdown(MimeMessage message)
    {
        var file = message.Attachments.OfType<MimePart>().Single(a => a.FileName!.EndsWith(".md", StringComparison.Ordinal));
        using var content = new MemoryStream();
        file.Content!.DecodeTo(content);
        return System.Text.Encoding.UTF8.GetString(content.ToArray());
    }

    [Fact]
    public async Task Each_homeroom_teacher_gets_one_email_and_never_twice()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        // Lớp khác học sinh đang học nhưng đề không gán cho lớp đó; lớp thứ hai được gán có chủ nhiệm riêng
        var (_, otherId, otherEmail) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit);
        await EssaySubmissionKit.CreateClassAsync(s.Kit, "Lớp không gán", otherId, s.StudentId);
        var (_, secondId, secondEmail) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit);
        var secondClass = await EssaySubmissionKit.CreateClassAsync(s.Kit, "2K11T2", secondId, s.StudentId);
        var exam = await ExamAsync(s, classIds: [s.ClassId, secondClass]);

        var attemptId = await SubmitAsync(s, exam, images: 2);
        await s.Student.PostJsonAsync<object>($"/api/student/attempts/{attemptId}/submit");
        await Task.WhenAll(RunAsync(), RunAsync());
        await RunAsync();

        factory.Smtp.To(secondEmail).Should().ContainSingle();
        factory.Smtp.To(otherEmail).Should().BeEmpty();
        var message = factory.Smtp.To(s.TeacherEmail).Should().ContainSingle().Subject;
        message.Subject.Should().StartWith("[SClass] Bài nộp: Học Viên Thi (2K11T1) — ");
        message.From.Mailboxes.Single().Address.Should().Be("no-reply@example.test");
        message.TextBody.Should().Contain("Điểm phần tự động chấm: 6 / 6").And.Contain("câu 6: 2")
            .And.Contain($"http://localhost:5173/admin/exams/{exam.Id}/results?tab=essays");
        WebUtility.HtmlDecode(message.HtmlBody).Should().Contain("Thầy/cô Cô Giáo thân mến");
        message.Attachments.Select(a => ((MimePart)a).FileName).Should()
            .HaveCount(3).And.Contain(["cau6_trang1.jpg", "cau6_trang2.jpg"]).And.Contain(f => f.StartsWith($"ket-qua_{s.StudentName}_"));
        var md = Markdown(message);
        md.Should().Contain("| 1 | B | B | ✓ Đúng |").And.Contain("| 2 | A, C | A, C | ✓ Đúng |").And.Contain("cau6_trang1.jpg, cau6_trang2.jpg")
            .And.Contain($"> {EssayText}").And.Contain("chờ giáo viên chấm (tối đa 3 điểm)");
        (await EmailsAsync(attemptId)).Should().HaveCount(2).And.OnlyContain(e => e.Status == SubmissionEmailStatus.Sent && e.SentAt != null);

        var (_, attempts) = await s.Kit.Admin.GetJsonAsync<Paged<AttemptRow>>($"/api/admin/exams/{exam.Id}/attempts");
        attempts.Data!.Items.Single().EmailStatus.Should().Be("SENT");
        var (again, _) = await ResendAsync(s.Kit.Admin, attemptId);
        again.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "đã gửi thì không gửi lại");
    }

    [Fact]
    public async Task Expired_attempt_is_reported_but_practice_and_cancelled_ones_are_not()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        var practice = await SubmitAsync(s, await ExamAsync(s, kind: "PRACTICE"));
        var cancelled = await SubmitAsync(s, await ExamAsync(s));
        await s.Kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{cancelled}/cancel", new { reason = "Thi hộ" });
        var forced = await AttemptTestKit.StartAsync(s.Student, (await ExamAsync(s)).Id);
        await s.Kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{forced.AttemptId}/force-submit", new { reason = "Hết giờ" });

        await RunAsync();

        (await EmailsAsync(practice)).Should().BeEmpty();
        (await EmailsAsync(cancelled)).Should().BeEmpty();
        (await EmailsAsync(forced.AttemptId)).Should().ContainSingle().Which.Status.Should().Be(SubmissionEmailStatus.Sent);
        factory.Smtp.To(s.TeacherEmail).Should().ContainSingle().Which.TextBody.Should().Contain("(hệ thống tự nộp)").And.Contain("Đã trả lời: 0/6 câu");
    }

    [Fact]
    public async Task Attempt_cancelled_while_waiting_is_skipped()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        factory.Smtp.RejectRecipient = "451 thử lại sau";
        var attemptId = await SubmitAsync(s, await ExamAsync(s));
        await RunAsync();
        await s.Kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{attemptId}/cancel", new { reason = "Thi hộ" });

        factory.Smtp.RejectRecipient = null;
        factory.Time.Advance(TimeSpan.FromMinutes(1));
        await RunAsync();

        (await EmailsAsync(attemptId)).Single().Should().Match<SubmissionEmail>(e => e.Status == SubmissionEmailStatus.Skipped && e.ErrorCode == "ATTEMPT_CANCELLED");
        factory.Smtp.To(s.TeacherEmail).Should().BeEmpty();
    }

    [Fact]
    public async Task Class_without_a_teacher_is_skipped_and_can_be_resent_later()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, name) = await kit.CreateStudentAsync();
        var classId = await EssaySubmissionKit.CreateClassAsync(kit, "Lớp mới", null, studentId);
        var s = new Setup(kit, student, studentId, name, Guid.Empty, "", classId);
        var exam = await ExamAsync(s);
        var attemptId = await SubmitAsync(s, exam);
        await RunAsync();
        await RunAsync();

        (await EmailsAsync(attemptId)).Should().ContainSingle()
            .Which.Should().Match<SubmissionEmail>(e => e.Status == SubmissionEmailStatus.Skipped && e.ErrorCode == "NO_RECIPIENT" && e.RecipientUserId == null);
        var (none, noneBody) = await ResendAsync(kit.Admin, attemptId);
        (none.StatusCode, noneBody.Errors.Single().Code).Should().Be((HttpStatusCode.UnprocessableEntity, "EMAIL_NO_RECIPIENT"));

        var (teacher, teacherId, email) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.AttemptView);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Database
                .ExecuteSqlAsync($"""UPDATE "Classrooms" SET "HomeroomTeacherId" = {teacherId} WHERE "Id" = {classId}""");
        }

        (await ResendAsync(teacher, attemptId)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "gửi lại cần Attempt.Grade");
        var (resent, body) = await ResendAsync(kit.Admin, attemptId);
        (resent.StatusCode, body.Data).Should().Be((HttpStatusCode.OK, new ResendResult("PENDING", 1)));
        await RunAsync();

        factory.Smtp.To(email).Should().ContainSingle();
        var (_, attempts) = await kit.Admin.GetJsonAsync<Paged<AttemptRow>>($"/api/admin/exams/{exam.Id}/attempts");
        attempts.Data!.Items.Single().EmailStatus.Should().Be("SENT");
    }

    /// <summary>AC-14 (D-90): gửi lại email chỉ trong lớp mình chủ nhiệm.</summary>
    [Fact]
    public async Task Only_the_homeroom_teacher_of_the_student_can_resend()
    {
        var s = await SetupAsync(Permissions.AttemptGrade);
        var (own, ownId, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptGrade);
        await EssaySubmissionKit.CreateClassAsync(s.Kit, "Lớp thứ hai của em", ownId, s.StudentId);
        var (other, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptGrade);
        factory.Smtp.RejectRecipient = "550 không nhận";
        var attemptId = await SubmitAsync(s, await ExamAsync(s));
        await RunAsync();
        (await EmailsAsync(attemptId)).Single().Status.Should().Be(SubmissionEmailStatus.Failed);

        var (hidden, body) = await ResendAsync(other, attemptId);
        (hidden.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.NotFound, "ATTEMPT_NOT_FOUND"));
        (await EmailsAsync(attemptId)).Single().Status.Should().Be(SubmissionEmailStatus.Failed);
        (await ResendAsync(own, attemptId)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Exam_not_assigned_by_class_goes_to_every_current_homeroom_teacher_except_locked_ones()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        var (_, lockedId, lockedEmail) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit);
        await EssaySubmissionKit.CreateClassAsync(s.Kit, "Lớp chủ nhiệm nghỉ", lockedId, s.StudentId);
        await s.Kit.Admin.PostJsonAsync<object>("/api/users/bulk-status", new { userIds = new[] { lockedId }, isActive = false, reason = "Nghỉ việc" });
        var exam = await s.Kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()]);

        await SubmitAsync(s, exam);
        await RunAsync();

        factory.Smtp.To(s.TeacherEmail).Should().ContainSingle();
        factory.Smtp.To(lockedEmail).Should().BeEmpty();
    }

    [Fact]
    public async Task Images_over_15_megabytes_are_left_out_with_a_note()
    {
        var s = await SetupAsync(Permissions.AttemptView);

        await SubmitAsync(s, await ExamAsync(s), images: 2, imageBytes: 8 * 1024 * 1024);
        await RunAsync();

        var message = factory.Smtp.To(s.TeacherEmail).Should().ContainSingle().Subject;
        message.Attachments.Should().ContainSingle();
        message.TextBody.Should().Contain("Xem ảnh trên hệ thống").And.Contain("Tự luận: 2 ảnh");
        Markdown(message).Should().Contain("**Câu 6:** 2 ảnh").And.NotContain("trang1.jpg");
    }

    [Fact]
    public async Task Teacher_without_attempt_view_gets_identical_mail_whatever_the_right_answers_are()
    {
        // Có Attempt.Grade và Result.View vẫn không đủ quyền xem đáp án
        var s = await SetupAsync(Permissions.AttemptGrade, Permissions.ResultView);
        ExamDetail[] exams = [await KeyedExamAsync(s, first: true), await KeyedExamAsync(s, first: false)];
        var texts = new List<string>();
        foreach (var exam in exams)
        {
            var attempt = await AttemptTestKit.StartAsync(s.Student, exam.Id);
            Guid Id(string type) => attempt.Questions.Single(q => q.Type == type).Id;
            var (saved, body) = await AttemptTestKit.SaveAsync(s.Student, attempt,
            [
                AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, Id("SINGLE_CHOICE"), 1),
                AttemptTestKit.Merge(new { answerText = "{\"A\":true,\"B\":false,\"C\":true}" }, Id("TRUE_FALSE"), 1),
                AttemptTestKit.Merge(new { answerText = "12" }, Id("FILL_IN"), 1),
                AttemptTestKit.Merge(new { answerText = EssayText }, Id("ESSAY"), 1),
            ]);
            saved.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Code)));
            await EssaySubmissionKit.UploadAsync(s.Student, attempt.AttemptId, Id("ESSAY"), EssaySubmissionKit.Png);
            await s.Student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
            await RunAsync();

            var message = factory.Smtp.To(s.TeacherEmail).Last();
            message.Subject.Should().EndWith(exam.Name);
            var all = string.Join("\n---\n", [message.Subject, message.TextBody, WebUtility.HtmlDecode(message.HtmlBody), Markdown(message), .. message.Attachments.Select(a => ((MimePart)a).FileName)]);
            texts.Add(all.Replace(exam.Name, "ĐỀ", StringComparison.Ordinal).Replace(exam.Id.ToString(), "ID", StringComparison.Ordinal));
        }

        texts[0].Should().Be(texts[1], "hai đề chỉ khác đáp án đúng");
        texts[0].Should().Contain("| Đ | S | Đ | — |").And.Contain("Đã trả lời: 4/4 câu").And.Contain("cau4_trang1.png").And.Contain("bai-lam_")
            .And.NotContainAny("✓", "✗", "Đáp án", "Điểm", "điểm", "câu đúng", "LOIGIAI-MAU");
    }

    private static Task<ExamDetail> KeyedExamAsync(Setup s, bool first) => s.Kit.CreatePublishedExamAsync(
        name: first ? "Đề khóa một" : "Đề khóa hai",
        accessMode: "ASSIGNED",
        assignClassroomIds: [s.ClassId],
        questions:
        [
            new
            {
                content = "Chọn một", questionType = "SINGLE_CHOICE",
                options = new[] { new { content = "A", isCorrect = !first }, new { content = "B", isCorrect = first } },
            },
            new
            {
                content = "Xét mệnh đề", questionType = "TRUE_FALSE",
                options = new[]
                {
                    new { optionCode = "A", content = "a", isCorrect = first }, new { optionCode = "B", content = "b", isCorrect = !first },
                    new { optionCode = "C", content = "c", isCorrect = first }, new { optionCode = "D", content = "d", isCorrect = !first },
                },
            },
            new { content = "Tính", questionType = "FILL_IN", answerDataType = "NUMBER", correctAnswerNumber = first ? 12 : 13 },
            EssaySubmissionKit.Essay(),
        ]);

    [Fact]
    public async Task Temporary_errors_follow_the_retry_schedule_then_fail_and_can_be_resent()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        factory.Smtp.RejectRecipient = $"451 4.3.0 <{s.TeacherEmail}> thử lại sau";
        var attemptId = await SubmitAsync(s, await ExamAsync(s));

        await RunAsync();
        foreach (var (minutes, tries) in new[] { (1, 2), (5, 3), (15, 4), (60, 5) })
        {
            (await EmailsAsync(attemptId)).Single().Status.Should().Be(SubmissionEmailStatus.Pending);
            factory.Time.Advance(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
            await RunAsync();
            (await EmailsAsync(attemptId)).Single().Tries.Should().Be(tries - 1, "chưa tới hạn thử lại");
            factory.Time.Advance(TimeSpan.FromSeconds(1));
            await RunAsync();
            (await EmailsAsync(attemptId)).Single().Tries.Should().Be(tries);
        }

        (await EmailsAsync(attemptId)).Single().Should().Match<SubmissionEmail>(e => e.Status == SubmissionEmailStatus.Failed && e.ErrorCode == "RECIPIENT_REJECTED");
        factory.Smtp.RejectRecipient = null;
        var admin = factory.CreateHttpsClient();
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        (await ResendAsync(admin, attemptId)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        await RunAsync();

        factory.Smtp.To(s.TeacherEmail).Should().ContainSingle();
        factory.Logs.Lines.Should().NotBeEmpty("phải thu được log thì khẳng định bên dưới mới có nghĩa");
        string.Join('\n', factory.Logs.Lines).Should().NotContain(EssayText).And.NotContain(s.TeacherEmail).And.NotContain(EmailApiFactory.SmtpPassword);
    }

    [Fact]
    public async Task Interrupted_send_is_reported_instead_of_sent_again()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        factory.Smtp.RejectRecipient = "451 thử lại sau";
        var attemptId = await SubmitAsync(s, await ExamAsync(s));
        await RunAsync();
        factory.Smtp.RejectRecipient = null;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            // Tiến trình trước chết khi đang gửi
            await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Database
                .ExecuteSqlAsync($"""UPDATE "SubmissionEmails" SET "Status" = 'SENDING' WHERE "AttemptId" = {attemptId}""");
        }

        factory.Time.Advance(TimeSpan.FromMinutes(11));
        await RunAsync();

        (await EmailsAsync(attemptId)).Single().Should().Match<SubmissionEmail>(e => e.Status == SubmissionEmailStatus.Failed && e.ErrorCode == "INTERRUPTED");
        factory.Smtp.To(s.TeacherEmail).Should().BeEmpty();
    }

    [Fact]
    public async Task Log_mode_writes_one_masked_line_and_opens_no_connection()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        factory.UseMode("LOG");
        var connections = factory.Smtp.Connections;
        var attemptId = await SubmitAsync(s, await ExamAsync(s), images: 1);

        await RunAsync();
        await RunAsync();

        var line = factory.Logs.Lines.Should().ContainSingle(l => l.Contains(attemptId.ToString()) && l.Contains("chỉ ghi log")).Subject;
        line.Should().Contain("FULL").And.Contain("***@example.test").And.Contain("2 file đính kèm").And.NotContain(s.TeacherEmail).And.NotContain(EssayText);
        (await EmailsAsync(attemptId)).Single().Should().Match<SubmissionEmail>(e => e.Status == SubmissionEmailStatus.Skipped && e.ErrorCode == "LOG_ONLY");

        factory.UseMode("SMTP");
        await RunAsync();
        factory.Smtp.Connections.Should().Be(connections, "dòng LOG_ONLY không tự gửi khi chuyển sang SMTP");
    }

    [Theory]
    [InlineData("OFF", null)]
    [InlineData("", null)]
    [InlineData("SMTP", "không phải số")]
    public async Task Off_or_misconfigured_creates_no_rows_and_submitting_still_works(string mode, string? port)
    {
        var s = await SetupAsync(Permissions.AttemptView);
        factory.UseMode(mode, port);
        var attemptId = await SubmitAsync(s, await ExamAsync(s));

        await RunAsync();

        (await EmailsAsync(attemptId)).Should().BeEmpty();
        var (resend, body) = await ResendAsync(s.Kit.Admin, attemptId);
        (resend.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.UnprocessableEntity, "EMAIL_NOT_ENABLED"));
    }

    [Fact]
    public async Task Unreachable_server_keeps_the_mail_in_the_queue()
    {
        var s = await SetupAsync(Permissions.AttemptView);
        using (var closed = new FakeSmtpServer())
        {
            factory.UseMode("SMTP", closed.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var attemptId = await SubmitAsync(s, await ExamAsync(s));
        await RunAsync();

        (await EmailsAsync(attemptId)).Single().Should().Match<SubmissionEmail>(e => e.Status == SubmissionEmailStatus.Pending && e.ErrorCode == "SMTP_UNAVAILABLE");
    }
}
