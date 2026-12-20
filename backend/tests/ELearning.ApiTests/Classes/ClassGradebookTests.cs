using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Classes;

public sealed record GradebookCell(string? Status, decimal? AssessmentScore, decimal? HomeworkScore);

public sealed record GradebookStudent(
    Guid UserId, int Order, List<GradebookCell?> Cells, decimal? SessionAverage, decimal? FinalScore, decimal? MonthScore, int? Rank, int Absences);

public sealed record GradebookSession(DateOnly SessionDate);

public sealed record Gradebook(int Year, int Month, List<GradebookSession> Sessions, List<GradebookStudent> Students, decimal? ClassAverage);

/// <summary>Bảng điểm lớp theo tháng (D-74).</summary>
[Collection(ApiCollection.Name)]
public class ClassGradebookTests(ApiFactory factory)
{
    [Fact]
    public async Task Gradebook_averages_assessment_and_homework_skips_absences_and_ranks_final_score_first()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentA, _) = await kit.CreateStudentAsync();
        var (_, studentB, _) = await kit.CreateStudentAsync();
        var (_, studentC, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("BD-"), name = "Lớp bảng điểm" });
        var classId = cls.Data!.Id;
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{classId}/students", new { userIds = new[] { studentA, studentB, studentC } });

        async Task Save(string day, params object[] records) =>
            (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{day}", new { records }))
                .Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        await Save("2026-11-03",
            new { studentId = studentA, status = "PRESENT", assessmentScore = 6m, homeworkStatus = "DONE", homeworkScore = 8m },
            new { studentId = studentB, status = "PRESENT", homeworkStatus = "EXCELLENT", homeworkScore = 10m });
        await Save("2026-11-05",
            new { studentId = studentA, status = "UNEXCUSED" },
            new { studentId = studentB, status = "PRESENT", assessmentScore = 9m, homeworkStatus = "EXCELLENT", homeworkScore = 9m });
        await Save("2026-12-01", new { studentId = studentA, status = "PRESENT", assessmentScore = 1m });
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/homework-report/2026/11/students/{studentA}", new { finalScore = 9m }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        var (_, book) = await kit.Admin.GetJsonAsync<Gradebook>($"/api/attendance/classes/{classId}/gradebook?month=2026-11");
        book.Data!.Sessions.Select(s => s.SessionDate).Should().Equal(new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 5));
        var a = book.Data.Students.Single(s => s.UserId == studentA);
        var b = book.Data.Students.Single(s => s.UserId == studentB);
        var c = book.Data.Students.Single(s => s.UserId == studentC);

        // A: (6 + 8) / 2 = 7, buổi vắng bỏ qua; điểm tháng = (7 + 9) / 2 = 8
        (a.SessionAverage, a.FinalScore, a.MonthScore, a.Absences, a.Cells[1]!.Status).Should().Be((7m, 9m, 8m, 1, "UNEXCUSED"));
        // B: (10 + 9 + 9) / 3; chưa có KT tháng thì điểm tháng = TB buổi và xếp sau người đã có KT tháng
        (b.SessionAverage, b.MonthScore, b.Rank).Should().Be((9.33m, 9.33m, 2));
        a.Rank.Should().Be(1);
        (c.MonthScore, c.Rank, c.Cells.All(x => x is null)).Should().Be(((decimal?)null, (int?)null, true));
        book.Data.Students.Select(s => s.Order).Should().Equal(1, 2, 3);

        (await kit.Admin.GetJsonAsync<object>($"/api/attendance/classes/{classId}/gradebook?month=2026-13")).Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await kit.Admin.GetJsonAsync<object>($"/api/attendance/classes/{Guid.NewGuid()}/gradebook")).Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await student.GetJsonAsync<object>($"/api/attendance/classes/{classId}/gradebook")).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
