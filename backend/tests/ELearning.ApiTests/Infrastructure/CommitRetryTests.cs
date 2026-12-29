using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClosedXML.Excel;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;
using ELearning.ApiTests.Videos;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Infrastructure;

/// <summary>
/// CS-103: database lỗi tạm thời đúng lúc commit thì EF chạy lại cả khối. Server báo thành công thì dữ liệu phải có thật trong database.
/// </summary>
public class CommitRetryTests(ProbedApiFactory factory) : IClassFixture<ProbedApiFactory>
{
    [Fact]
    public async Task Saved_answer_is_really_stored()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var question = attempt.Questions.Single(q => q.Order == 1);

        factory.Commits.FailOnce();
        var (response, body) = await AttemptTestKit.SaveAsync(
            student, attempt, [AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, question.Id, 1)]);

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Data!.Answers.Should().ContainSingle().Which.Should().Be(new SavedAnswer(question.Id, true, 1));
        var (_, reloaded) = await student.GetJsonAsync<AttemptView>($"/api/student/attempts/{attempt.AttemptId}");
        var stored = reloaded.Data!.Questions.Single(q => q.Id == question.Id).Answer;
        stored.SelectedOptions.Should().Equal("B");
        stored.ClientSeq.Should().Be(1);
    }

    [Fact]
    public async Task Submitted_attempt_is_really_submitted_once()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await AttemptTestKit.SaveAllCorrectAsync(student, attempt);

        factory.Commits.FailOnce();
        var (response, body) = await student.PostJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/submit");

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK, Codes(body));
        body.Data!.TotalScore.Should().Be(6m);
        var stored = await DetailAsync(kit, attempt.AttemptId);
        (stored.Status, stored.TotalScore, stored.GradingRevision).Should().Be(("SUBMITTED", 6m, 1));
        (await AuditCountAsync("ATTEMPT_SUBMITTED", attempt.AttemptId)).Should().Be(1);
    }

    [Fact]
    public async Task Extension_is_applied_exactly_once()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);

        factory.Commits.FailOnce();
        var (response, body) = await kit.Admin.PostJsonAsync<AdminAttemptDetail>(
            $"/api/admin/attempts/{attempt.AttemptId}/extend", new { minutes = 10, reason = "Mất điện" });

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK, Codes(body));
        (await DetailAsync(kit, attempt.AttemptId)).ExpiredAt.Should().Be(attempt.ExpiredAt.AddMinutes(10));
    }

    [Theory]
    [InlineData(0)] // lưu đáp án mới
    [InlineData(1)] // lô chấm lại
    public async Task Answer_key_correction_really_regrades(int failedCommit)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await AttemptTestKit.SaveAllCorrectAsync(student, attempt);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var versionUrl = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await kit.Admin.GetJsonAsync<VersionDetail>(versionUrl)).Body.Data!.Questions.Single(q => q.Order == 1);

        factory.Commits.FailOnce(skip: failedCommit);
        var (response, body) = await kit.Admin.PostJsonAsync<RegradeSummary>(
            $"{versionUrl}/questions/{question.Id}/answer-key", new { correctOptionCodes = new[] { "A" }, reason = "Đáp án sai" });

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK, Codes(body));
        body.Data!.ChangedResults.Should().Be(1);
        var stored = await DetailAsync(kit, attempt.AttemptId);
        (stored.TotalScore, stored.GradingRevision).Should().Be((5m, 2));
    }

    [Fact]
    public async Task Manual_grade_is_really_stored()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()]);
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var essay = attempt.Questions.Single(q => q.Type == "ESSAY");
        await AttemptTestKit.SaveAsync(student, attempt, [AttemptTestKit.Merge(new { answerText = "Bài làm" }, essay.Id, 1)]);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        factory.Commits.FailOnce();
        var (response, body) = await kit.Admin.PostJsonAsync<object>(
            $"/api/admin/attempts/{attempt.AttemptId}/questions/{essay.Id}/manual-grade", new { score = 2.5, comment = "Tốt" });

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK, Codes(body));
        (await DetailAsync(kit, attempt.AttemptId)).TotalScore.Should().Be(2.5m);
        (await AuditCountAsync("ANSWER_MANUALLY_GRADED")).Should().Be(1, "lần chạy hỏng không để lại dòng nhật ký");
    }

    [Fact]
    public async Task Deleted_exam_is_really_gone()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [studentId]);
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        factory.Commits.FailOnce();
        var (response, body) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}?force=true");

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, Codes(body));
        (await kit.Admin.GetJsonAsync<object>($"/api/exams/{exam.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Đề được nạp trước transaction: lần chạy lại vừa phải gán học viên, vừa phải hủy lượt cũ.</summary>
    [Fact]
    public async Task Video_practice_really_assigns_and_restarts()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, otherId, _) = await kit.CreateStudentAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(kind: "PRACTICE", accessMode: "ASSIGNED", assignUserIds: [otherId]);
        var (_, video) = await kit.Admin.PostJsonAsync<VideoWithPracticeView>("/api/videos", new
        {
            title = ApiClientExtensions.UniqueName("Bài "),
            videoUrl = "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            practiceExamIds = new[] { exam.Id },
        });
        var url = $"/api/student/videos/{video.Data!.Id}/practice";

        factory.Commits.FailOnce();
        var (assigned, assignedBody) = await student.PostJsonAsync<VideoPracticeView>(url, new { examId = exam.Id, restart = false });

        factory.Commits.Fired.Should().BeTrue();
        assigned.StatusCode.Should().Be(HttpStatusCode.OK, Codes(assignedBody));
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        factory.Commits.FailOnce();
        var (restarted, restartedBody) = await student.PostJsonAsync<VideoPracticeView>(url, new { examId = exam.Id, restart = true });

        factory.Commits.Fired.Should().BeTrue();
        restarted.StatusCode.Should().Be(HttpStatusCode.OK, Codes(restartedBody));
        (await DetailAsync(kit, attempt.AttemptId)).Status.Should().Be("CANCELLED");
        var (_, assignments) = await kit.Admin.GetJsonAsync<Exams.AssignmentsView>($"/api/exams/{exam.Id}/assignments");
        assignments.Data!.Users.Should().HaveCount(2, "người được gán từ trước vẫn giữ quyền");
    }

    /// <summary>Tài khoản được tạo trong bộ nhớ trước transaction: lần chạy lại vẫn phải ghi đủ vai trò và liên hệ.</summary>
    [Fact]
    public async Task Imported_users_are_really_created()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var userName = ApiClientExtensions.UniqueName("hs.").ToLowerInvariant();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(UserSheet(userName, "MatKhau@2026"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "tai-khoan.xlsx");

        factory.Commits.FailOnce();
        var response = await kit.Admin.PostAsync(new Uri("/api/users/import?dryRun=false", UriKind.Relative), form);

        factory.Commits.Fired.Should().BeTrue();
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var login = await factory.CreateHttpsClient().LoginAsync(userName, "MatKhau@2026");
        login.User.Roles.Should().Equal("STUDENT");
        var (_, detail) = await kit.Admin.GetJsonAsync<JsonElement>($"/api/users/{login.User.Id}");
        detail.Data.GetProperty("parentName").GetString().Should().Be("Mẹ Lan");
    }

    /// <summary>D-104: sửa và xóa câu hỏi chạy trong transaction để khóa câu với job tính dữ liệu so trùng.</summary>
    [Fact]
    public async Task Question_edit_and_delete_are_really_applied()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        object Body(string content, string? rowVersion = null) =>
            new { content, questionType = "FILL_IN", answerDataType = "NUMBER", correctAnswerNumber = 1, rowVersion };
        var (_, created) = await kit.Admin.PostJsonAsync<Questions.QuestionDetail>("/api/questions", Body("Trước khi sửa"));
        var url = $"/api/questions/{created.Data!.Id}";

        factory.Commits.FailOnce();
        var (updated, updatedBody) = await kit.Admin.SendJsonAsync<Questions.QuestionDetail>(HttpMethod.Put, url, Body("Sau khi sửa", created.Data.RowVersion));
        factory.Commits.Fired.Should().BeTrue();
        updated.StatusCode.Should().Be(HttpStatusCode.OK, Codes(updatedBody));
        var (_, reloaded) = await kit.Admin.GetJsonAsync<Questions.QuestionDetail>(url);
        reloaded.Data!.Should().Match<Questions.QuestionDetail>(q => q.Content == "Sau khi sửa" && q.RowVersion == updatedBody.Data!.RowVersion);
        (await AuditCountAsync("QUESTION_UPDATED", created.Data.Id)).Should().Be(1);

        factory.Commits.FailOnce();
        var deleted = await kit.Admin.DeleteAsync(new Uri(url, UriKind.Relative));
        factory.Commits.Fired.Should().BeTrue();
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await kit.Admin.GetJsonAsync<object>(url)).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await AuditCountAsync("QUESTION_DELETED", created.Data.Id)).Should().Be(1);
    }

    /// <summary>D-105: ba thao tác của màn "Rà câu trùng" và việc đổi trạng thái câu.</summary>
    [Fact]
    public async Task Duplicate_review_decisions_are_really_applied_once()
    {
        var kit = await Questions.SimilarPairKit.CreateAsync(factory);
        var word = Questions.SimilarPairKit.Word();
        var a = await kit.CreateQuestionAsync(Questions.SimilarPairKit.Number($"Tính {word}"));
        var b = await kit.CreateQuestionAsync(Questions.SimilarPairKit.Number($"Tính {word}"));
        factory.Commits.FailOnce();
        await kit.ScanAsync();
        factory.Commits.Fired.Should().BeTrue();
        var pair = await kit.DetailAsync((await kit.FindAsync(word)).Should().ContainSingle().Which.Id);

        factory.Commits.FailOnce();
        (await kit.DismissAsync(pair.Id)).Status.Should().Be(HttpStatusCode.NoContent);
        factory.Commits.Fired.Should().BeTrue();
        (await kit.FindAsync(word, "status=NOT_DUPLICATE")).Should().ContainSingle();
        (await AuditCountAsync("QUESTION_PAIR_DISMISSED", pair.Id)).Should().Be(1);

        factory.Commits.FailOnce();
        (await kit.SendAsync(HttpMethod.Delete, $"{Questions.SimilarPairKit.Pairs}/{pair.Id}/not-duplicate")).Status.Should().Be(HttpStatusCode.NoContent);
        factory.Commits.Fired.Should().BeTrue();
        (await kit.FindAsync(word)).Should().ContainSingle();

        factory.Commits.FailOnce();
        (await kit.GroupAsync(a.Id, b.Id)).Status.Should().Be(HttpStatusCode.OK);
        factory.Commits.Fired.Should().BeTrue();
        var group = await kit.GroupOfAsync(b.Id);
        group.Size.Should().Be(2);
        (await AuditCountAsync("QUESTION_VARIANT_GROUP_CHANGED", group.GroupId)).Should().Be(1);

        factory.Commits.FailOnce();
        (await kit.LeaveGroupAsync(a.Id)).Status.Should().Be(HttpStatusCode.NoContent);
        factory.Commits.Fired.Should().BeTrue();
        (await kit.GroupOfAsync(b.Id)).Size.Should().Be(0);

        factory.Commits.FailOnce();
        (await kit.DeactivateAsync(pair, a.Id)).Status.Should().Be(HttpStatusCode.NoContent);
        factory.Commits.Fired.Should().BeTrue();
        (await kit.GetQuestionAsync(a.Id)).IsActive.Should().BeFalse();
        (await AuditCountAsync("QUESTION_STATUS_CHANGED", a.Id)).Should().Be(1);

        factory.Commits.FailOnce();
        await kit.SetActiveAsync(a.Id, true);
        factory.Commits.Fired.Should().BeTrue();
        (await kit.GetQuestionAsync(a.Id)).IsActive.Should().BeTrue();
        (await AuditCountAsync("QUESTION_STATUS_CHANGED", a.Id)).Should().Be(2);
    }

    private static byte[] UserSheet(string userName, string password)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("TaiKhoan");
        string[] headers = ["Tên đăng nhập", "Mật khẩu", "Họ tên", "Vai trò", "Tên phụ huynh"];
        string[] row = [userName, password, "Nguyễn Văn A", "2", "Mẹ Lan"];
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = headers[c];
            sheet.Cell(2, c + 1).Value = row[c];
        }

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static string Codes<T>(Envelope<T> body) => string.Join(",", body.Errors.Select(e => e.Code));

    private static async Task<AdminAttemptDetail> DetailAsync(AttemptTestKit kit, Guid attemptId) =>
        (await kit.Admin.GetJsonAsync<AdminAttemptDetail>($"/api/admin/attempts/{attemptId}")).Body.Data!;

    private async Task<int> AuditCountAsync(string action, Guid? entityId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        return await db.AuditLogs.CountAsync(a => a.Action == action && (entityId == null || a.EntityId == entityId));
    }
}
