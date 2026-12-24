using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>Trang Chấm tự luận (D-90; AC-01 tới AC-17): đơn vị đếm là học sinh × đề, giáo viên chỉ thấy và chấm lớp mình chủ nhiệm.</summary>
[Collection(ApiCollection.Name)]
public class EssayGradingPageTests(ApiFactory factory)
{
    private sealed record ExamRow(Guid ExamId, string Code, string Name, DateTime? EndAt, int SubmissionCount, int EssayQuestionCount, int GradedCount);

    private sealed record Overview(int ExamCount, int SubmissionCount, int PendingCount, int GradedCount, bool SeesAllClasses, Paged<ExamRow> Exams);

    private sealed record StudentRow(
        Guid UserId, string UserName, string FullName, DateTime? SubmittedAt, int AttemptCount, int QuestionCount, int GradedQuestionCount);

    private sealed record StudentList(
        Guid ExamId, string Code, string Name, DateTime? EndAt, int EssayQuestionCount, int SubmissionCount, int PendingCount, int GradedCount,
        Paged<StudentRow> Students);

    private sealed record Item(Guid AttemptId, Guid AttemptQuestionId, Guid UserId, int AttemptNumber, int QuestionOrder, Guid ExamQuestionId, decimal? ManualScore);

    private sealed record Numbers(int Questions, int Submitted, int Graded, int Pending);

    private sealed record Student(HttpClient Client, Guid Id, string UserName);

    // ----- Dựng dữ liệu -----

    private static Task<ExamDetail> ExamAsync(
        AttemptTestKit kit, int essays = 3, int maxAttempts = 1, string? mode = null, string kind = "GRADED", string name = "Đề tự luận") =>
        kit.CreatePublishedExamAsync(
            maxAttempts: maxAttempts,
            reviewPolicy: "NEVER",
            kind: kind,
            essayGradingMode: mode,
            name: name,
            questions: [.. Enumerable.Range(1, essays).Select(i => EssaySubmissionKit.Essay($"Bài {i}", score: 2))]);

    private static async Task<Student> StudentAsync(AttemptTestKit kit)
    {
        var (client, id, userName) = await kit.CreateStudentAsync();
        return new Student(client, id, userName);
    }

    private async Task<(HttpClient Client, Guid Id)> TeacherAsync(AttemptTestKit kit, params string[] extra)
    {
        var (client, id, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, [Permissions.AttemptGrade, .. extra]);
        return (client, id);
    }

