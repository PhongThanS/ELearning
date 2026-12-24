using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>Chấm tay câu tự luận theo phiên bản đề (D-80; AC-502 tới AC-507).</summary>
[Collection(ApiCollection.Name)]
public class ManualEssayGradingTests(ApiFactory factory)
{
    private sealed record EssayResult(
        bool ScoreVisible, decimal? TotalScore, decimal? MaxScore, decimal? Percentage, bool? Passed, bool PendingManualGrading,
        bool ReviewAvailable, decimal? AutoScore, decimal? AutoMaxScore, List<EssayReview>? Questions);

    private sealed record EssayReview(string Type, decimal Score, decimal MaxScore, string? ManualComment, List<AnswerImage>? Images);

    private sealed record GradingItem(
        Guid AttemptId, Guid AttemptQuestionId, string? AnswerText, string? Explanation, decimal MaxScore, decimal? ManualScore, List<AnswerImage>? Images);

    private sealed record GradeResult(decimal TotalScore, decimal MaxScore, bool? Passed, int PendingManualCount);

    private sealed record VersionMode(Guid Id, string Status, string EssayGradingMode, decimal MaxScore, string RowVersion);

    private sealed record Submitted(AttemptTestKit Kit, ExamDetail Exam, HttpClient Student, AttemptView Attempt, AttemptQuestionView Essay, EssayResult Result, Guid StudentId);

