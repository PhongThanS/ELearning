using System.Net;
using System.Text.Json;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>
/// Trang Chấm tự luận (D-90, D-92): đơn vị đếm là học sinh × đề; ai có Attempt.Grade đều thấy và chấm được bài của mọi học sinh.
/// Database dùng chung cho cả bộ test nên số tổng so theo phần tăng thêm.
/// </summary>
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
    public async Task Standard_example_gives_every_grader_the_same_numbers()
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
        (await NumbersAsync(minh, exam)).Should().Be(new Numbers(3, 3, 2, 1), "D mới nộp một lượt và đã chấm xong, B còn một câu");
        var second = await SubmitAsync(d, exam, 3);
        await CancelAsync(kit, await SubmitAsync(f, exam, 3));

        foreach (var viewer in new[] { kit.Admin, lan, minh })
        {
            (await NumbersAsync(viewer, exam)).Should().Be(new Numbers(3, 3, 1, 2));
            var view = await ConsistentOverviewAsync(viewer);
            (view.ExamCount - before.ExamCount, view.SubmissionCount - before.SubmissionCount, view.PendingCount - before.PendingCount)
                .Should().Be((1, 3, 2));
            view.SeesAllClasses.Should().BeTrue();
        }

        // Chấm nốt lượt 2 thì bài của D mới xong
        var row = (await StudentsAsync(minh, exam.Id)).Body.Data!.Students.Items.Single(i => i.UserId == d.Id);
        (row.AttemptCount, row.QuestionCount, row.GradedQuestionCount).Should().Be((2, 6, 3));
        await GradeAsync(minh, exam.Id, second);
        (await NumbersAsync(minh, exam)).Should().Be(new Numbers(3, 3, 2, 1));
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
    [InlineData("NONE", "PRACTICE")]
    public async Task Exams_without_manual_grading_are_not_listed(string mode, string kind)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var pending = await PendingAsync(kit.Admin);
        var exam = await kit.CreatePublishedExamAsync(essayGradingMode: mode, kind: kind, extraQuestions: [EssaySubmissionKit.Essay()]);

        await SubmitAsync(await StudentAsync(kit), exam, 1);

        (await NumbersAsync(kit.Admin, exam)).Should().BeNull();
        (await PendingAsync(kit.Admin)).Should().Be(pending);
        var (response, body) = await StudentsAsync(kit.Admin, exam.Id);
        response.StatusCode.Should().Be(HttpStatusCode.OK, "đề có thật nhưng không có bài cần chấm thì danh sách rỗng");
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
        var (teacher, _) = await TeacherAsync(kit);
        var before = await OverviewAsync(teacher);
        var tag = ApiClientExtensions.UniqueName("tim");
        var exams = new List<ExamDetail>();
        foreach (var name in new[] { "Vectơ", "Đạo hàm", "Âm học", "Đại số" })
        {
            exams.Add(await ExamAsync(kit, essays: 1, name: $"{name} {tag}"));
            var attemptId = await SubmitAsync(student, exams[^1], 1);
            if (name == "Âm học")
            {
                await GradeAsync(teacher, exams[^1].Id, attemptId);
            }
        }

        static (int, int, int, int) Totals(Overview o) => (o.ExamCount, o.SubmissionCount, o.PendingCount, o.GradedCount);
        var all = await ConsistentOverviewAsync(teacher);
        Totals(all).Should().Be((before.ExamCount + 4, before.SubmissionCount + 4, before.PendingCount + 3, before.GradedCount + 1));
        (await OverviewAsync(teacher, $"keyword={tag}")).Exams.Items.Select(e => e.Name)
            .Should().Equal($"Đại số {tag}", $"Đạo hàm {tag}", $"Vectơ {tag}", $"Âm học {tag}");

        foreach (var keyword in new[] { $"đạo HÀM {tag}", exams[1].Code.ToLowerInvariant() })
        {
            var found = await OverviewAsync(teacher, $"keyword={Uri.EscapeDataString(keyword)}");
            found.Exams.Items.Should().ContainSingle().Which.ExamId.Should().Be(exams[1].Id);
            found.Exams.TotalCount.Should().Be(1);
            Totals(found).Should().Be(Totals(all));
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

    // ----- Quyền: không theo lớp chủ nhiệm (D-92) -----

    [Fact]
    public async Task Every_endpoint_needs_the_grading_permission()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit);
        var student = await StudentAsync(kit);
        await SubmitAsync(student, exam, 1);
        var item = (await ItemsAsync(kit.Admin, exam.Id)).Single();
        var (viewer, viewerId, _) = await EssaySubmissionKit.CreateStaffAsync(
            factory, kit, Permissions.AttemptView, Permissions.ResultView, Permissions.AttendanceManageAll);
        await EssaySubmissionKit.CreateClassAsync(kit, "Chủ nhiệm nhưng không có quyền chấm", viewerId, student.Id);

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

    /// <summary>D-92: người không chủ nhiệm lớp nào thấy và chấm được mọi bài, kể cả học sinh không có lớp hay lớp đã ngừng.</summary>
    [Fact]
    public async Task Every_grader_sees_and_grades_students_of_every_class()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (homeroom, homeroomId) = await TeacherAsync(kit);
        var (assistant, _) = await TeacherAsync(kit);
        var (inClass, noTeacher, stopped, noClass) = (await StudentAsync(kit), await StudentAsync(kit), await StudentAsync(kit), await StudentAsync(kit));
        await EssaySubmissionKit.CreateClassAsync(kit, "Lớp có chủ nhiệm", homeroomId, inClass.Id);
        await EssaySubmissionKit.CreateClassAsync(kit, "Chưa có chủ nhiệm", null, noTeacher.Id);
        var stoppedClass = await EssaySubmissionKit.CreateClassAsync(kit, "Lớp đã ngừng", homeroomId, stopped.Id);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Classrooms.Where(c => c.Id == stoppedClass)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false));
        }

        var exam = await ExamAsync(kit, essays: 1);
        HttpClient[] viewers = [kit.Admin, homeroom, assistant];
        var pending = await PendingAsync(kit.Admin);
        foreach (var student in new[] { inClass, noTeacher, stopped, noClass })
        {
            await SubmitAsync(student, exam, 1);
            pending++;
            foreach (var viewer in viewers)
            {
                (await PendingAsync(viewer)).Should().Be(pending, "số đỏ của mọi người chấm tăng ngay khi có bài nộp");
            }
        }

        foreach (var viewer in viewers)
        {
            (await NumbersAsync(viewer, exam)).Should().Be(new Numbers(1, 4, 0, 4));
            (await ConsistentOverviewAsync(viewer)).SeesAllClasses.Should().BeTrue();
        }

        (await ItemsAsync(assistant, exam.Id, $"&userId={noClass.Id}")).Should().ContainSingle();
        foreach (var item in await ItemsAsync(assistant, exam.Id))
        {
            (await GradeOneAsync(assistant, item, 1.5m)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
            pending--;
            (await PendingAsync(homeroom)).Should().Be(pending, "người này chấm thì số đỏ của người khác giảm");
        }

        (await NumbersAsync(homeroom, exam)).Should().Be(new Numbers(1, 4, 4, 0));
        (await ItemsAsync(homeroom, exam.Id)).Should().OnlyContain(i => i.ManualScore == 1.5m);
    }

    /// <summary>Lượt đã hủy hoặc không tồn tại vẫn không chấm được, dù người chấm thấy mọi lớp.</summary>
    [Fact]
    public async Task Cancelled_or_missing_attempts_cannot_be_graded()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (grader, _) = await TeacherAsync(kit);
        var exam = await ExamAsync(kit, essays: 1);
        var attemptId = await SubmitAsync(await StudentAsync(kit), exam, 1);
        var item = (await ItemsAsync(grader, exam.Id)).Single();
        await CancelAsync(kit, attemptId);

        var (cancelled, cancelledBody) = await GradeOneAsync(grader, item, 1);
        (cancelled.StatusCode, cancelledBody.Errors.Single().Code).Should().Be((HttpStatusCode.UnprocessableEntity, "RESULT_NOT_AVAILABLE"));
        var (missing, missingBody) = await GradeOneAsync(grader, item with { AttemptId = Guid.CreateVersion7() }, 1);
        (missing.StatusCode, missingBody.Errors.Single().Code).Should().Be((HttpStatusCode.NotFound, "ATTEMPT_NOT_FOUND"));
    }

    /// <summary>Hai người chấm cùng một câu cùng lúc: cả hai được ghi lần lượt, audit nối tiếp nhau và điểm cuối khớp lần ghi sau.</summary>
    [Fact]
    public async Task Two_graders_on_the_same_question_leave_a_complete_audit_trail()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (one, _) = await TeacherAsync(kit);
        var (two, _) = await TeacherAsync(kit);
        var exam = await ExamAsync(kit, essays: 1);
        var attemptId = await SubmitAsync(await StudentAsync(kit), exam, 1);
        var item = (await ItemsAsync(one, exam.Id)).Single();

        var responses = await Task.WhenAll(GradeOneAsync(one, item, 0.5m, "Người một"), GradeOneAsync(two, item, 1.5m, "Người hai"));

        responses.Should().OnlyContain(r => r.Response.StatusCode == HttpStatusCode.OK);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var id = attemptId.ToString();
        var logs = (await db.AuditLogs.AsNoTracking()
                .Where(l => l.Action == "ANSWER_MANUALLY_GRADED" && l.NewValue!.Contains(id))
                .Select(l => new { l.OldValue, l.NewValue }).ToListAsync())
            .ConvertAll(l => (Old: ManualScore(l.OldValue!), New: ManualScore(l.NewValue!)));
        logs.Should().HaveCount(2);
        var first = logs.Single(l => l.Old is null);
        var last = logs.Single(l => l.Old is not null);
        last.Old.Should().Be(first.New);
        new[] { first.New, last.New }.Should().BeEquivalentTo(new decimal?[] { 0.5m, 1.5m });
        (await ItemsAsync(kit.Admin, exam.Id)).Single().ManualScore.Should().Be(last.New);
        var result = await db.ExamResults.AsNoTracking().SingleAsync(r => r.AttemptId == attemptId);
        (result.TotalScore, result.PendingManualCount).Should().Be((last.New!.Value, 0));
    }

    /// <summary>Trường null có thể không được ghi vào audit.</summary>
    private static decimal? ManualScore(string json)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Name.Equals("ManualScore", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.Number)
            {
                return property.Value.GetDecimal();
            }
        }

        return null;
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