    /// <summary>Trả lời <paramref name="answered"/> câu tự luận đầu rồi nộp; trả về id lượt thi.</summary>
    private static async Task<Guid> SubmitAsync(Student student, ExamDetail exam, int answered)
    {
        var attempt = await AttemptTestKit.StartAsync(student.Client, exam.Id);
        var answers = attempt.Questions.Where(q => q.Type == "ESSAY").OrderBy(q => q.Order).Take(answered)
            .Select(q => AttemptTestKit.Merge(new { answerText = "bài làm" }, q.Id, 1)).ToList();
        if (answers.Count > 0)
        {
            (await AttemptTestKit.SaveAsync(student.Client, attempt, answers)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await FinishAsync(student, attempt.AttemptId);
        return attempt.AttemptId;
    }

    private static async Task FinishAsync(Student student, Guid attemptId) =>
        (await student.Client.PostJsonAsync<object>($"/api/student/attempts/{attemptId}/submit")).Response.StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task CancelAsync(AttemptTestKit kit, Guid attemptId) =>
        (await kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{attemptId}/cancel", new { reason = "Thi hộ" }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);

    // ----- Gọi API -----

    private static async Task<List<Item>> ItemsAsync(HttpClient client, Guid examId, string query = "") =>
        (await client.GetJsonAsync<Paged<Item>>($"/api/admin/exams/{examId}/manual-grading?status=ALL&pageSize=100{query}")).Body.Data!.Items;

    private static async Task GradeAsync(HttpClient grader, Guid examId, Guid attemptId, int count = int.MaxValue, decimal score = 1)
    {
        var items = (await ItemsAsync(grader, examId)).Where(i => i.AttemptId == attemptId).OrderBy(i => i.QuestionOrder).Take(count).ToList();
        items.Should().NotBeEmpty();
        foreach (var item in items)
        {
            (await GradeOneAsync(grader, item, score)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    private static Task<(HttpResponseMessage Response, Envelope<object> Body)> GradeOneAsync(HttpClient grader, Item item, decimal score, string? comment = null) =>
        grader.PostJsonAsync<object>($"/api/admin/attempts/{item.AttemptId}/questions/{item.AttemptQuestionId}/manual-grade", new { score, comment });

    private static async Task<Overview> OverviewAsync(HttpClient client, string query = "") =>
        (await client.GetJsonAsync<Overview>($"/api/admin/essay-grading?{query}")).Body.Data!;

    private static async Task<int> PendingAsync(HttpClient client) =>
        (await client.GetJsonAsync<int>("/api/admin/essay-grading/pending-count")).Body.Data;

    private static Task<(HttpResponseMessage Response, Envelope<StudentList> Body)> StudentsAsync(HttpClient client, Guid examId, string query = "") =>
        client.GetJsonAsync<StudentList>($"/api/admin/essay-grading/{examId}/students?{query}");

    /// <summary>Bốn số của một đề, sau khi kiểm bảng tổng quan và danh sách học sinh cho cùng kết quả; null = đề không có trong bảng.</summary>
    private static async Task<Numbers?> NumbersAsync(HttpClient client, ExamDetail exam)
    {
        var row = (await OverviewAsync(client, $"keyword={exam.Code}")).Exams.Items.SingleOrDefault(e => e.ExamId == exam.Id);
        if (row is null)
        {
            return null;
        }

        var (_, body) = await StudentsAsync(client, exam.Id, "status=ALL&pageSize=100");
        var s = body.Data!;
        var numbers = new Numbers(row.EssayQuestionCount, row.SubmissionCount, row.GradedCount, row.SubmissionCount - row.GradedCount);
        new Numbers(s.EssayQuestionCount, s.SubmissionCount, s.GradedCount, s.PendingCount).Should().Be(numbers);
        s.Students.TotalCount.Should().Be(numbers.Submitted);
        s.Students.Items.Count(i => i.GradedQuestionCount == i.QuestionCount).Should().Be(numbers.Graded);
        return numbers;
    }

    /// <summary>AC-03: các ô tổng, số đỏ và tổng của mọi dòng luôn khớp nhau.</summary>
    private static async Task<Overview> ConsistentOverviewAsync(HttpClient client)
    {
        var first = await OverviewAsync(client, "pageSize=2");
        var rows = first.Exams.Items.ToList();
        for (var page = 2; page <= first.Exams.TotalPages; page++)
        {
            rows.AddRange((await OverviewAsync(client, $"pageSize=2&page={page}")).Exams.Items);
        }

        rows.Select(r => r.ExamId).Should().OnlyHaveUniqueItems().And.HaveCount(first.ExamCount);
        rows.Select(r => r.GradedCount < r.SubmissionCount).Should().BeInDescendingOrder("đề còn bài chờ xếp trước");
        (rows.Sum(r => r.SubmissionCount), rows.Sum(r => r.GradedCount)).Should().Be((first.SubmissionCount, first.GradedCount));
        first.SubmissionCount.Should().Be(first.PendingCount + first.GradedCount);
        (await PendingAsync(client)).Should().Be(first.PendingCount);
        return first;
    }

    // ----- Số liệu -----

    [Fact]
    public async Task Standard_example_gives_each_viewer_matching_numbers()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var before = await OverviewAsync(kit.Admin);
        var exam = await ExamAsync(kit, maxAttempts: 2);
        var (a, b, c, d, f) = (await StudentAsync(kit), await StudentAsync(kit), await StudentAsync(kit), await StudentAsync(kit), await StudentAsync(kit));
        var (lan, lanId) = await TeacherAsync(kit);
        var (minh, minhId) = await TeacherAsync(kit);
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp cô Lan", lanId, a.Id, b.Id);
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp thầy Minh", minhId, c.Id, d.Id, f.Id);

        await GradeAsync(lan, exam.Id, await SubmitAsync(a, exam, 3));
        await GradeAsync(lan, exam.Id, await SubmitAsync(b, exam, 3), count: 2);
        await SubmitAsync(c, exam, 0);
        await GradeAsync(minh, exam.Id, await SubmitAsync(d, exam, 3));
        (await NumbersAsync(minh, exam)).Should().Be(new Numbers(3, 1, 1, 0), "D mới nộp một lượt và đã chấm xong");
        var second = await SubmitAsync(d, exam, 3);
        await CancelAsync(kit, await SubmitAsync(f, exam, 3));

        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 3, 1, 2));
        (await NumbersAsync(lan, exam)).Should().Be(new Numbers(3, 2, 1, 1));
        (await NumbersAsync(minh, exam)).Should().Be(new Numbers(3, 1, 0, 1));
        var admin = await ConsistentOverviewAsync(kit.Admin);
        (admin.ExamCount - before.ExamCount, admin.SubmissionCount - before.SubmissionCount, admin.PendingCount - before.PendingCount).Should().Be((1, 3, 2));
        admin.SeesAllClasses.Should().BeTrue();
        var lanView = await ConsistentOverviewAsync(lan);
        (lanView.ExamCount, lanView.SubmissionCount, lanView.PendingCount, lanView.GradedCount, lanView.SeesAllClasses).Should().Be((1, 2, 1, 1, false));
        (await ConsistentOverviewAsync(minh)).PendingCount.Should().Be(1);

        // AC-04: chấm nốt lượt 2 thì bài của D mới xong
        var row = (await StudentsAsync(minh, exam.Id)).Body.Data!.Students.Items.Should().ContainSingle().Subject;
        (row.UserId, row.AttemptCount, row.QuestionCount, row.GradedQuestionCount).Should().Be((d.Id, 2, 6, 3));
        await GradeAsync(minh, exam.Id, second);
        (await NumbersAsync(minh, exam)).Should().Be(new Numbers(3, 1, 1, 0));
    }

    [Fact]
    public async Task Question_count_includes_blank_ones_and_zero_counts_as_graded()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit);
        var attemptId = await SubmitAsync(await StudentAsync(kit), exam, 2);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 1, 0, 1));

