using System.Net;
using System.Text.Json;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Classes;
using ELearning.Application.Attempts;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ELearning.ApiTests.Exams;

/// <summary>
/// Bổ sung của TESTER cho giờ đóng / quyền xem lại riêng (D-78): AC-207, 208, 209, 222, 227. Dùng factory riêng vì test tua đồng hồ.
/// </summary>
public class AssignmentScheduleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] AnswerKeys =
        ["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "theoryBasis", "correctOptions"];

    private readonly DateTime _now = Truncate(factory.Time.GetUtcNow().UtcDateTime);

    private sealed record Person(HttpClient Client, Guid Id, string UserName);

    // ----- AC-222: "Xem sau khi đóng đề" -----

    /// <summary>222-01, 02, 13, 14, 15, 16: lớp A đóng trước lớp B.</summary>
    [Fact]
    public async Task Answers_stay_hidden_everywhere_until_the_last_class_closes()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var b = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var classB = await ClassAsync(kit, b);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "AFTER_EXAM_END", assignClassroomIds: [classA, classB], endAt: At(10));
        await PatchClassAsync(kit, exam.Id, classA, At(2), null);
        await PatchClassAsync(kit, exam.Id, classB, At(5), "AFTER_EXAM_END");
        var attempt = await AttemptTestKit.StartAsync(a.Client, exam.Id);
        attempt.ExpiredAt.Should().Be(At(2));
        var running = await a.Client.GetStringAsync(Url($"/api/student/attempts/{attempt.AttemptId}"));
        AttemptTestKit.AllPropertyNames(running).Should().NotContain(AnswerKeys).And.NotContain(["note", "lastCloseAt", "closeAt"]);
        await a.Client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        await SubmitAsync(b, exam.Id);

        GoTo(At(3));
        await AssertHiddenAsync(a, exam.Id, attempt, At(5));
        GoTo(At(5).AddSeconds(-1));
        await AssertHiddenAsync(a, exam.Id, attempt, At(5));
        GoTo(At(5));
        var open = await ResultAsync(a, attempt.AttemptId);
        open.ReviewAvailable.Should().BeTrue("đúng giờ đóng cuối");
        open.Questions.Should().HaveCount(5);

        // Quản trị dời giờ lớp B: đóng lại
        await PatchClassAsync(kit, exam.Id, classB, At(8), null);
        await AssertHiddenAsync(a, exam.Id, attempt, At(8));
        (await b.Client.GetJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/result")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>222-03, 04, 05, 06, 12: dòng để trống, học viên làm bù, nhóm, đề công khai.</summary>
    [Fact]
    public async Task Last_close_time_covers_blank_rows_makeup_students_groups_and_public_exams()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var b = await StudentAsync(kit);
        var c = await StudentAsync(kit);
        var makeup = await StudentAsync(kit);
        var member = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var classB = await ClassAsync(kit, b);
        var classC = await ClassAsync(kit, c);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "AFTER_EXAM_END", assignClassroomIds: [classA, classB], endAt: At(10));
        await PatchClassAsync(kit, exam.Id, classA, At(2), null);
        await PatchClassAsync(kit, exam.Id, classB, At(5), null);
        var attempt = await SubmitAsync(a, exam.Id);
        (await ResultAsync(a, attempt)).ReviewAvailableAt.Should().Be(At(5));

        await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/assignments/users/{makeup.Id}");
        (await LastCloseAsync(kit, exam.Id)).Should().Be(At(10), "gán trực tiếp, không lớp, để trống: theo giờ chung");
        await PatchUserAsync(kit, exam.Id, makeup.Id, At(8), null, "Làm bù");
        (await ResultAsync(a, attempt)).ReviewAvailableAt.Should().Be(At(8), "chờ học viên làm bù");

        await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/assignments/classrooms/{classC}");
        (await ResultAsync(a, attempt)).ReviewAvailableAt.Should().Be(At(10), "lớp C để trống");
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}/assignments/classrooms/{classC}");
        (await LastCloseAsync(kit, exam.Id)).Should().Be(At(8));

        var group = await GroupAsync(kit, member);
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/exams/{exam.Id}/assignments", new
        {
            groupIds = new[] { group },
            userIds = new[] { makeup.Id },
            classroomIds = new[] { classA, classB },
        });
        var rows = await RowsAsync(kit, exam.Id);
        rows.LastCloseAt.Should().Be(At(10), "dòng nhóm tính theo giờ chung");
        rows.Users.Single().Should().Match<AssignedUserView>(u => u.CloseAt == At(8) && u.Note == "Làm bù", "PUT giữ cài đặt của dòng còn lại");

        // Bỏ giờ chung: nhóm không có giờ đóng nên không bao giờ mở
        await SetEndAtAsync(exam.Id, null);
        var never = await ResultAsync(a, attempt);
        (never.ReviewAvailable, never.ReviewAvailableAt).Should().Be((false, null));
        (await LastCloseAsync(kit, exam.Id)).Should().BeNull();

        // Công khai: chỉ theo giờ chung, giờ riêng của các dòng không tính
        await SetEndAtAsync(exam.Id, At(6));
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/exams/{exam.Id}/assignments/access-mode", new { accessMode = "PUBLIC" });
        (await ResultAsync(a, attempt)).ReviewAvailableAt.Should().Be(At(6));
        GoTo(At(6));
        (await ResultAsync(a, attempt)).ReviewAvailable.Should().BeTrue();
    }

    /// <summary>222-07, 08, 09, 10, 17: dòng học viên ưu tiên; không đặt riêng thì theo lớp, rồi theo đề.</summary>
    [Theory]
    [InlineData("NEVER", "AFTER_SUBMIT", null, "NEVER", false)]
    [InlineData("AFTER_SUBMIT", "NEVER", null, "NEVER", true)]
    [InlineData("none", "AFTER_SUBMIT", null, "NEVER", true)]
    [InlineData("none", "NEVER", null, "AFTER_SUBMIT", false)]
    [InlineData("none", null, null, "AFTER_SUBMIT", true)]
    [InlineData("none", "NEVER", "AFTER_SUBMIT", "NEVER", true)]
    [InlineData("none", "AFTER_LAST_ATTEMPT", null, "NEVER", true)]
    [InlineData("AFTER_EXAM_END", "AFTER_SUBMIT", null, "AFTER_SUBMIT", false)]
    public async Task Direct_review_policy_wins_then_classes_then_exam(string? direct, string? first, string? second, string examPolicy, bool visible)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        Guid[] classes = second is null ? [classA] : [classA, await ClassAsync(kit, a)];
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: examPolicy, assignUserIds: [a.Id], assignClassroomIds: classes, endAt: At(600));
        await PatchClassAsync(kit, exam.Id, classA, null, first);
        if (second is not null)
        {
            await PatchClassAsync(kit, exam.Id, classes[1], null, second);
        }

        if (direct != "none")
        {
            await PatchUserAsync(kit, exam.Id, a.Id, null, direct, null);
        }

        var attempt = await SubmitAsync(a, exam.Id);

        var result = await ResultAsync(a, attempt);
        result.ReviewAvailable.Should().Be(visible);
        (result.Questions is not null).Should().Be(visible);
        if (!visible)
        {
            AttemptTestKit.AllPropertyNames(await ResultJsonAsync(a, attempt)).Should().NotContain(AnswerKeys);
        }
    }

    /// <summary>222-11: điểm theo giờ chung, xem lại chờ mốc muộn hơn.</summary>
    [Fact]
    public async Task Score_after_exam_end_keeps_the_general_close_time()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "AFTER_EXAM_END", scoreVisibility: "AFTER_EXAM_END", assignClassroomIds: [classA], endAt: At(10));
        await PatchClassAsync(kit, exam.Id, classA, At(5), null);
        var attempt = await SubmitAsync(a, exam.Id);

        GoTo(At(6));
        var waiting = await ResultAsync(a, attempt);
        (waiting.ScoreVisible, waiting.ReviewAvailable, waiting.ReviewAvailableAt, waiting.TotalScore).Should().Be((false, false, At(10), null));
        GoTo(At(10));
        var open = await ResultAsync(a, attempt);
        (open.ScoreVisible, open.ReviewAvailable).Should().Be((true, true));
    }

    // ----- AC-227 -----

    /// <summary>Gia hạn vượt giờ đóng, phiên bản cũ còn người làm, tự nộp khi hết giờ.</summary>
    [Fact]
    public async Task Extended_attempt_on_an_old_version_keeps_answers_hidden_until_auto_submit()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var b = await StudentAsync(kit);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "AFTER_EXAM_END", endAt: At(4));
        var attempt = await SubmitAsync(a, exam.Id);
        var running = await AttemptTestKit.StartAsync(b.Client, exam.Id);
        var (extend, _) = await kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{running.AttemptId}/extend", new { minutes = 3, reason = "Mất điện" });
        extend.StatusCode.Should().Be(HttpStatusCode.OK);
        await PublishCopyAsync(kit, exam);

        GoTo(At(5));
        var waiting = await ResultAsync(a, attempt);
        (waiting.ReviewAvailable, waiting.ReviewAvailableAt).Should().Be((false, null), "b còn làm phiên bản cũ nhờ gia hạn");
        AttemptTestKit.AllPropertyNames(await ResultJsonAsync(a, attempt)).Should().NotContain(AnswerKeys);
        (await a.Client.PostJsonAsync<object>($"/api/student/attempts/{attempt}/practice")).Response.StatusCode
            .Should().Be(HttpStatusCode.UnprocessableEntity);

        GoTo(At(8));
        await ExpireAsync();
        (await ResultAsync(a, attempt)).ReviewAvailable.Should().BeTrue("lượt của b đã tự nộp");
    }

    // ----- AC-208 -----

    /// <summary>208-07, 09, 12, 15, 16, 17, 18, 19.</summary>
    [Fact]
    public async Task Close_time_of_moved_unassigned_and_practice_students()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var ac = await StudentAsync(kit);
        var t = await StudentAsync(kit);
        var d = await StudentAsync(kit);
        var x = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a, ac);
        var classB = await ClassAsync(kit);
        var classC = await ClassAsync(kit, ac);
        var classT = await ClassAsync(kit, t);
        Guid[] classes = [classA, classB, classC, classT];
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [d.Id], assignClassroomIds: classes, endAt: At(600));
        var unlimited = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignClassroomIds: [classA, classC]);
        var practice = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignClassroomIds: [classA], endAt: At(600), kind: "PRACTICE");
        await PatchClassAsync(kit, exam.Id, classA, At(2), null);
        await PatchClassAsync(kit, exam.Id, classB, At(5), null);
        await PatchClassAsync(kit, exam.Id, classT, At(8), null);
        await PatchClassAsync(kit, unlimited.Id, classA, At(3), null);
        await PatchClassAsync(kit, practice.Id, classA, At(4), null);
        await DeactivateAsync(kit, classT);

        (await EndAtAsync(a, exam.Id)).Should().Be(At(2));
        (await EndAtAsync(a, unlimited.Id)).Should().Be(At(3), "mỗi đề một giờ trong cùng danh sách");
        (await EndAtAsync(a, practice.Id)).Should().Be(At(4));
        (await EndAtAsync(ac, exam.Id)).Should().Be(At(600));
        (await EndAtAsync(ac, unlimited.Id)).Should().BeNull("lớp C để trống, đề không có giờ chung");
        (await EndAtAsync(d, exam.Id)).Should().Be(At(600), "gán trực tiếp, không lớp");
        foreach (var outsider in new[] { t, x })
        {
            (await outsider.Client.GetJsonAsync<object>($"/api/student/exams/{exam.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await outsider.Client.PostJsonAsync<object>($"/api/student/exams/{exam.Id}/start")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        var progress = await kit.Admin.GetStringAsync(Url($"/api/classes/{classA}/students/{a.Id}/progress"));
        FindExam(progress, exam.Id).GetProperty("endAt").GetDateTime().Should().Be(At(2), "tiến độ trong lớp theo giờ của học viên");

        // Rời lớp A sang lớp B
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/classes/{classA}/students/{a.Id}");
        await kit.Admin.PostJsonAsync<object>($"/api/classes/{classB}/students", new { userIds = new[] { a.Id } });
        (await EndAtAsync(a, exam.Id)).Should().Be(At(5));

        // Đề luyện: ac còn ở lớp A, hết giờ thì không bắt đầu được
        GoTo(At(4));
        var (ended, endedBody) = await ac.Client.PostJsonAsync<object>($"/api/student/exams/{practice.Id}/start");
        ended.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        endedBody.Errors.Single().Code.Should().Be("EXAM_NOT_AVAILABLE");
    }

    // ----- AC-209 -----

    /// <summary>209-03, 05, 06, 07, 10: ranh giới bắt đầu, ân hạn, tự nộp, cấp thêm lượt.</summary>
    [Fact]
    public async Task Start_boundary_grace_and_auto_submit_follow_the_student_close_time()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var a2 = await StudentAsync(kit);
        var b = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a, a2);
        var classB = await ClassAsync(kit, b);
        var exam = await kit.CreatePublishedExamAsync(
            maxAttempts: 2, reviewPolicy: "NEVER", accessMode: "ASSIGNED", assignClassroomIds: [classA, classB], endAt: At(600), durationMinutes: 1);
        await PatchClassAsync(kit, exam.Id, classA, At(3), null);

        var early = await AttemptTestKit.StartAsync(a.Client, exam.Id);
        early.ExpiredAt.Should().Be(early.StartedAt.AddMinutes(1), "thời lượng ngắn hơn giờ đóng");
        await a.Client.PostJsonAsync<object>($"/api/student/attempts/{early.AttemptId}/submit");

        GoTo(At(3).AddSeconds(-1));
        var last = await AttemptTestKit.StartAsync(a.Client, exam.Id);
        last.ExpiredAt.Should().Be(At(3));
        var other = await AttemptTestKit.StartAsync(b.Client, exam.Id);
        await PatchClassAsync(kit, exam.Id, classA, At(30), null);
        (await AttemptTestKit.StartAsync(a.Client, exam.Id, HttpStatusCode.OK)).ExpiredAt.Should().Be(At(3), "đổi giờ muộn hơn không thêm giờ cho lượt đang làm");
        await PatchClassAsync(kit, exam.Id, classA, At(3), null);

        GoTo(At(3));
        await AssertNotAvailableAsync(a2, exam.Id);
        GoTo(At(3).AddSeconds(29));
        var (saved, _) = await AttemptTestKit.SaveAsync(a.Client, last, [AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, last.Questions[0].Id, 1)]);
        saved.StatusCode.Should().Be(HttpStatusCode.OK, "trong 30 giây ân hạn");
        GoTo(At(3).AddSeconds(31));
        await ExpireAsync();
        (await StatusAsync(last.AttemptId)).Should().Be("AutoSubmitted");
        (await StatusAsync(other.AttemptId)).Should().Be("InProgress", "lớp B còn giờ");

        // Còn lượt (cấp thêm) nhưng đã hết giờ của mình
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/exams/{exam.Id}/user-overrides/{a.Id}", new { extraAttempts = 3, note = "Thi lại" });
        await AssertNotAvailableAsync(a, exam.Id);
    }

    [Fact]
    public async Task Late_save_after_the_grace_period_is_rejected()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [a.Id], endAt: At(600));
        await PatchUserAsync(kit, exam.Id, a.Id, At(2), null, null);
        var attempt = await AttemptTestKit.StartAsync(a.Client, exam.Id);

        GoTo(At(2).AddSeconds(31));
        var (late, body) = await AttemptTestKit.SaveAsync(a.Client, attempt, [AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, attempt.Questions[0].Id, 1)]);

        late.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.Errors.Single().Code.Should().Be("ATTEMPT_EXPIRED");
    }

    /// <summary>209-08, 09: bắt đầu song song với đổi giờ; đề đã đóng.</summary>
    [Fact]
    public async Task Parallel_starts_create_one_attempt_and_closed_exam_blocks_everyone()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var b = await StudentAsync(kit);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [a.Id, b.Id], endAt: At(600));
        await PatchUserAsync(kit, exam.Id, b.Id, At(500), null, null);
        var row = (await RowsAsync(kit, exam.Id)).Users.Single(u => u.Id == a.Id);

        var starts = Enumerable.Range(0, 10).Select(_ => a.Client.PostJsonAsync<object>($"/api/student/exams/{exam.Id}/start")).ToList();
        var patch = kit.Admin.SendJsonAsync<object>(
            HttpMethod.Patch, $"/api/exams/{exam.Id}/assignments/users/{a.Id}", new { closeAt = At(-1), reviewPolicy = (string?)null, note = (string?)null, rowVersion = row.RowVersion });
        var responses = await Task.WhenAll(starts);
        (await patch).Response.StatusCode.Should().Be(HttpStatusCode.OK);

        responses.Should().OnlyContain(r => r.Response.StatusCode == HttpStatusCode.OK || r.Response.StatusCode == HttpStatusCode.Created
            || r.Response.StatusCode == HttpStatusCode.UnprocessableEntity);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        (await db.ExamAttempts.CountAsync(x => x.ExamId == exam.Id && x.UserId == a.Id)).Should().BeLessThanOrEqualTo(1);

        (await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/close", new { forceSubmitInProgress = false })).Response.IsSuccessStatusCode.Should().BeTrue();
        await AssertNotAvailableAsync(b, exam.Id);
    }

    /// <summary>209-12: ràng buộc ở database.</summary>
    [Fact]
    public async Task Database_blocks_settings_on_the_wrong_kind_of_row()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var group = await GroupAsync(kit, a);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [a.Id], assignClassroomIds: [classA]);
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/exams/{exam.Id}/assignments", new { groupIds = new[] { group }, userIds = new[] { a.Id }, classroomIds = new[] { classA } });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        foreach (var (set, column) in new[]
        {
            ("\"CloseAt\" = now()", "GroupId"),
            ("\"ReviewPolicy\" = (SELECT \"ReviewPolicy\" FROM \"ExamVersions\" LIMIT 1)", "GroupId"),
            ("\"Note\" = 'x'", "GroupId"),
            ("\"Note\" = 'x'", "ClassroomId"),
        })
        {
            var sql = $"UPDATE \"ExamAssignments\" SET {set} WHERE \"ExamId\" = '{exam.Id}' AND \"{column}\" IS NOT NULL";
            var act = () => ExecuteAsync(db, sql);
            (await act.Should().ThrowAsync<PostgresException>(sql)).Which.SqlState.Should().Be("23514");
        }

        (await ExecuteAsync(
            db, $"UPDATE \"ExamAssignments\" SET \"CloseAt\" = now() WHERE \"ExamId\" = '{exam.Id}' AND \"GroupId\" IS NULL")).Should().Be(2);
    }

    // ----- AC-207 -----

    /// <summary>207-01, 04, 05, 07, 08, 09, 10, 11, 13, 14.</summary>
    [Fact]
    public async Task Settings_edge_cases()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [a.Id], assignClassroomIds: [classA], endAt: At(600));
        var url = $"/api/exams/{exam.Id}/assignments";

        // Giờ gửi kèm múi giờ +07 lưu đúng UTC; mọi giờ trả về có hậu tố Z
        var local = At(300).AddHours(7).ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "+07:00";
        (await PatchRawAsync(kit, exam.Id, a.Id, new { closeAt = local, reviewPolicy = "NEVER", note = "<script>alert(1)</script>" })).Should().Be(HttpStatusCode.OK);
        var json = await kit.Admin.GetStringAsync(Url(url));
        using (var doc = JsonDocument.Parse(json))
        {
            var row = doc.RootElement.GetProperty("data").GetProperty("users")[0];
            row.GetProperty("closeAt").GetString().Should().EndWith("Z");
            row.GetProperty("closeAt").GetDateTime().Should().Be(At(300));
            row.GetProperty("note").GetString().Should().Be("<script>alert(1)</script>");
            doc.RootElement.GetProperty("data").GetProperty("lastCloseAt").GetString().Should().EndWith("Z");
        }

        // Ranh giới giờ chung
        (await PatchRawAsync(kit, exam.Id, a.Id, new { closeAt = (object)At(600), note = new string('a', 500) })).Should().Be(HttpStatusCode.OK);
        (await RowsAsync(kit, exam.Id)).Users.Single().Should().Match<AssignedUserView>(u => u.CloseAt == At(600) && u.ReviewPolicy == null && u.Note!.Length == 500, "thiếu trường = null = theo đề");
        (await PatchRawAsync(kit, exam.Id, a.Id, new { closeAt = (object)At(600).AddSeconds(-1) })).Should().Be(HttpStatusCode.OK);
        (await PatchRawAsync(kit, exam.Id, a.Id, new { closeAt = (object)At(600).AddSeconds(1) })).Should().Be(HttpStatusCode.BadRequest);
        (await PatchRawAsync(kit, exam.Id, a.Id, new { closeAt = "hôm qua" })).Should().Be(HttpStatusCode.BadRequest);
        (await PatchRawAsync(kit, exam.Id, a.Id, new { reviewPolicy = "WHENEVER" })).Should().Be(HttpStatusCode.BadRequest);
        (await PatchRawAsync(kit, exam.Id, a.Id, new { reviewPolicy = 99 })).Should().Be(HttpStatusCode.BadRequest);
        (await RowsAsync(kit, exam.Id)).Users.Single().CloseAt.Should().Be(At(600).AddSeconds(-1), "bị từ chối thì giữ giá trị cũ");
        (await PatchRawAsync(kit, exam.Id, a.Id, new { note = "   ", closeAt = (object)At(-5) })).Should().Be(HttpStatusCode.OK, "giờ ở quá khứ = đóng ngay");
        (await RowsAsync(kit, exam.Id)).Users.Single().Note.Should().BeNull();

        // Lưu lại y nguyên không thêm audit
        var audits = await AuditsAsync(exam.Id);
        (await PatchRawAsync(kit, exam.Id, a.Id, new { closeAt = (object)At(-5) })).Should().Be(HttpStatusCode.OK);
        (await AuditsAsync(exam.Id)).Should().Be(audits);

        // Endpoint cũ không xóa giờ đóng của lớp
        await PatchClassAsync(kit, exam.Id, classA, At(60), null);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/exams/{exam.Id}/classrooms/{classA}/review-policy", new { reviewPolicy = "NEVER" }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await RowsAsync(kit, exam.Id)).Classrooms.Single().Should().Match<AssignedClassView>(c => c.CloseAt == At(60) && c.ReviewPolicy == "NEVER");

        // Không tồn tại
        var body = new { closeAt = (DateTime?)null, rowVersion = "AAAA" };
        foreach (var path in new[] { $"{url}/classrooms/{Guid.NewGuid()}", $"/api/exams/{Guid.NewGuid()}/assignments/users/{a.Id}" })
        {
            (await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, path, body)).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await kit.Admin.PostJsonAsync<object>($"{url}/classrooms/{Guid.NewGuid()}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Bỏ gán rồi gán lại thì mất cài đặt (217-03)
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/classrooms/{classA}");
        await kit.Admin.PostJsonAsync<object>($"{url}/classrooms/{classA}");
        (await RowsAsync(kit, exam.Id)).Classrooms.Single().Should().Match<AssignedClassView>(c => c.CloseAt == null && c.ReviewPolicy == null);
    }

    /// <summary>207-12, 218-02, 03, 04: phân quyền từng API; 217-04: đổi quyền xem lại chung không đè cài đặt lớp.</summary>
    [Fact]
    public async Task Assign_and_update_permissions_are_separate()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [a.Id], assignClassroomIds: [classA], endAt: At(600));
        await PatchClassAsync(kit, exam.Id, classA, At(60), "NEVER");
        var (assigner, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, "Exam.View", "Exam.Assign");
        var (editor, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, "Exam.View", "Exam.Update");
        var rows = await RowsAsync(kit, exam.Id);
        var url = $"/api/exams/{exam.Id}/assignments";
        var classUrl = $"{url}/classrooms/{classA}";
        var userUrl = $"{url}/users/{a.Id}";

        foreach (var (client, assign, update) in new[]
        {
            (assigner, HttpStatusCode.OK, HttpStatusCode.Forbidden),
            (editor, HttpStatusCode.Forbidden, HttpStatusCode.OK),
            (a.Client, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
        })
        {
            var fresh = await RowsAsync(kit, exam.Id);
            async Task<HttpStatusCode> Send(HttpMethod method, string path, object? body = null) => (await client.SendJsonAsync<object>(method, path, body)).Response.StatusCode;
            (await Send(HttpMethod.Patch, classUrl, new { closeAt = At(60), reviewPolicy = "NEVER", rowVersion = fresh.Classrooms.Single().RowVersion })).Should().Be(update);
            (await Send(HttpMethod.Patch, userUrl, new { rowVersion = fresh.Users.Single().RowVersion })).Should().Be(update);
            (await Send(HttpMethod.Patch, $"/api/exams/{exam.Id}/classrooms/{classA}/review-policy", new { reviewPolicy = "NEVER" })).Should().Be(update);
            (await Send(HttpMethod.Post, classUrl)).Should().Be(assign);
            (await Send(HttpMethod.Post, userUrl)).Should().Be(assign);
            (await Send(HttpMethod.Delete, $"{url}/users/{Guid.NewGuid()}")).Should().Be(assign);
            (await Send(HttpMethod.Delete, $"{url}/classrooms/{Guid.NewGuid()}")).Should().Be(assign);
            (await Send(HttpMethod.Patch, $"{url}/access-mode", new { accessMode = "ASSIGNED" })).Should().Be(assign);
            (await Send(HttpMethod.Put, url, new { userIds = new[] { a.Id }, classroomIds = new[] { classA } })).Should().Be(assign);
            (await Send(HttpMethod.Get, url)).Should().Be(client == a.Client ? HttpStatusCode.Forbidden : HttpStatusCode.OK);
        }

        var after = await RowsAsync(kit, exam.Id);
        after.Classrooms.Single().Should().Match<AssignedClassView>(c => c.CloseAt == At(60) && c.ReviewPolicy == "NEVER");
        after.Classrooms.Should().HaveCount(rows.Classrooms.Count);
    }

    /// <summary>218-01, 05: nhóm không mất khi gán / bỏ gán từng dòng.</summary>
    [Fact]
    public async Task Group_rows_survive_row_by_row_changes()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var a = await StudentAsync(kit);
        var g = await StudentAsync(kit);
        var classA = await ClassAsync(kit, a);
        var classB = await ClassAsync(kit);
        var group = await GroupAsync(kit, g);
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignClassroomIds: [classA], endAt: At(600));
        var url = $"/api/exams/{exam.Id}/assignments";
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, url, new { groupIds = new[] { group }, userIds = Array.Empty<Guid>(), classroomIds = new[] { classA } });

        await kit.Admin.PostJsonAsync<object>($"{url}/classrooms/{classB}");
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/classrooms/{classA}");
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/classrooms/{classB}")).Response.StatusCode.Should().Be(HttpStatusCode.OK, "còn nhóm nên đề vẫn có người được gán");

        (await g.Client.GetJsonAsync<object>($"/api/student/exams/{exam.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await a.Client.GetJsonAsync<object>($"/api/student/exams/{exam.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ----- Trợ giúp -----

    private static DateTime Truncate(DateTime value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerSecond));

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private DateTime At(int minutes) => _now.AddMinutes(minutes);

    private void GoTo(DateTime at) => factory.Time.SetUtcNow(new DateTimeOffset(at, TimeSpan.Zero));

    private static async Task<Person> StudentAsync(AttemptTestKit kit)
    {
        var (client, id, userName) = await kit.CreateStudentAsync();
        return new Person(client, id, userName);
    }

    private static async Task<Guid> ClassAsync(AttemptTestKit kit, params Person[] students)
    {
        var (_, created) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("LT-"), name = "Lớp lịch thi" });
        if (students.Length > 0)
        {
            await kit.Admin.PostJsonAsync<object>($"/api/classes/{created.Data!.Id}/students", new { userIds = students.Select(s => s.Id).ToArray() });
        }

        return created.Data!.Id;
    }

    private static async Task<Guid> GroupAsync(AttemptTestKit kit, params Person[] members)
    {
        var (_, group) = await kit.Admin.PostJsonAsync<GroupItem>("/api/groups", new { code = ApiClientExtensions.UniqueName("NH-"), name = "Nhóm" });
        await kit.Admin.PostJsonAsync<object>($"/api/groups/{group.Data!.Id}/members", new { userIds = members.Select(m => m.Id).ToArray() });
        return group.Data.Id;
    }

    private static async Task DeactivateAsync(AttemptTestKit kit, Guid classId)
    {
        var (_, current) = await kit.Admin.GetJsonAsync<ClassItem>($"/api/classes/{classId}");
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/classes/{classId}", new { name = "Đã tắt", isActive = false, rowVersion = current.Data!.RowVersion }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<AssignmentsView> RowsAsync(AttemptTestKit kit, Guid examId) =>
        (await kit.Admin.GetJsonAsync<AssignmentsView>($"/api/exams/{examId}/assignments")).Body.Data!;

    private static async Task<DateTime?> LastCloseAsync(AttemptTestKit kit, Guid examId) => (await RowsAsync(kit, examId)).LastCloseAt;

    private static async Task PatchClassAsync(AttemptTestKit kit, Guid examId, Guid classId, DateTime? closeAt, string? reviewPolicy)
    {
        var row = (await RowsAsync(kit, examId)).Classrooms.Single(c => c.Id == classId);
        var (response, body) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Patch, $"/api/exams/{examId}/assignments/classrooms/{classId}", new { closeAt, reviewPolicy, rowVersion = row.RowVersion });
        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Message)));
    }

    private static async Task PatchUserAsync(AttemptTestKit kit, Guid examId, Guid userId, DateTime? closeAt, string? reviewPolicy, string? note)
    {
        var row = (await RowsAsync(kit, examId)).Users.Single(u => u.Id == userId);
        var (response, body) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Patch, $"/api/exams/{examId}/assignments/users/{userId}", new { closeAt, reviewPolicy, note, rowVersion = row.RowVersion });
        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Message)));
    }

    /// <summary>Gửi đúng các trường của <paramref name="fields"/> (có thể thiếu trường) kèm rowVersion mới nhất.</summary>
    private static async Task<HttpStatusCode> PatchRawAsync(AttemptTestKit kit, Guid examId, Guid userId, object fields)
    {
        var row = (await RowsAsync(kit, examId)).Users.Single(u => u.Id == userId);
        var body = JsonSerializer.SerializeToElement(fields, ApiClientExtensions.Json).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
        body["rowVersion"] = row.RowVersion;
        return (await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/exams/{examId}/assignments/users/{userId}", body)).Response.StatusCode;
    }

    private static async Task<int> ExecuteAsync(ELearningDbContext db, string sql)
    {
        await using var connection = new NpgsqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync();
    }

    private async Task<int> AuditsAsync(Guid examId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().AuditLogs.CountAsync(l => l.EntityId == examId);
    }

    private async Task SetEndAtAsync(Guid examId, DateTime? endAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        await db.Exams.Where(e => e.Id == examId).ExecuteUpdateAsync(s => s.SetProperty(e => e.EndAt, endAt));
    }

    private async Task ExpireAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAttemptExpirationService>().ProcessExpiredAsync(CancellationToken.None);
    }

    private async Task<string> StatusAsync(Guid attemptId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        return (await db.ExamAttempts.Where(a => a.Id == attemptId).Select(a => a.Status).SingleAsync()).ToString();
    }

    private static async Task PublishCopyAsync(AttemptTestKit kit, ExamDetail exam)
    {
        var (_, draft) = await kit.Admin.PostJsonAsync<VersionDetail>($"/api/exams/{exam.Id}/versions", new { copyFromVersionId = exam.PublishedVersionId });
        (await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/versions/{draft.Data!.Id}/publish")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<DateTime?> EndAtAsync(Person student, Guid examId)
    {
        var (_, list) = await student.Client.GetJsonAsync<Paged<StudentExamTimes>>("/api/student/exams?pageSize=100");
        var (_, detail) = await student.Client.GetJsonAsync<StudentExamTimes>($"/api/student/exams/{examId}");
        var item = list.Data!.Items.Single(e => e.ExamId == examId);
        detail.Data!.EndAt.Should().Be(item.EndAt);
        return item.EndAt;
    }

    private static JsonElement FindExam(string json, Guid examId)
    {
        using var doc = JsonDocument.Parse(json);
        return Walk(doc.RootElement)!.Value.Clone();

        JsonElement? Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object)
            {
                if (e.TryGetProperty("examId", out var id) && id.ValueKind == JsonValueKind.String && id.GetGuid() == examId)
                {
                    return e;
                }

                return e.EnumerateObject().Select(p => Walk(p.Value)).FirstOrDefault(x => x is not null);
            }

            return e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(Walk).FirstOrDefault(x => x is not null) : null;
        }
    }

    private static async Task<Guid> SubmitAsync(Person student, Guid examId)
    {
        var attempt = await AttemptTestKit.StartAsync(student.Client, examId);
        await student.Client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        return attempt.AttemptId;
    }

    private static async Task AssertNotAvailableAsync(Person student, Guid examId)
    {
        var (response, body) = await student.Client.PostJsonAsync<object>($"/api/student/exams/{examId}/start");
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.Errors.Single().Code.Should().Be("EXAM_NOT_AVAILABLE");
    }

    private static Task<string> ResultJsonAsync(Person student, Guid attemptId) =>
        student.Client.GetStringAsync(Url($"/api/student/attempts/{attemptId}/result"));

    private static async Task<ResultView> ResultAsync(Person student, Guid attemptId) =>
        (await student.Client.GetJsonAsync<ResultView>($"/api/student/attempts/{attemptId}/result")).Body.Data!;

    /// <summary>Chưa xem lại được: mọi API của học viên không có khóa đáp án, không có giờ / ghi chú của dòng gán khác.</summary>
    private static async Task AssertHiddenAsync(Person student, Guid examId, AttemptView attempt, DateTime? availableAt)
    {
        var result = await ResultAsync(student, attempt.AttemptId);
        (result.ScoreVisible, result.ReviewAvailable, result.ReviewAvailableAt).Should().Be((true, false, availableAt));
        result.Questions.Should().BeNull();
        foreach (var path in new[]
        {
            $"attempts/{attempt.AttemptId}/result", $"attempts/{attempt.AttemptId}", "exams?pageSize=100", $"exams/{examId}", "history?pageSize=100",
            "category-scores", "leaderboard", "classes", $"attempts/{attempt.AttemptId}/question-reports",
        })
        {
            var response = await student.Client.GetAsync(Url($"/api/student/{path}"));
            response.StatusCode.Should().Be(HttpStatusCode.OK, path);
            AttemptTestKit.AllPropertyNames(await response.Content.ReadAsStringAsync()).Should()
                .NotContain(AnswerKeys, path).And.NotContain(["lastCloseAt", "closeAt"], path);
        }

        foreach (var path in new[] { "practice", $"questions/{attempt.Questions[0].Id}/practice" })
        {
            var (refused, body) = await student.Client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/{path}");
            refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            body.Errors.Single().Code.Should().Be("PRACTICE_NOT_AVAILABLE");
        }
    }
}