    /// <summary>Đề 6 điểm tự động + 3 điểm tự luận; học sinh làm đúng hết phần tự động.</summary>
    private async Task<Submitted> SubmitAsync(string? essayText, string scoreVisibility = "IMMEDIATE", bool image = false, decimal essayScore = 3)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay(score: essayScore)], scoreVisibility: scoreVisibility);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var essay = attempt.Questions.Single(q => q.Type == "ESSAY");
        var answers = attempt.Questions.Where(q => q.Type != "ESSAY").OrderBy(q => q.Order)
            .Select((q, i) => AttemptTestKit.Merge(AttemptTestKit.CorrectAnswers[i], q.Id, 1)).ToList();
        if (essayText is not null)
        {
            answers.Add(AttemptTestKit.Merge(new { answerText = essayText }, essay.Id, 1));
        }

        await AttemptTestKit.SaveAsync(student, attempt, answers);
        if (image)
        {
            (await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essay.Id, EssaySubmissionKit.Png)).Response
                .StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var (_, result) = await student.PostJsonAsync<EssayResult>($"/api/student/attempts/{attempt.AttemptId}/submit");
        return new Submitted(kit, exam, student, attempt, essay, result.Data!, studentId);
    }

    private static Task<(HttpResponseMessage Response, Envelope<GradeResult> Body)> GradeAsync(HttpClient client, Submitted s, decimal score, string? comment = null) =>
        client.PostJsonAsync<GradeResult>(
            $"/api/admin/attempts/{s.Attempt.AttemptId}/questions/{s.Essay.Id}/manual-grade", new { score, comment });

    private static async Task<EssayResult> ResultAsync(Submitted s) =>
        (await s.Student.GetJsonAsync<EssayResult>($"/api/student/attempts/{s.Attempt.AttemptId}/result")).Body.Data!;

    [Fact]
    public async Task New_graded_version_counts_essays_in_the_maximum_and_none_mode_does_not()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var manual = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()]);
        var none = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], essayGradingMode: "NONE");
        var practice = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], essayGradingMode: "MANUAL", kind: "PRACTICE");

        async Task<VersionMode> VersionAsync(ExamDetail exam) =>
            (await kit.Admin.GetJsonAsync<VersionMode>($"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}")).Body.Data!;

        var m = await VersionAsync(manual);
        (m.EssayGradingMode, m.MaxScore).Should().Be(("MANUAL", 9m));
        var n = await VersionAsync(none);
        (n.EssayGradingMode, n.MaxScore).Should().Be(("NONE", 6m));
        var p = await VersionAsync(practice);
        (p.EssayGradingMode, p.MaxScore).Should().Be(("NONE", 6m), "đề luyện không bao giờ chấm tay");

        // Đã phát hành: không đổi được; phiên bản mới chép từ bản cũ giữ chế độ và đổi được khi còn nháp
        var body = new { durationMinutes = 30, essayGradingMode = "NONE", scoreVisibility = "IMMEDIATE", reviewPolicy = "AFTER_SUBMIT", rowVersion = m.RowVersion };
        var (locked, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/exams/{manual.Id}/versions/{m.Id}", body);
        locked.IsSuccessStatusCode.Should().BeFalse();
        (await VersionAsync(manual)).EssayGradingMode.Should().Be("MANUAL");
    }

    [Fact]
    public async Task Pending_essay_hides_total_and_review_but_shows_the_auto_part()
    {
        var s = await SubmitAsync("x = 60");

        s.Essay.Score.Should().Be(3m, "câu tự luận chấm tay hiện điểm thật khi làm bài");
        s.Result.PendingManualGrading.Should().BeTrue();
        (s.Result.TotalScore, s.Result.Percentage, s.Result.Passed, s.Result.Questions).Should().Be((null, null, null, null));
        (s.Result.AutoScore, s.Result.AutoMaxScore).Should().Be((6m, 6m));

        var hidden = await SubmitAsync("x = 60", scoreVisibility: "HIDDEN");
        (hidden.Result.AutoScore, hidden.Result.AutoMaxScore).Should().Be((null, null), "chính sách ẩn điểm");
    }

    [Fact]
    public async Task Grading_publishes_the_total_and_keeps_an_audit_trail()
    {
        var s = await SubmitAsync("x = 60", image: true);

        var (_, queue) = await s.Kit.Admin.GetJsonAsync<Paged<GradingItem>>($"/api/admin/exams/{s.Exam.Id}/manual-grading?status=PENDING");
        var item = queue.Data!.Items.Should().ContainSingle().Subject;
        (item.AnswerText, item.Explanation, item.MaxScore).Should().Be(("x = 60", "LOIGIAI-MAU", 3m));
        item.Images.Should().ContainSingle();

        var (_, first) = await GradeAsync(s.Kit.Admin, s, 1.5m, "Thiếu kết luận");
        (first.Data!.TotalScore, first.Data.MaxScore, first.Data.Passed, first.Data.PendingManualCount).Should().Be((7.5m, 9m, true, 0));
        var (_, again) = await GradeAsync(s.Kit.Admin, s, 3m, "Đã xem lại");
        again.Data!.TotalScore.Should().Be(9m);

        var result = await ResultAsync(s);
        (result.TotalScore, result.Percentage, result.Passed, result.PendingManualGrading).Should().Be((9m, 100m, true, false));
        var review = result.Questions!.Single(q => q.Type == "ESSAY");
        (review.Score, review.MaxScore, review.ManualComment).Should().Be((3m, 3m, "Đã xem lại"));
        review.Images.Should().ContainSingle();
        (await s.Kit.Admin.GetJsonAsync<Paged<GradingItem>>($"/api/admin/exams/{s.Exam.Id}/manual-grading?status=GRADED")).Body.Data!.Items
            .Should().ContainSingle().Which.ManualScore.Should().Be(3m);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var attemptId = s.Attempt.AttemptId.ToString();
        var logs = await db.AuditLogs.Where(l => l.Action == "ANSWER_MANUALLY_GRADED" && l.NewValue!.Contains(attemptId))
            .OrderBy(l => l.CreatedAt).ThenBy(l => l.Id).ToListAsync();
        logs.Should().HaveCount(2);
        logs[1].OldValue.Should().Contain("1.5");
        logs[1].NewValue.Should().Contain("3");
    }

    [Fact]
    public async Task Blank_essay_is_zero_and_never_waits()
    {
        var s = await SubmitAsync(essayText: null);

        (s.Result.PendingManualGrading, s.Result.TotalScore, s.Result.MaxScore).Should().Be((false, 6m, 9m));
        var (response, body) = await GradeAsync(s.Kit.Admin, s, 1m);
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.Errors.Single().Code.Should().Be("ANSWER_EMPTY");
    }

    [Theory]
    [InlineData(-0.25)]
    [InlineData(3.25)]
    [InlineData(3.01)]
    [InlineData(1.333)]
    public async Task Invalid_scores_are_rejected(double score)
    {
        var s = await SubmitAsync("x = 60");

        var (response, _) = await GradeAsync(s.Kit.Admin, s, (decimal)score);

        response.IsSuccessStatusCode.Should().BeFalse();
        (await ResultAsync(s)).PendingManualGrading.Should().BeTrue();
    }

    /// <summary>AC-23: chấm tay theo 2 chữ số thập phân, không còn bắt buộc bội số 0,25.</summary>
    [Fact]
    public async Task Manual_score_takes_two_decimals_up_to_the_question_score()
    {
        var s = await SubmitAsync("x = 60", essayScore: 1.5m);

        foreach (var accepted in new[] { 0.7m, 1.33m, 0m, 1.5m })
        {
            (await GradeAsync(s.Kit.Admin, s, accepted)).Body.Data!.TotalScore.Should().Be(6m + accepted);
        }

        foreach (var rejected in new[] { 1.6m, 0.333m })
        {
            (await GradeAsync(s.Kit.Admin, s, rejected)).Response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        }

        (await ResultAsync(s)).TotalScore.Should().Be(7.5m);
    }

    [Fact]
    public async Task Grading_needs_the_permission_and_a_finished_attempt()
    {
        var s = await SubmitAsync("x = 60");
        var (viewer, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptView, Permissions.ResultView);
        var (grader, graderId, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptGrade);
        await EssaySubmissionKit.CreateClassAsync(s.Kit, "Lớp người chấm", graderId, s.StudentId); // chỉ chấm được lớp mình chủ nhiệm (D-90)

        (await GradeAsync(viewer, s, 1m)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GradeAsync(s.Student, s, 1m)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await GradeAsync(grader, s, 1m)).Response.StatusCode.Should().Be(HttpStatusCode.OK);

        await s.Kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{s.Attempt.AttemptId}/cancel", new { reason = "Thi hộ" });
        (await GradeAsync(grader, s, 2m)).Response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Correcting_another_answer_keeps_the_manual_score()
    {
        var s = await SubmitAsync("x = 60");
        await GradeAsync(s.Kit.Admin, s, 2.25m);
        var versionUrl = $"/api/exams/{s.Exam.Id}/versions/{s.Exam.PublishedVersionId}";
        var (_, version) = await s.Kit.Admin.GetJsonAsync<VersionQuestions>(versionUrl);
        var single = version.Data!.Questions.Single(q => q.Content == "Chọn B");

        var (response, _) = await s.Kit.Admin.PostJsonAsync<object>(
            $"{versionUrl}/questions/{single.Id}/answer-key", new { correctOptionCodes = new[] { "A" }, reason = "Nhầm đáp án" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ResultAsync(s)).TotalScore.Should().Be(5m + 2.25m, "chỉ mất điểm câu bị sửa đáp án");
    }

    [Fact]
    public async Task Waiting_attempt_is_not_official_in_results_and_matrix()
    {
        var s = await SubmitAsync("x = 60");
        var url = $"/api/admin/exams/{s.Exam.Id}/results";

        var (_, before) = await s.Kit.Admin.GetJsonAsync<Paged<ResultRow>>($"{url}?official=true");
        var (_, all) = await s.Kit.Admin.GetJsonAsync<Paged<ResultRow>>(url);
        await GradeAsync(s.Kit.Admin, s, 0m);
        var (_, after) = await s.Kit.Admin.GetJsonAsync<Paged<ResultRow>>($"{url}?official=true");
        var (_, matrix) = await s.Kit.Admin.GetJsonAsync<Matrix>($"{url}/matrix");

        before.Data!.Items.Should().BeEmpty("còn chờ chấm thì chưa vào điểm chính thức");
        all.Data!.Items.Should().ContainSingle().Which.PendingManualCount.Should().Be(1);
        after.Data!.Items.Should().ContainSingle().Which.TotalScore.Should().Be(6m);
        matrix.Data!.Rows.Items.Single().Cells[^1]!.State.Should().Be("WRONG", "đã chấm 0 điểm");
        matrix.Data.Questions[^1].CorrectCount.Should().Be(0);
    }

    private sealed record ResultRow(Guid AttemptId, decimal TotalScore, int PendingManualCount);

    private sealed record VersionQuestions(List<VersionQuestionRef> Questions);

    private sealed record VersionQuestionRef(Guid Id, string Content);
}