        await GradeAsync(kit.Admin, exam.Id, attemptId, count: 1, score: 0);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 1, 0, 1), "còn một câu chưa chấm");
        await GradeAsync(kit.Admin, exam.Id, attemptId, score: 0);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 1, 1, 0));
        await GradeAsync(kit.Admin, exam.Id, attemptId, score: 2);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 1, 1, 0), "chấm lại không đổi số nào");
    }

    [Fact]
    public async Task Image_only_answer_waits_for_grading()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, essays: 1);
        var student = await StudentAsync(kit);
        var attempt = await AttemptTestKit.StartAsync(student.Client, exam.Id);
        (await NumbersAsync(kit.Admin, exam)).Should().BeNull("lượt đang làm không tính");
        await EssaySubmissionKit.UploadAsync(student.Client, attempt.AttemptId, attempt.Questions.Single().Id, EssaySubmissionKit.Png);
        (await NumbersAsync(kit.Admin, exam)).Should().BeNull("đã có ảnh nhưng chưa nộp");

        await FinishAsync(student, attempt.AttemptId);

        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(1, 1, 0, 1));
    }

    [Theory]
    [InlineData("NONE", "GRADED")]
    [InlineData(null, "PRACTICE")]
    public async Task Exams_without_manual_grading_are_not_listed(string? mode, string kind)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var pending = await PendingAsync(kit.Admin);
        var exam = await kit.CreatePublishedExamAsync(essayGradingMode: mode, kind: kind, extraQuestions: [EssaySubmissionKit.Essay()]);

        await SubmitAsync(await StudentAsync(kit), exam, 1);

        (await NumbersAsync(kit.Admin, exam)).Should().BeNull();
        (await PendingAsync(kit.Admin)).Should().Be(pending);
        var (response, body) = await StudentsAsync(kit.Admin, exam.Id);
        response.StatusCode.Should().Be(HttpStatusCode.OK, "người thấy mọi lớp nhận danh sách rỗng");
        (body.Data!.SubmissionCount, body.Data.Students.TotalCount).Should().Be((0, 0));
    }

    [Fact]
    public async Task Cancelling_an_attempt_and_voiding_a_question_update_the_numbers()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit);
        var waiting = await SubmitAsync(await StudentAsync(kit), exam, 3);
        var almost = await SubmitAsync(await StudentAsync(kit), exam, 2);
        await SubmitAsync(await StudentAsync(kit), exam, 1);
        await GradeAsync(kit.Admin, exam.Id, almost, count: 1);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 3, 0, 3));

        await CancelAsync(kit, waiting);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(3, 2, 0, 2));

        // Câu 2 là câu duy nhất em thứ hai chưa được chấm
        var items = await ItemsAsync(kit.Admin, exam.Id);
        async Task VoidAsync(Guid examQuestionId) =>
            (await kit.Admin.PostJsonAsync<object>(
                $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}/questions/{examQuestionId}/void", new { reason = "Đề sai" }))
                .Response.StatusCode.Should().Be(HttpStatusCode.OK);
        await VoidAsync(items.Single(i => i.AttemptId == almost && i.ManualScore == null).ExamQuestionId);
        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(2, 2, 1, 1));

        // Hủy câu duy nhất em thứ ba làm: em rời danh sách; em thứ hai cũng chỉ làm hai câu đã hủy
        await VoidAsync(items.First(i => i.AttemptId == almost && i.ManualScore != null).ExamQuestionId);
        (await NumbersAsync(kit.Admin, exam)).Should().BeNull();
    }

    [Fact]
    public async Task Overview_searches_and_pages_without_changing_the_totals()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var student = await StudentAsync(kit);
        var (teacher, teacherId) = await TeacherAsync(kit);
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp tìm đề", teacherId, student.Id);
        var exams = new List<ExamDetail>();
        foreach (var name in new[] { "Vectơ", "Đạo hàm", "Âm học", "Đại số" })
        {
            exams.Add(await ExamAsync(kit, essays: 1, name: name));
            var attemptId = await SubmitAsync(student, exams[^1], 1);
            if (name == "Âm học")
            {
                await GradeAsync(teacher, exams[^1].Id, attemptId);
            }
        }

        var all = await ConsistentOverviewAsync(teacher);
        (all.ExamCount, all.SubmissionCount, all.PendingCount, all.GradedCount).Should().Be((4, 4, 3, 1));
        (await OverviewAsync(teacher)).Exams.Items.Select(e => e.Name).Should().Equal("Đại số", "Đạo hàm", "Vectơ", "Âm học");

        foreach (var keyword in new[] { "đạo HÀM", exams[1].Code.ToLowerInvariant() })
        {
            var found = await OverviewAsync(teacher, $"keyword={Uri.EscapeDataString(keyword)}");
            found.Exams.Items.Should().ContainSingle().Which.ExamId.Should().Be(exams[1].Id);
            found.Exams.TotalCount.Should().Be(1);
            (found.ExamCount, found.SubmissionCount, found.PendingCount, found.GradedCount).Should().Be((4, 4, 3, 1));
        }
    }

    [Fact]
    public async Task Student_list_filters_searches_and_orders()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, essays: 1);
        var students = new List<Student>();
        for (var i = 0; i < 4; i++)
        {
            students.Add(await StudentAsync(kit));
            var attemptId = await SubmitAsync(students[i], exam, 1);
            factory.Time.Advance(TimeSpan.FromSeconds(5));
            if (i == 0)
            {
                await GradeAsync(kit.Admin, exam.Id, attemptId);
            }
        }

        async Task<List<Guid>> IdsAsync(string query)
        {
            var data = (await StudentsAsync(kit.Admin, exam.Id, query)).Body.Data!;
            (data.EssayQuestionCount, data.SubmissionCount, data.PendingCount, data.GradedCount).Should().Be((1, 4, 3, 1), "số tổng không đổi theo bộ lọc");
            return data.Students.Items.ConvertAll(s => s.UserId);
        }

        (await IdsAsync("")).Should().Equal(students[1].Id, students[2].Id, students[3].Id);
        (await IdsAsync("status=graded")).Should().Equal(students[0].Id);
        (await IdsAsync("status=ALL")).Should().Equal(students[1].Id, students[2].Id, students[3].Id, students[0].Id);
        (await IdsAsync("status=ALL&pageSize=3&page=2")).Should().Equal(students[0].Id);
        (await IdsAsync($"keyword={students[2].UserName.ToUpperInvariant()}")).Should().Equal(students[2].Id);
        (await IdsAsync($"status=ALL&keyword={Uri.EscapeDataString("học viên THI")}")).Should().HaveCount(4);

        var (missing, body) = await StudentsAsync(kit.Admin, Guid.CreateVersion7());
        (missing.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.NotFound, "EXAM_NOT_FOUND"));
    }

    [Fact]
    public async Task Grading_list_can_be_limited_to_one_student()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        // Có cả câu trắc nghiệm và trả lời ngắn của bộ mặc định
        var exam = await kit.CreatePublishedExamAsync(maxAttempts: 2, reviewPolicy: "NEVER", extraQuestions: [EssaySubmissionKit.Essay()]);
        var (one, other) = (await StudentAsync(kit), await StudentAsync(kit));
        async Task<Guid> SubmitEssayAsync(Student s)
        {
            var attempt = await AttemptTestKit.StartAsync(s.Client, exam.Id);
            var answers = attempt.Questions.Where(q => q.Type is "ESSAY" or "FILL_IN").Select(q => AttemptTestKit.Merge(new { answerText = "12" }, q.Id, 1));
            await AttemptTestKit.SaveAsync(s.Client, attempt, answers);
            await FinishAsync(s, attempt.AttemptId);
            return attempt.AttemptId;
        }

        var attempts = new[] { await SubmitEssayAsync(one), await SubmitEssayAsync(one) };
        await SubmitEssayAsync(other);
        await GradeAsync(kit.Admin, exam.Id, attempts[0]);

        (await ItemsAsync(kit.Admin, exam.Id, $"&userId={one.Id}")).Select(i => i.AttemptId).Should().BeEquivalentTo(attempts);
        (await ItemsAsync(kit.Admin, exam.Id)).Should().HaveCount(3);
    }

    // ----- Quyền và phạm vi lớp -----

    [Fact]
    public async Task Every_endpoint_needs_the_grading_permission()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit);
        var student = await StudentAsync(kit);
        await SubmitAsync(student, exam, 1);
        var item = (await ItemsAsync(kit.Admin, exam.Id)).Single();
        var (viewer, _, _) = await EssaySubmissionKit.CreateStaffAsync(
            factory, kit, Permissions.AttemptView, Permissions.ResultView, Permissions.AttendanceManageAll);

        foreach (var client in new[] { viewer, student.Client })
        {
            foreach (var url in new[]
            {
                "/api/admin/essay-grading", "/api/admin/essay-grading/pending-count", $"/api/admin/essay-grading/{exam.Id}/students",
                $"/api/admin/exams/{exam.Id}/manual-grading",
            })
            {
                (await client.GetJsonAsync<object>(url)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            }

            (await GradeOneAsync(client, item, 1)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ResendAsync(client, item.AttemptId)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    private static Task<(HttpResponseMessage Response, Envelope<object> Body)> ResendAsync(HttpClient client, Guid attemptId) =>
        client.PostJsonAsync<object>($"/api/admin/attempts/{attemptId}/submission-email/resend");

    [Fact]
    public async Task Homeroom_teacher_cannot_see_or_grade_another_class()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (mine, theirs) = (await StudentAsync(kit), await StudentAsync(kit));
        var (x, xId) = await TeacherAsync(kit);
        var (_, yId) = await TeacherAsync(kit);
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp X", xId, mine.Id);
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp Y", yId, theirs.Id);
        var shared = await ExamAsync(kit, essays: 1);
        var onlyY = await ExamAsync(kit, essays: 1);
        await SubmitAsync(mine, shared, 1);
        var foreignId = await SubmitAsync(theirs, shared, 1);
        await SubmitAsync(theirs, onlyY, 1);

        // Thấy và chấm được em lớp mình
        (await ItemsAsync(x, shared.Id)).Should().ContainSingle().Which.UserId.Should().Be(mine.Id);
        (await ItemsAsync(x, shared.Id, $"&userId={theirs.Id}")).Should().BeEmpty();
        (await StudentsAsync(x, shared.Id)).Body.Data!.Students.Items.Should().ContainSingle().Which.UserId.Should().Be(mine.Id);
        (await ConsistentOverviewAsync(x)).Exams.Items.Should().ContainSingle().Which.ExamId.Should().Be(shared.Id);
        (await GradeOneAsync(x, (await ItemsAsync(x, shared.Id)).Single(), 1.5m)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PendingAsync(x)).Should().Be(0);

        // Đề chỉ có bài lớp Y
        var (students, studentsBody) = await StudentsAsync(x, onlyY.Id);
        (students.StatusCode, studentsBody.Errors.Single().Code).Should().Be((HttpStatusCode.NotFound, "EXAM_NOT_FOUND"));
        (await ItemsAsync(x, onlyY.Id)).Should().BeEmpty();

        // Gọi thẳng API chấm / gửi lại email cho em lớp Y
        var foreign = (await ItemsAsync(kit.Admin, shared.Id)).Single(i => i.AttemptId == foreignId);
        async Task ShouldBeHiddenAsync()
        {
            foreach (var (response, body) in new[]
            {
                await GradeOneAsync(x, foreign, 1, "Không được lưu"), await GradeOneAsync(x, foreign, 99, new string('a', 2001)), await ResendAsync(x, foreignId),
            })
            {
                (response.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.NotFound, "ATTEMPT_NOT_FOUND"));
            }
        }

        await ShouldBeHiddenAsync();
        (await ItemsAsync(kit.Admin, shared.Id)).Single(i => i.AttemptId == foreignId).ManualScore.Should().BeNull();
        await CancelAsync(kit, foreignId);
        await ShouldBeHiddenAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var id = foreignId.ToString();
        (await db.AuditLogs.CountAsync(l => l.Action == "ANSWER_MANUALLY_GRADED" && l.NewValue!.Contains(id))).Should().Be(0);
        (await db.ExamResults.Where(r => r.AttemptId == foreignId).Select(r => r.PendingManualCount).SingleAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Admin_and_manage_all_see_students_no_teacher_sees()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (noClass, noTeacher, stopped) = (await StudentAsync(kit), await StudentAsync(kit), await StudentAsync(kit));
        var (teacher, teacherId) = await TeacherAsync(kit);
        var (manager, _) = await TeacherAsync(kit, Permissions.AttendanceManageAll);
        await EssaySubmissionKit.CreateClassAsync(kit, "Chưa có chủ nhiệm", null, noTeacher.Id);
        var stoppedClass = await EssaySubmissionKit.CreateClassAsync(kit, "Lớp đã ngừng", teacherId, stopped.Id);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Classrooms.Where(c => c.Id == stoppedClass)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));
        }

        var exam = await ExamAsync(kit, essays: 1);
        foreach (var student in new[] { noClass, noTeacher, stopped })
        {
            await SubmitAsync(student, exam, 1);
        }

        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(1, 3, 0, 3));
        (await NumbersAsync(manager, exam)).Should().Be(new Numbers(1, 3, 0, 3));
        (await PendingAsync(manager)).Should().Be(await PendingAsync(kit.Admin));
        (await OverviewAsync(manager)).SeesAllClasses.Should().BeTrue();
        var none = await ConsistentOverviewAsync(teacher);
        (none.ExamCount, none.SubmissionCount, none.PendingCount, none.GradedCount, none.SeesAllClasses).Should().Be((0, 0, 0, 0, false));

        foreach (var item in await ItemsAsync(manager, exam.Id))
        {
            (await GradeOneAsync(teacher, item, 1)).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await GradeOneAsync(manager, item, 1)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await NumbersAsync(kit.Admin, exam)).Should().Be(new Numbers(1, 3, 3, 0));
    }

    [Fact]
    public async Task Work_follows_the_current_class_of_the_student()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var student = await StudentAsync(kit);
        var (x, xId) = await TeacherAsync(kit);
        var (y, yId) = await TeacherAsync(kit);
        var classX = await EssaySubmissionKit.CreateClassAsync(kit, "Lớp X", xId, student.Id);
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp Y", yId, student.Id);
        var exam = await ExamAsync(kit, essays: 1);
        await SubmitAsync(student, exam, 1);
        (await PendingAsync(x), await PendingAsync(y)).Should().Be((1, 1));

        (await GradeOneAsync(x, (await ItemsAsync(x, exam.Id)).Single(), 1.25m)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await PendingAsync(x), await PendingAsync(y)).Should().Be((0, 0));

        // Rời lớp X, chỉ còn học lớp Y: điểm cô X chấm còn nguyên
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/classes/{classX}/students/{student.Id}")).Response.IsSuccessStatusCode.Should().BeTrue();
        (await NumbersAsync(x, exam)).Should().BeNull();
        (await ItemsAsync(x, exam.Id)).Should().BeEmpty();
        (await NumbersAsync(y, exam)).Should().Be(new Numbers(1, 1, 1, 0));
        (await ItemsAsync(y, exam.Id)).Single().ManualScore.Should().Be(1.25m);
    }

    /// <summary>AC-18: vai trò Giáo viên của database mới dựng có sẵn quyền chấm.</summary>
    [Fact]
    public async Task Default_teacher_role_can_grade()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);

        var (_, roles) = await kit.Admin.GetJsonAsync<List<RoleItem>>("/api/roles");

        roles.Data!.Single(r => r.Code == Role.TeacherCode).Permissions.Should().Contain(Permissions.AttemptGrade);
    }
}
