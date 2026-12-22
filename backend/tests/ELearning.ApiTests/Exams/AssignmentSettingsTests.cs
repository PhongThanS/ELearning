using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Classes;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Exams;

public sealed record AssignedClassView(Guid Id, string? ReviewPolicy, DateTime? CloseAt, string RowVersion);

public sealed record AssignedUserView(Guid Id, string? ReviewPolicy, DateTime? CloseAt, string? Note, string RowVersion);

public sealed record AssignmentsView(
    string AccessMode, List<AssignedUserView> Users, List<AssignedClassView> Classrooms, DateTime? LastCloseAt, int InProgressCount);

public sealed record StudentExamTimes(Guid ExamId, DateTime? EndAt, string Availability);

/// <summary>Giờ đóng, quyền xem lại và ghi chú riêng của từng dòng gán (D-78; AC-207, 208, 209, 222, 227, 228).</summary>
[Collection(ApiCollection.Name)]
public class AssignmentSettingsTests(ApiFactory factory)
{
    private static readonly string[] AnswerKeys =
        ["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "theoryBasis", "correctOptions"];

    /// <summary>Giờ tròn giây tính từ đồng hồ giả lúc bắt đầu test.</summary>
    private readonly DateTime _now = Truncate(factory.Time.GetUtcNow().UtcDateTime);

    [Fact]
    public async Task Settings_are_saved_cleared_and_audited()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, userId, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, userId);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", assignUserIds: [userId], assignClassroomIds: [classId], endAt: At(600));
        var before = await GetAsync(kit, exam.Id);

        var (_, first) = await PatchClassAsync(kit.Admin, exam.Id, before.Classrooms.Single(), At(60), "NEVER");
        var (response, second) = await PatchUserAsync(kit.Admin, exam.Id, before.Users.Single(), At(90), "AFTER_SUBMIT", "  Thi bù  ");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = await GetAsync(kit, exam.Id);
        saved.Should().BeEquivalentTo(second.Data);
        saved.Classrooms.Single().Should().Match<AssignedClassView>(c => c.CloseAt == At(60) && c.ReviewPolicy == "NEVER");
        saved.Users.Single().Should().Match<AssignedUserView>(u => u.CloseAt == At(90) && u.ReviewPolicy == "AFTER_SUBMIT" && u.Note == "Thi bù");
        saved.LastCloseAt.Should().Be(At(90));
        first.Data!.Classrooms.Single().RowVersion.Should().NotBe(before.Classrooms.Single().RowVersion);

