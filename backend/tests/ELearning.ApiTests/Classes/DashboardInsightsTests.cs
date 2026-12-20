using System.Globalization;
using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Classes;

public sealed record InsightWatch(Guid StudentId, string ClassCode, decimal? AssessmentAverage, decimal? HomeworkAverage, decimal? MonthlyScore, int Absences, int Sessions);

public sealed record InsightTopStudent(Guid StudentId, decimal Average);

public sealed record InsightTopClass(string ClassCode, List<InsightTopStudent> Top);

public sealed record InsightNewStudent(Guid StudentId, List<string> ClassCodes);

public sealed record Insights(int Year, int Month, int ActiveClasses, List<InsightWatch> Watchlist, List<InsightTopClass> TopByClass, List<InsightNewStudent> NewStudents);

public sealed record AttentionStudent(Guid StudentId, bool NeedsAttention);

public sealed record AttentionSession(List<AttentionStudent> Students);

/// <summary>Cột "Cần chú ý" ở Điểm danh và trang Tổng quan theo tháng (D-73).</summary>
[Collection(ApiCollection.Name)]
public class DashboardInsightsTests(ApiFactory factory)
{
    [Fact]
    public async Task Flagged_students_appear_in_watchlist_with_month_scores_and_top_by_class()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentA, _) = await kit.CreateStudentAsync();
        var (_, studentB, _) = await kit.CreateStudentAsync();
        var code = ApiClientExtensions.UniqueName("TQ-");
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code, name = "Lớp tổng quan" });
        var classId = cls.Data!.Id;
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{classId}/students", new { userIds = new[] { studentA, studentB } });

        var today = factory.Time.GetUtcNow().UtcDateTime.AddHours(7);
        var day = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{day}", new
        {
            records = new object[]
            {
                new { studentId = studentA, status = "LATE", assessmentScore = 4.5m },
                new { studentId = studentB, status = "PRESENT", homeworkStatus = "DONE", homeworkScore = 8.5m },
            },
        })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        var attention = $"/api/attendance/classes/{classId}/students/{studentA}/attention";
        (await kit.Admin.SendJsonAsync<bool>(HttpMethod.Put, attention, new { flagged = true })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        (await student.SendJsonAsync<object>(HttpMethod.Put, attention, new { flagged = false })).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/students/{Guid.NewGuid()}/attention", new { flagged = true }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var (_, session) = await kit.Admin.GetJsonAsync<AttentionSession>($"/api/attendance/classes/{classId}/sessions/{day}");
        session.Data!.Students.Single(s => s.StudentId == studentA).NeedsAttention.Should().BeTrue();
        session.Data.Students.Single(s => s.StudentId == studentB).NeedsAttention.Should().BeFalse();

        var url = $"/api/admin/dashboard/insights?year={today.Year}&month={today.Month}";
        var (_, insights) = await kit.Admin.GetJsonAsync<Insights>(url);
        var watch = insights.Data!.Watchlist.Single(w => w.StudentId == studentA);
        (watch.ClassCode, watch.Absences, watch.Sessions, watch.HomeworkAverage, watch.AssessmentAverage).Should().Be((code, 0, 1, (decimal?)null, (decimal?)4.5m));
        insights.Data.Watchlist.Should().NotContain(w => w.StudentId == studentB);
        insights.Data.TopByClass.Single(c => c.ClassCode == code).Top.Should().ContainSingle(t => t.StudentId == studentB && t.Average == 8.5m);
        insights.Data.NewStudents.Single(n => n.StudentId == studentA).ClassCodes.Should().Equal(code);

        // Bỏ đánh dấu: rời khỏi danh sách
        await kit.Admin.SendJsonAsync<bool>(HttpMethod.Put, attention, new { flagged = false });
        var (_, after) = await kit.Admin.GetJsonAsync<Insights>(url);
        after.Data!.Watchlist.Should().NotContain(w => w.StudentId == studentA);

        (await kit.Admin.GetJsonAsync<object>("/api/admin/dashboard/insights?year=2026&month=13")).Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await student.GetJsonAsync<object>(url)).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
