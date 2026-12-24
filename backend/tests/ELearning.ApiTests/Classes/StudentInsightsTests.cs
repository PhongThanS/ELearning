using System.Globalization;
using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Classes;

public sealed record StudentTop(int Rank, string FullName, decimal MonthScore);

public sealed record StudentMonthSummary(
    decimal? MonthScore, decimal? FinalScore, decimal? AssessmentAverage, decimal? HomeworkAverage, int? Rank, int StudentCount, List<StudentTop> Top);

public sealed record LeaderboardEntry(int Rank, Guid StudentId, int ExamCount, decimal? AverageScore);

public sealed record Leaderboard(List<LeaderboardEntry> Top, LeaderboardEntry? Me, int StudentCount);

public sealed record HistoryRow(Guid ExamId, bool ScoreVisible, int? CorrectCount, int? TotalQuestion);

public sealed record HistoryPage(List<HistoryRow> Items);

/// <summary>Thẻ Điểm tháng và bảng xếp hạng tháng của cổng học viên (D-75).</summary>
[Collection(ApiCollection.Name)]
public class StudentInsightsTests(ApiFactory factory)
{
    [Fact]
    public async Task Month_summary_shows_own_scores_and_class_top_and_leaderboard_only_counts_classmates()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (clientA, studentA, _) = await kit.CreateStudentAsync();
        var (clientB, studentB, _) = await kit.CreateStudentAsync();
        var (_, studentC, _) = await kit.CreateStudentAsync();
        var (clientD, studentD, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("HV-"), name = "Lớp học viên" });
        var (_, other) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("HV-"), name = "Lớp khác" });
        var classId = cls.Data!.Id;
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{classId}/students", new { userIds = new[] { studentA, studentB, studentC } });
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{other.Data!.Id}/students", new { userIds = new[] { studentD } });

        var today = factory.Time.GetUtcNow().UtcDateTime.AddHours(7);
        var day = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{day}", new
        {
            records = new object[]
            {
                new { studentId = studentA, status = "PRESENT", assessmentScore = 8m, homeworkStatus = "DONE", homeworkScore = 6m },
                new { studentId = studentB, status = "PRESENT", homeworkStatus = "EXCELLENT", homeworkScore = 9m },
            },
        })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/attendance/classes/{classId}/homework-report/{today.Year}/{today.Month}/students/{studentA}", new { finalScore = 9m });

        var (_, summary) = await clientA.GetJsonAsync<StudentMonthSummary>($"/api/student/classes/{classId}/month-summary");
        var s = summary.Data!;
        (s.MonthScore, s.FinalScore, s.AssessmentAverage, s.HomeworkAverage, s.Rank, s.StudentCount).Should().Be((8m, 9m, 8m, 6m, 1, 3));
        s.Top.Select(t => (t.Rank, t.MonthScore)).Should().Equal((1, 8m), (2, 9m));
        (await clientA.GetJsonAsync<object>($"/api/student/classes/{other.Data.Id}/month-summary")).Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await clientA.GetJsonAsync<object>($"/api/student/classes/{classId}/month-summary?month=2026-13")).Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A làm 2 đề (1 đề ẩn điểm), B làm 1 đề, D (lớp khác) làm 2 đề
        var visible = await kit.CreatePublishedExamAsync();
        var hidden = await kit.CreatePublishedExamAsync(scoreVisibility: "HIDDEN");
        async Task Submit(HttpClient c, Guid examId)
        {
            var attempt = await AttemptTestKit.StartAsync(c, examId);
            await AttemptTestKit.SaveAllCorrectAsync(c, attempt);
            (await c.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await Submit(clientA, visible.Id);
        await Submit(clientA, hidden.Id);
        await Submit(clientB, visible.Id);
        await Submit(clientD, visible.Id);
        await Submit(clientD, hidden.Id);

        var (_, board) = await clientA.GetJsonAsync<Leaderboard>("/api/student/leaderboard");
        board.Data!.Top.Select(t => (t.Rank, t.StudentId, t.ExamCount, t.AverageScore))
            .Should().Equal((1, studentA, 2, (decimal?)10m), (2, studentB, 1, (decimal?)10m));
        board.Data.Me!.Rank.Should().Be(1);
        board.Data.StudentCount.Should().Be(3);
        board.Data.Top.Should().NotContain(t => t.StudentId == studentD);

        // API của học viên không bao giờ lộ trường đáp án
        string[] answerKeys = ["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation"];
        foreach (var url in new[] { $"/api/student/classes/{classId}/month-summary", "/api/student/leaderboard", "/api/student/history" })
        {
            AttemptTestKit.AllPropertyNames(await clientA.GetStringAsync(url)).Should().NotContain(answerKeys, url);
        }

        // Số câu đúng chỉ có khi được xem điểm
        var (_, history) = await clientA.GetJsonAsync<HistoryPage>("/api/student/history");
        var shown = history.Data!.Items.Single(i => i.ExamId == visible.Id);
        (shown.ScoreVisible, shown.CorrectCount, shown.TotalQuestion).Should().Be((true, 5, 5));
        var secret = history.Data.Items.Single(i => i.ExamId == hidden.Id);
        (secret.ScoreVisible, secret.CorrectCount, secret.TotalQuestion).Should().Be((false, (int?)null, (int?)null));
    }

    [Fact]
    public async Task Leaderboard_ranks_by_average_score_before_number_of_exams()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (clientA, studentA, _) = await kit.CreateStudentAsync();
        var (clientB, studentB, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("HV-"), name = "Lớp xếp hạng" });
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentA, studentB } });
        var first = await kit.CreatePublishedExamAsync();
        var second = await kit.CreatePublishedExamAsync();

        // A làm nhiều đề hơn nhưng bỏ trắng; B làm một đề và đúng hết
        foreach (var exam in new[] { first, second })
        {
            var blank = await AttemptTestKit.StartAsync(clientA, exam.Id);
            (await clientA.PostJsonAsync<object>($"/api/student/attempts/{blank.AttemptId}/submit")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var full = await AttemptTestKit.StartAsync(clientB, first.Id);
        await AttemptTestKit.SaveAllCorrectAsync(clientB, full);
        (await clientB.PostJsonAsync<object>($"/api/student/attempts/{full.AttemptId}/submit")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        var (_, board) = await clientA.GetJsonAsync<Leaderboard>("/api/student/leaderboard");
        board.Data!.Top.Select(t => (t.Rank, t.StudentId, t.ExamCount, t.AverageScore))
            .Should().Equal((1, studentB, 1, (decimal?)10m), (2, studentA, 2, (decimal?)0m));
        board.Data.Me!.Rank.Should().Be(2);
    }
}