        await PatchUserAsync(kit.Admin, exam.Id, saved.Users.Single(), null, null, null);
        (await GetAsync(kit, exam.Id)).Users.Single().Should()
            .Match<AssignedUserView>(u => u.CloseAt == null && u.ReviewPolicy == null && u.Note == null);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var audits = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == exam.Id && a.Action == "EXAM_UPDATED").ToListAsync();
        audits.Where(a => a.NewValue!.Contains("closeAt")).Should().HaveCount(3).And.OnlyContain(a => a.OldValue != null);
    }

    [Fact]
    public async Task Invalid_settings_are_rejected_and_keep_the_old_value()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, userId, _) = await kit.CreateStudentAsync();
        var (_, otherId, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [userId], endAt: At(60));
        var row = (await GetAsync(kit, exam.Id)).Users.Single();
        var (_, set) = await PatchUserAsync(kit.Admin, exam.Id, row, At(30), null, null);
        row = set.Data!.Users.Single();

        var (late, lateBody) = await PatchUserAsync(kit.Admin, exam.Id, row, At(61), null, null);
        var (longNote, longBody) = await PatchUserAsync(kit.Admin, exam.Id, row, At(30), null, new string('a', 501));
        var (noVersion, _) = await PatchUserAsync(kit.Admin, exam.Id, row with { RowVersion = "" }, At(20), null, null);
        var (missing, missingBody) = await PatchUserAsync(kit.Admin, exam.Id, row with { Id = otherId }, At(20), null, null);
        var (forbidden, _) = await PatchUserAsync(student, exam.Id, row, At(20), null, null);
        var (assign, _) = await student.PostJsonAsync<object>($"/api/exams/{exam.Id}/assignments/users/{otherId}");

        late.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        lateBody.Errors.Single().Should().Match<EnvelopeError>(e => e.Code == "VALIDATION_FAILED" && e.Field == "closeAt");
        longNote.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        longBody.Errors.Single().Field.Should().Be("note");
        noVersion.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingBody.Errors.Single().Code.Should().Be("USER_NOT_FOUND");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        assign.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GetAsync(kit, exam.Id)).Users.Single().Should().Be(row);
    }

    [Fact]
    public async Task Close_time_must_be_after_the_opening_time()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, userId, _) = await kit.CreateStudentAsync();
        var (created, exam) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("GD-"),
            name = "Đề có giờ mở",
            accessMode = "ASSIGNED",
            maxAttempts = 1,
            startAt = At(60),
            endAt = At(120),
            durationMinutes = 30,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", exam.Errors.Select(e => e.Message)));
        await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Data!.Id}/assignments/users/{userId}");
        var row = (await GetAsync(kit, exam.Data.Id)).Users.Single();

        var (early, body) = await PatchUserAsync(kit.Admin, exam.Data.Id, row, At(60), null, null);
        var (ok, _) = await PatchUserAsync(kit.Admin, exam.Data.Id, row, At(61), null, null);

        early.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body.Errors.Single().Field.Should().Be("closeAt");
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>AC-208: giờ học viên thấy ở danh sách đề và trang đề.</summary>
    [Fact]
    public async Task Student_close_time_follows_direct_row_then_latest_active_class()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (sooner, soonerId, _) = await kit.CreateStudentAsync();
        var (later, laterId, _) = await kit.CreateStudentAsync();
        var (blank, blankId, _) = await kit.CreateStudentAsync();
        var (both, bothId, _) = await kit.CreateStudentAsync();
        var (openToo, openTooId, _) = await kit.CreateStudentAsync();
        var (offToo, offTooId, _) = await kit.CreateStudentAsync();
        var (grouped, groupedId, _) = await kit.CreateStudentAsync();
        var classA = await CreateClassAsync(kit, soonerId, laterId, blankId, bothId, openTooId, offTooId);
        var classB = await CreateClassAsync(kit, bothId);
        var classOpen = await CreateClassAsync(kit, openTooId);
        var classOff = await CreateClassAsync(kit, offTooId);
        var (_, group) = await kit.Admin.PostJsonAsync<GroupItem>("/api/groups", new { code = ApiClientExtensions.UniqueName("NH-"), name = "Nhóm" });
        await kit.Admin.PostJsonAsync<object>($"/api/groups/{group.Data!.Id}/members", new { userIds = new[] { groupedId, blankId } });
        var endAt = At(600);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [blankId], endAt: endAt);
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/exams/{exam.Id}/assignments", new
        {
            groupIds = new[] { group.Data.Id },
            userIds = new[] { soonerId, laterId, blankId },
            classroomIds = new[] { classA, classB, classOpen, classOff },
        });
        var rows = await GetAsync(kit, exam.Id);
        await PatchClassAsync(kit.Admin, exam.Id, rows.Classrooms.Single(c => c.Id == classA), At(120), null);
        await PatchClassAsync(kit.Admin, exam.Id, rows.Classrooms.Single(c => c.Id == classB), At(240), null);
        await PatchClassAsync(kit.Admin, exam.Id, rows.Classrooms.Single(c => c.Id == classOff), At(300), null);
        await PatchUserAsync(kit.Admin, exam.Id, rows.Users.Single(u => u.Id == soonerId), At(60), null, null);
        await PatchUserAsync(kit.Admin, exam.Id, rows.Users.Single(u => u.Id == laterId), At(180), null, null);
        await DeactivateClassAsync(kit, classOff);

        (await EndAtAsync(sooner, exam.Id)).Should().Be(At(60), "giờ riêng sớm hơn lớp");
        (await EndAtAsync(later, exam.Id)).Should().Be(At(180), "giờ riêng muộn hơn lớp");
        (await EndAtAsync(blank, exam.Id)).Should().Be(At(120), "để trống thì theo lớp, bỏ qua nhóm");
        (await EndAtAsync(both, exam.Id)).Should().Be(At(240), "hai lớp thì lấy lớp đóng muộn nhất");
        (await EndAtAsync(openToo, exam.Id)).Should().Be(endAt, "một lớp để trống tính bằng giờ chung");
        (await EndAtAsync(offToo, exam.Id)).Should().Be(At(120), "lớp đã tắt không tính");
        (await EndAtAsync(grouped, exam.Id)).Should().Be(endAt, "gán theo nhóm dùng giờ chung");
        (await GetAsync(kit, exam.Id)).LastCloseAt.Should().Be(endAt);

        // Giờ chung sửa sớm hơn: giờ hiệu lực tự lùi theo
        await SetEndAtAsync(exam.Id, At(90));
        (await EndAtAsync(sooner, exam.Id)).Should().Be(At(60));
        (await EndAtAsync(later, exam.Id)).Should().Be(At(90));
        (await EndAtAsync(both, exam.Id)).Should().Be(At(90));

        // Đề công khai bỏ qua giờ riêng
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/exams/{exam.Id}/assignments/access-mode", new { accessMode = "PUBLIC" });
        (await EndAtAsync(sooner, exam.Id)).Should().Be(At(90));
    }

    [Fact]
    public async Task Closed_student_cannot_start_and_running_attempt_keeps_its_deadline()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (first, firstId, _) = await kit.CreateStudentAsync();
        var (late, lateId, _) = await kit.CreateStudentAsync();
        var (other, otherId, _) = await kit.CreateStudentAsync();
        var classA = await CreateClassAsync(kit, firstId, lateId);
        var classB = await CreateClassAsync(kit, otherId);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", assignClassroomIds: [classA, classB], endAt: At(600), durationMinutes: 60);
        var row = (await GetAsync(kit, exam.Id)).Classrooms.Single(c => c.Id == classA);
        var (_, patched) = await PatchClassAsync(kit.Admin, exam.Id, row, At(5), null);

        var attempt = await AttemptTestKit.StartAsync(first, exam.Id);
        attempt.ExpiredAt.Should().Be(At(5));
        await PatchClassAsync(kit.Admin, exam.Id, patched.Data!.Classrooms.Single(c => c.Id == classA), At(-1), null);

        var (closed, _) = await late.PostJsonAsync<object>($"/api/student/exams/{exam.Id}/start");
        closed.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await AttemptTestKit.StartAsync(other, exam.Id)).ExpiredAt.Should().BeAfter(At(5), "lớp khác còn giờ");
        (await AttemptTestKit.StartAsync(first, exam.Id, HttpStatusCode.OK)).ExpiredAt.Should().Be(At(5), "đổi giờ không đổi lượt đang làm");
        var list = await AttemptTestKit.AllStudentExamsAsync<StudentExamTimes>(late);
        list.Single(e => e.ExamId == exam.Id).Availability.Should().Be("ENDED");
    }

    [Fact]
    public async Task Review_waits_for_every_class_to_close()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (studentA, idA, _) = await kit.CreateStudentAsync();
        var (blocked, blockedId, _) = await kit.CreateStudentAsync();
        var (_, idB, _) = await kit.CreateStudentAsync();
        var classA = await CreateClassAsync(kit, idA, blockedId);
        var classB = await CreateClassAsync(kit, idB);
        var classOff = await CreateClassAsync(kit, idB);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "AFTER_EXAM_END", assignUserIds: [blockedId],
            assignClassroomIds: [classA, classB, classOff], endAt: At(600));
        await DeactivateClassAsync(kit, classOff);
        var rows = await GetAsync(kit, exam.Id);
        await PatchUserAsync(kit.Admin, exam.Id, rows.Users.Single(), null, "NEVER", null);
        await PatchClassAsync(kit.Admin, exam.Id, rows.Classrooms.Single(c => c.Id == classA), At(2), null);
        var attempt = await SubmitAsync(studentA, exam.Id);
        var blockedAttempt = await SubmitAsync(blocked, exam.Id);

        (await GetAsync(kit, exam.Id)).LastCloseAt.Should().Be(At(600), "lớp B để trống nên theo giờ chung");
        await PatchClassAsync(kit.Admin, exam.Id, rows.Classrooms.Single(c => c.Id == classB), At(4), null);
        factory.Time.Advance(TimeSpan.FromMinutes(3));

        AttemptTestKit.AllPropertyNames(await ResultJsonAsync(studentA, attempt)).Should().NotContain(AnswerKeys, "lớp B còn thi");
        var waiting = await ResultAsync(studentA, attempt);
        (waiting.ReviewAvailable, waiting.ReviewAvailableAt).Should().Be((false, At(4)));

        factory.Time.Advance(TimeSpan.FromMinutes(2));
        (await ResultAsync(studentA, attempt)).Questions.Should().NotBeNullOrEmpty();
        (await ResultAsync(blocked, blockedAttempt)).ReviewAvailable.Should().BeFalse("học viên đặt riêng thì không theo lớp");
    }

    [Fact]
    public async Task Exam_with_a_row_that_never_closes_never_opens_review()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, userId, _) = await kit.CreateStudentAsync();
        var (_, otherId, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", reviewPolicy: "NEVER", assignUserIds: [userId, otherId]);
        var rows = await GetAsync(kit, exam.Id);
        var attempt = await SubmitAsync(student, exam.Id);
        await PatchUserAsync(kit.Admin, exam.Id, rows.Users.Single(u => u.Id == userId), At(-1), "AFTER_EXAM_END", null);

        var result = await ResultAsync(student, attempt);

        (await GetAsync(kit, exam.Id)).LastCloseAt.Should().BeNull();
        (result.ReviewAvailable, result.ReviewAvailableAt).Should().Be((false, null));
    }

    [Theory]
    [InlineData("ASSIGNED", "submit")]
    [InlineData("PUBLIC", "submit")]
    [InlineData("ASSIGNED", "force-submit")]
    [InlineData("ASSIGNED", "cancel")]
    public async Task Review_waits_for_running_attempts(string accessMode, string finish)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (done, doneId, _) = await kit.CreateStudentAsync();
        var (running, runningId, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: accessMode, reviewPolicy: "AFTER_EXAM_END", assignUserIds: [doneId, runningId], endAt: At(600));
        var attempt = await SubmitAsync(done, exam.Id);
        var other = await AttemptTestKit.StartAsync(running, exam.Id);
        await SetEndAtAsync(exam.Id, At(-1));

        AttemptTestKit.AllPropertyNames(await ResultJsonAsync(done, attempt)).Should().NotContain(AnswerKeys, "còn người đang làm");
        var waiting = await ResultAsync(done, attempt);
        (waiting.ReviewAvailable, waiting.ReviewAvailableAt).Should().Be((false, null));
        (await GetAsync(kit, exam.Id)).InProgressCount.Should().Be(1);

        var (finished, body) = finish == "submit"
            ? await running.PostJsonAsync<object>($"/api/student/attempts/{other.AttemptId}/submit")
            : await kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{other.AttemptId}/{finish}", new { reason = "Sự cố khi thi" });

        finished.IsSuccessStatusCode.Should().BeTrue(string.Join(",", body.Errors.Select(e => e.Code)));
        (await ResultAsync(done, attempt)).ReviewAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Personal_practice_never_takes_questions_of_an_exam_still_being_taken()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var (running, _, _) = await kit.CreateStudentAsync();
        var tag = ApiClientExtensions.UniqueName("dang-");
        var source = await kit.CreatePublishedExamAsync(kind: "PRACTICE", extraQuestions: [Tagged("Câu gốc", tag)]);
        var graded = await kit.CreatePublishedExamAsync(endAt: At(600), extraQuestions: [Tagged("Câu đề thi", tag)]);
        var attempt = await AttemptTestKit.StartAsync(running, graded.Id);
        await SetEndAtAsync(graded.Id, At(-1));
        var blank = await AttemptTestKit.StartAsync(student, source.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{blank.AttemptId}/submit");
        var url = $"/api/student/attempts/{blank.AttemptId}/questions/{blank.Questions.Single(q => q.Content == "Câu gốc").Id}/practice";

        var (leak, leakBody) = await student.PostJsonAsync<object>(url);
        await running.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var (after, _) = await student.PostJsonAsync<object>(url);

        leak.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        leakBody.Errors.Should().Contain(e => e.Code == "PRACTICE_NO_QUESTIONS");
        after.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_admins_do_not_overwrite_each_other()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var second = await AttemptTestKit.CreateAsync(factory);
        var (_, userId, _) = await kit.CreateStudentAsync();
        var classA = await CreateClassAsync(kit, userId);
        var classB = await CreateClassAsync(kit, userId);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [userId], endAt: At(600));
        var url = $"/api/exams/{exam.Id}/assignments";

        var assigned = await Task.WhenAll(
            kit.Admin.PostJsonAsync<AssignmentsView>($"{url}/classrooms/{classA}"),
            second.Admin.PostJsonAsync<AssignmentsView>($"{url}/classrooms/{classB}"));
        assigned.Should().OnlyContain(r => r.Response.StatusCode == HttpStatusCode.OK);
        var rows = await GetAsync(kit, exam.Id);
        rows.Classrooms.Select(c => c.Id).Should().BeEquivalentTo([classA, classB]);

        // Người 2 sửa từ màn hình cũ, kể cả khi gửi đúng giá trị đang có
        var stale = rows.Users.Single();
        await PatchUserAsync(kit.Admin, exam.Id, stale, At(60), null, null);
        var (conflict, conflictBody) = await PatchUserAsync(second.Admin, exam.Id, stale, null, null, "Ghi chú");
        var (same, _) = await PatchUserAsync(second.Admin, exam.Id, stale, At(60), null, null);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        conflictBody.Errors.Single().Code.Should().Be("CONCURRENCY_CONFLICT");
        same.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await GetAsync(kit, exam.Id)).Users.Single().Should().Match<AssignedUserView>(u => u.CloseAt == At(60) && u.Note == null);

        // Gán lại dòng đã có và đổi "Người được thi" không mất cài đặt, không mất dòng
        await kit.Admin.PostJsonAsync<object>($"{url}/users/{userId}");
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"{url}/access-mode", new { accessMode = "PUBLIC" });
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"{url}/access-mode", new { accessMode = "ASSIGNED" });
        var kept = await GetAsync(kit, exam.Id);
        (kept.AccessMode, kept.Classrooms.Count, kept.Users.Single().CloseAt).Should().Be(("ASSIGNED", 2, At(60)));

        // Bỏ dòng hai lần vẫn 200; hai người cùng bỏ hai dòng cuối thì còn đúng một dòng
        for (var i = 0; i < 2; i++)
        {
            (await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/users/{userId}")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var removed = await Task.WhenAll(
            kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/classrooms/{classA}"),
            second.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/classrooms/{classB}"));
        removed.Select(r => r.Response.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity]);
        removed.SelectMany(r => r.Body.Errors ?? []).Single().Code.Should().Be("NO_ASSIGNMENTS");
        (await GetAsync(kit, exam.Id)).Classrooms.Should().ContainSingle();
    }

    [Fact]
    public async Task Row_changes_do_not_break_an_open_exam_form()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, userId, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [userId]);

        var (response, _) = await PatchUserAsync(kit.Admin, exam.Id, (await GetAsync(kit, exam.Id)).Users.Single(), At(60), null, null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var (_, after) = await kit.Admin.GetJsonAsync<ExamDetail>($"/api/exams/{exam.Id}");
        after.Data!.RowVersion.Should().Be(exam.RowVersion);
    }

    private static DateTime Truncate(DateTime value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerSecond));

    private DateTime At(int minutes) => _now.AddMinutes(minutes);

    private static async Task<AssignmentsView> GetAsync(AttemptTestKit kit, Guid examId) =>
        (await kit.Admin.GetJsonAsync<AssignmentsView>($"/api/exams/{examId}/assignments")).Body.Data!;

    private static Task<(HttpResponseMessage Response, Envelope<AssignmentsView> Body)> PatchClassAsync(
        HttpClient client, Guid examId, AssignedClassView row, DateTime? closeAt, string? reviewPolicy) =>
        client.SendJsonAsync<AssignmentsView>(
            HttpMethod.Patch, $"/api/exams/{examId}/assignments/classrooms/{row.Id}", new { closeAt, reviewPolicy, rowVersion = row.RowVersion });

    private static Task<(HttpResponseMessage Response, Envelope<AssignmentsView> Body)> PatchUserAsync(
        HttpClient client, Guid examId, AssignedUserView row, DateTime? closeAt, string? reviewPolicy, string? note) =>
        client.SendJsonAsync<AssignmentsView>(
            HttpMethod.Patch, $"/api/exams/{examId}/assignments/users/{row.Id}", new { closeAt, reviewPolicy, note, rowVersion = row.RowVersion });

    private static async Task<Guid> CreateClassAsync(AttemptTestKit kit, params Guid[] userIds)
    {
        var (_, created) = await kit.Admin.PostJsonAsync<ClassItem>(
            "/api/classes", new { code = ApiClientExtensions.UniqueName("GD-"), name = "Lớp giờ đóng" });
        await kit.Admin.PostJsonAsync<object>($"/api/classes/{created.Data!.Id}/students", new { userIds });
        return created.Data.Id;
    }

    private static async Task DeactivateClassAsync(AttemptTestKit kit, Guid classId)
    {
        var (_, current) = await kit.Admin.GetJsonAsync<ClassItem>($"/api/classes/{classId}");
        var (response, _) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/classes/{classId}", new { name = "Đã tắt", isActive = false, rowVersion = current.Data!.RowVersion });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Sửa giờ chung thẳng trong CSDL: test chỉ cần giá trị mới, không kiểm tra form sửa đề.</summary>
    private async Task SetEndAtAsync(Guid examId, DateTime endAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        await db.Exams.Where(e => e.Id == examId).ExecuteUpdateAsync(s => s.SetProperty(e => e.EndAt, endAt));
    }

    private static async Task<DateTime?> EndAtAsync(HttpClient student, Guid examId)
    {
        var list = await AttemptTestKit.AllStudentExamsAsync<StudentExamTimes>(student);
        var (_, detail) = await student.GetJsonAsync<StudentExamTimes>($"/api/student/exams/{examId}");
        var item = list.Single(e => e.ExamId == examId);
        detail.Data!.EndAt.Should().Be(item.EndAt);
        return item.EndAt;
    }

    private static async Task<Guid> SubmitAsync(HttpClient student, Guid examId)
    {
        var attempt = await AttemptTestKit.StartAsync(student, examId);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        return attempt.AttemptId;
    }

    private static Task<string> ResultJsonAsync(HttpClient student, Guid attemptId) =>
        student.GetStringAsync(new Uri($"/api/student/attempts/{attemptId}/result", UriKind.Relative));

    private static async Task<ResultView> ResultAsync(HttpClient student, Guid attemptId) =>
        (await student.GetJsonAsync<ResultView>($"/api/student/attempts/{attemptId}/result")).Body.Data!;

    private static object Tagged(string content, string tag) => new
    {
        content,
        questionType = "SINGLE_CHOICE",
        difficulty = "LEVEL1",
        tags = new[] { tag },
        options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
    };
}
