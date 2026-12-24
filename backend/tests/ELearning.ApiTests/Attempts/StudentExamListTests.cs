using System.Linq.Expressions;
using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Classes;
using ELearning.ApiTests.Exams;
using ELearning.Domain.Exams;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

public sealed record StudentExamCard(
    Guid ExamId, string Code, string Availability, decimal? OfficialScore, decimal? OfficialMaxScore, Guid? LatestAttemptId,
    string? CategoryName, string? AssignedByName, DateTime? AssignedAt);

/// <summary>Trường thêm cho trang Các đề được giao (D-76; AC-409, AC-413, AC-414, AC-415).</summary>
[Collection(ApiCollection.Name)]
public class StudentExamListTests(ApiFactory factory)
{
    [Fact]
    public async Task Assigned_by_and_date_only_come_from_assignments_that_apply_to_the_student()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (inClass, inClassId, _) = await kit.CreateStudentAsync();
        var (outsider, _, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("GD-"), name = "Lớp giao đề" });
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { inClassId } });
        // Đề công khai có gán cho lớp: học viên ngoài lớp vẫn thấy đề nhưng không được biết dòng gán của lớp khác
        var exam = await kit.CreatePublishedExamAsync(assignClassroomIds: [cls.Data.Id]);

        var mine = await FindAsync(inClass, exam.Code);
        var others = await FindAsync(outsider, exam.Code);

        mine.AssignedByName.Should().NotBeNullOrEmpty();
        mine.AssignedAt.Should().NotBeNull();
        (others.AssignedByName, others.AssignedAt).Should().Be((null, null));
    }

    /// <summary>D-86: đề đã gán trực tiếp rồi mới gán cho lớp (hoặc ngược lại) thì ngày giao và người giao theo lần gán sau cùng.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Assigned_by_and_date_follow_the_latest_applicable_assignment(bool classLast)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var classId = await EssaySubmissionKit.CreateClassAsync(kit, "Lớp gán sau", null, studentId);
        var otherClassId = await EssaySubmissionKit.CreateClassAsync(kit, "Lớp khác", null);
        var exam = await kit.CreatePublishedExamAsync(assignUserIds: [studentId], assignClassroomIds: [classId, otherClassId]);
        var (_, teacherId, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit);
        var older = new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc);
        var latest = older.AddDays(2);
        await SetAsync(a => a.UserId == studentId, classLast ? older : latest, classLast ? null : teacherId);
        await SetAsync(a => a.ClassroomId == classId, classLast ? latest : older, classLast ? teacherId : null);
        await SetAsync(a => a.ClassroomId == otherClassId, latest.AddDays(5), null); // không áp dụng cho học viên

        var card = await FindAsync(student, exam.Code);

        (card.AssignedAt, card.AssignedByName).Should().Be((latest, "Cô Giáo"));

        Task SetAsync(Expression<Func<ExamAssignment, bool>> row, DateTime at, Guid? by) => SqlAsync(db => db.ExamAssignments
            .Where(a => a.ExamId == exam.Id).Where(row)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.CreatedAt, at).SetProperty(a => a.CreatedBy, a => by ?? a.CreatedBy)));
    }

    [Fact]
    public async Task Max_score_follows_score_visibility()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var visible = await kit.CreatePublishedExamAsync();
        var hidden = await kit.CreatePublishedExamAsync(scoreVisibility: "HIDDEN", reviewPolicy: "NEVER");
        var (student, _, _) = await kit.CreateStudentAsync();
        foreach (var id in new[] { visible.Id, hidden.Id })
        {
            var attempt = await AttemptTestKit.StartAsync(student, id);
            await AttemptTestKit.SaveAllCorrectAsync(student, attempt);
            await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        }

        var shown = await FindAsync(student, visible.Code);
        var masked = await FindAsync(student, hidden.Code);

        (shown.OfficialScore, shown.OfficialMaxScore).Should().Be((6m, 6m));
        (masked.OfficialScore, masked.OfficialMaxScore).Should().Be((null, null));
    }

    /// <summary>Tái hiện lỗi L1: lượt hết giờ được hệ thống nộp không có đường xem kết quả.</summary>
    [Fact]
    public async Task Auto_submitted_attempt_is_the_latest_attempt()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var (forced, forcedBody) = await kit.Admin.PostJsonAsync<AdminAttemptDetail>($"/api/admin/attempts/{attempt.AttemptId}/force-submit", new { reason = "Hết giờ" });
        forced.StatusCode.Should().Be(HttpStatusCode.OK);
        forcedBody.Data!.Status.Should().Be("AUTO_SUBMITTED");

        (await FindAsync(student, exam.Code)).LatestAttemptId.Should().Be(attempt.AttemptId);
    }

    [Fact]
    public async Task Keyword_matches_category_name_within_visible_exams_only()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var name = ApiClientExtensions.UniqueName("Hình học không gian ");
        var (_, category) = await kit.Admin.PostJsonAsync<ResultMatrixTests.CreatedId>(
            "/api/question-categories", new { code = ApiClientExtensions.UniqueName("CDK-"), name });
        var open = await CreateInCategoryAsync("PUBLIC");
        var restricted = await CreateInCategoryAsync("ASSIGNED");
        var (student, _, _) = await kit.CreateStudentAsync();

        var (_, page) = await student.GetJsonAsync<Paged<StudentExamCard>>($"/api/student/exams?keyword={Uri.EscapeDataString(name)}");

        var item = page.Data!.Items.Should().ContainSingle().Subject;
        (item.ExamId, item.CategoryName).Should().Be((open, name));
        page.Data.Items.Should().NotContain(e => e.ExamId == restricted);

        async Task<Guid> CreateInCategoryAsync(string accessMode)
        {
            var (_, question) = await kit.Admin.PostJsonAsync<ResultMatrixTests.CreatedId>("/api/questions", new
            {
                content = "Câu hỏi",
                categoryId = category.Data!.Id,
                questionType = "SINGLE_CHOICE",
                options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
            });
            var (_, exam) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new
            {
                code = ApiClientExtensions.UniqueName("KW-"),
                name = "Đề theo chuyên đề",
                categoryId = category.Data.Id,
                maxAttempts = 1,
                accessMode,
                durationMinutes = 30,
                passPercentage = 50,
                reviewPolicy = "NEVER",
                scoreVisibility = "IMMEDIATE",
            });
            var versionUrl = $"/api/exams/{exam.Data!.Id}/versions/{exam.Data.DraftVersionId}";
            await kit.Admin.PostJsonAsync<object>($"{versionUrl}/questions", new { questionIds = new[] { question.Data!.Id }, score = 1 });
            if (accessMode == "ASSIGNED")
            {
                var (_, someoneElse, _) = await kit.CreateStudentAsync();
                await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/exams/{exam.Data.Id}/assignments", new { userIds = new[] { someoneElse } });
            }

            (await kit.Admin.PostJsonAsync<object>($"{versionUrl}/publish")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
            return exam.Data.Id;
        }
    }

    /// <summary>AC-427: lọc theo loại đề; nhiều đề trùng giờ mở, trùng tên thì chia trang không trùng, không sót.</summary>
    [Fact]
    public async Task Kind_filter_and_paging_are_complete_when_exams_tie()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("KIND-"), name = "Lớp lọc loại đề" });
        var classId = cls.Data!.Id;
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{classId}/students", new { userIds = new[] { studentId } });
        var graded = new List<Guid>();
        for (var i = 0; i < 7; i++)
        {
            graded.Add((await kit.CreatePublishedExamAsync(assignClassroomIds: [classId])).Id);
        }

        var practice = (await kit.CreatePublishedExamAsync(assignClassroomIds: [classId], kind: "PRACTICE")).Id;
        await SqlAsync(db => db.Exams.Where(e => graded.Contains(e.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Name, "Đề trùng tên").SetProperty(e => e.StartAt, (DateTime?)null)));

        var seen = new List<Guid>();
        for (var page = 1; page <= 4; page++)
        {
            var (_, body) = await student.GetJsonAsync<Paged<StudentExamCard>>($"/api/student/exams?classroomId={classId}&kind=GRADED&page={page}&pageSize=2");
            body.Data!.TotalCount.Should().Be(7);
            seen.AddRange(body.Data.Items.Select(e => e.ExamId));
        }

        seen.Should().Equal(graded.OrderBy(id => id.ToString(), StringComparer.Ordinal));
        var (_, practiceOnly) = await student.GetJsonAsync<Paged<StudentExamCard>>($"/api/student/exams?classroomId={classId}&kind=PRACTICE");
        practiceOnly.Data!.Items.Select(e => e.ExamId).Should().Equal(practice);
        var (_, all) = await student.GetJsonAsync<Paged<StudentExamCard>>($"/api/student/exams?classroomId={classId}");
        all.Data!.TotalCount.Should().Be(8);
    }

    /// <summary>D-86: danh sách được giao có mọi đề chấm điểm và chỉ những đề luyện được gán cho học viên.</summary>
    [Fact]
    public async Task Assigned_list_holds_graded_exams_and_assigned_practice_exams_only()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var (outsider, _, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("DG-"), name = "Lớp được giao" });
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentId } });
        // Đề công khai có gán lớp và đề luyện công khai không gán ai
        var assigned = await kit.CreatePublishedExamAsync(assignClassroomIds: [cls.Data.Id], kind: "PRACTICE");
        var open = await kit.CreatePublishedExamAsync(kind: "PRACTICE");
        var graded = await kit.CreatePublishedExamAsync();

        (await IdsAsync(student, assigned.Code)).Should().Equal(assigned.Id);
        (await IdsAsync(student, open.Code)).Should().BeEmpty();
        (await IdsAsync(student, graded.Code)).Should().Equal(graded.Id);
        (await IdsAsync(outsider, assigned.Code)).Should().BeEmpty();

        static async Task<List<Guid>> IdsAsync(HttpClient client, string code)
        {
            var (_, page) = await client.GetJsonAsync<Paged<StudentExamCard>>($"/api/student/exams?assigned=true&keyword={code}");
            return page.Data!.Items.Select(e => e.ExamId).ToList();
        }
    }

    /// <summary>AC-429: lịch sử lọc theo tháng nộp giờ Việt Nam; lượt luyện của tháng cũ không bị lượt luyện tháng sau che mất.</summary>
    [Fact]
    public async Task History_month_filter_uses_vietnam_time_and_keeps_each_month_complete()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var practice = await kit.CreatePublishedExamAsync(kind: "PRACTICE");
        var graded = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        // 23:59:59 ngày 31/10 và 00:00 ngày 01/11 giờ Việt Nam
        var october = await SubmitAtAsync(practice.Id, new DateTime(2026, 10, 31, 16, 59, 59, DateTimeKind.Utc));
        var novemberPractice = await SubmitAtAsync(practice.Id, new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc));
        var novemberGraded = await SubmitAtAsync(graded.Id, new DateTime(2026, 11, 30, 16, 59, 59, DateTimeKind.Utc));
        await AttemptTestKit.StartAsync(student, practice.Id);

        (await MonthAsync("2026-10")).Should().Equal(october);
        (await MonthAsync("2026-11")).Should().BeEquivalentTo([novemberPractice, novemberGraded]);
        (await MonthAsync("2026-12")).Should().BeEmpty();
        var (_, second) = await student.GetJsonAsync<Paged<HistoryAttempt>>("/api/student/history?month=2026-11&page=2&pageSize=1");
        (second.Data!.TotalCount, second.Data.Items.Count).Should().Be((2, 1));

        foreach (var invalid in new[] { "2026-13", "11/2026", "1999-01" })
        {
            var (response, body) = await student.GetJsonAsync<object>($"/api/student/history?month={Uri.EscapeDataString(invalid)}");
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, invalid);
            body.Errors.Should().Contain(e => e.Field == "month");
        }

        async Task<List<Guid>> MonthAsync(string month)
        {
            var (_, page) = await student.GetJsonAsync<Paged<HistoryAttempt>>($"/api/student/history?month={month}&pageSize=100");
            return page.Data!.Items.Select(i => i.AttemptId).ToList();
        }

        async Task<Guid> SubmitAtAsync(Guid examId, DateTime submittedAt)
        {
            var attempt = await AttemptTestKit.StartAsync(student, examId);
            (await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
            await SqlAsync(db => db.ExamAttempts.Where(a => a.Id == attempt.AttemptId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.SubmittedAt, (DateTime?)submittedAt)));
            return attempt.AttemptId;
        }
    }

    public sealed record HistoryAttempt(Guid AttemptId);

    private async Task SqlAsync(Func<ELearningDbContext, Task<int>> run)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        (await run(scope.ServiceProvider.GetRequiredService<ELearningDbContext>())).Should().BePositive();
    }

    private static async Task<StudentExamCard> FindAsync(HttpClient student, string code)
    {
        var (response, page) = await student.GetJsonAsync<Paged<StudentExamCard>>($"/api/student/exams?keyword={Uri.EscapeDataString(code)}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return page.Data!.Items.Single(e => e.Code == code);
    }
}
