using System.Net;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Classes;

public sealed record ScoreItem(Guid ExamId, string ExamCode, string ExamName, DateTime SubmittedAt, DateOnly SubmittedDate, decimal TotalScore, decimal MaxScore, decimal Score10, bool PendingManual);

public sealed record ScoreStudent(Guid UserId, string UserName, string FullName, List<ScoreItem> Items, int CountedExams, decimal TotalScore10, decimal? Average10);

public sealed record ScoreReport(Guid ClassroomId, string ClassroomCode, int Year, int Month, List<ScoreStudent> Students, decimal? ClassAverage10);

/// <summary>Báo cáo điểm trung bình tháng của lớp: điểm quy thang 10, ĐTB = tổng / số bài, xếp cao → thấp.</summary>
[Collection(ApiCollection.Name)]
public class ClassScoreReportTests(ApiFactory factory)
{
    [Fact]
    public async Task Report_averages_scores_on_scale_10_sorted_high_to_low_and_exports_excel()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (good, goodId, _) = await kit.CreateStudentAsync();
        var (weak, weakId, _) = await kit.CreateStudentAsync();
        var (_, idleId, _) = await kit.CreateStudentAsync();
        var (outsider, _, _) = await kit.CreateStudentAsync();
        var (_, classroom) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new
        {
            code = ApiClientExtensions.UniqueName("SR-"),
            name = "Lớp báo cáo điểm",
        });
        var classId = classroom.Data!.Id;
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{classId}/students", new { userIds = new[] { goodId, weakId, idleId } });
        var exam = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignClassroomIds: [classId]);

        // Học sinh giỏi đúng hết (6/6 điểm = 10); học sinh yếu chỉ đúng câu 1 (1/6 điểm = 1,67); học sinh thứ ba không làm
        var goodAttempt = await AttemptTestKit.StartAsync(good, exam.Id);
        await AttemptTestKit.SaveAllCorrectAsync(good, goodAttempt);
        await good.PostJsonAsync<object>($"/api/student/attempts/{goodAttempt.AttemptId}/submit");
        var weakAttempt = await AttemptTestKit.StartAsync(weak, exam.Id);
        var first = weakAttempt.Questions.OrderBy(q => q.Order).First();
        await AttemptTestKit.SaveAsync(weak, weakAttempt, [AttemptTestKit.Merge(AttemptTestKit.CorrectAnswers[0], first.Id, 1)]);
        await weak.PostJsonAsync<object>($"/api/student/attempts/{weakAttempt.AttemptId}/submit");

        var (response, body) = await kit.Admin.GetJsonAsync<ScoreReport>($"/api/classes/{classId}/score-report");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var report = body.Data!;
        report.Students.Select(s => s.UserId).Should().Equal([goodId, weakId, idleId], "ĐTB cao → thấp, chưa có bài xuống cuối");
        var top = report.Students[0];
        top.Items.Should().ContainSingle(i => i.ExamId == exam.Id && i.Score10 == 10m && i.TotalScore == 6m && i.MaxScore == 6m);
        top.Average10.Should().Be(10m);
        report.Students[1].Average10.Should().Be(1.67m);
        report.Students[1].TotalScore10.Should().Be(1.67m);
        report.Students[2].Items.Should().BeEmpty();
        report.Students[2].Average10.Should().BeNull();
        report.ClassAverage10.Should().Be(5.84m, "trung bình ĐTB của học sinh có bài: (10 + 1,67) / 2");

        // Tháng khác: không có bài; tháng sai định dạng: 400
        var (_, oldMonth) = await kit.Admin.GetJsonAsync<ScoreReport>($"/api/classes/{classId}/score-report?month=2001-01");
        oldMonth.Data!.Students.Should().OnlyContain(s => s.Items.Count == 0 && s.Average10 == null);
        var (bad, _) = await kit.Admin.GetJsonAsync<object>($"/api/classes/{classId}/score-report?month=13-2026");
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Xuất Excel
        var export = await kit.Admin.GetAsync($"/api/classes/{classId}/score-report/export");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        (await export.Content.ReadAsByteArrayAsync()).Length.Should().BeGreaterThan(1000);

        // Lớp không tồn tại → 404; học viên không có quyền → 403
        var (missing, _) = await kit.Admin.GetJsonAsync<object>($"/api/classes/{Guid.NewGuid()}/score-report");
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var (forbidden, _) = await outsider.GetJsonAsync<object>($"/api/classes/{classId}/score-report");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
