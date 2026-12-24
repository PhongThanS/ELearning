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
    private async Task<Submitted> SubmitAsync(
        string? essayText, string scoreVisibility = "IMMEDIATE", bool image = false, decimal essayScore = 3, string kind = "GRADED")
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay(score: essayScore)], scoreVisibility: scoreVisibility, kind: kind);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        return await SubmitAsync(kit, exam, student, studentId, essayText, image);
    }

    private static async Task<Submitted> SubmitAsync(
        AttemptTestKit kit, ExamDetail exam, HttpClient student, Guid studentId, string? essayText, bool image)
    {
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
    public async Task New_version_counts_essays_in_the_maximum_and_none_mode_does_not()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var manual = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()]);
        var none = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], essayGradingMode: "NONE");
        var practice = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], kind: "PRACTICE");
        var practiceNone = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], essayGradingMode: "NONE", kind: "PRACTICE");

        async Task<VersionMode> VersionAsync(ExamDetail exam) =>
            (await kit.Admin.GetJsonAsync<VersionMode>($"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}")).Body.Data!;

        var m = await VersionAsync(manual);
        (m.EssayGradingMode, m.MaxScore).Should().Be(("MANUAL", 9m));
        var n = await VersionAsync(none);
        (n.EssayGradingMode, n.MaxScore).Should().Be(("NONE", 6m));
        var p = await VersionAsync(practice);
        (p.EssayGradingMode, p.MaxScore).Should().Be(("MANUAL", 9m), "đề luyện mặc định cũng có giáo viên chấm (D-93)");
        var pn = await VersionAsync(practiceNone);
        (pn.EssayGradingMode, pn.MaxScore).Should().Be(("NONE", 6m));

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

    // ----- Màn chấm tự lưu (D-96) -----

    private sealed record AutosaveResult(decimal TotalScore, int PendingManualCount, string? ManualGradedAt);

    private sealed record AutosaveItem(decimal? ManualScore, string? ManualComment, string? ManualGradedAt);

    private static Task<(HttpResponseMessage Response, Envelope<AutosaveResult> Body)> AutosaveAsync(
        Submitted s, decimal score, string? comment, string? expectedGradedAt) =>
        s.Kit.Admin.PostJsonAsync<AutosaveResult>(
            $"/api/admin/attempts/{s.Attempt.AttemptId}/questions/{s.Essay.Id}/manual-grade", new { score, comment, autosave = true, expectedGradedAt });

    private static async Task<AutosaveItem> GradedItemAsync(Submitted s) =>
        (await s.Kit.Admin.GetJsonAsync<Paged<AutosaveItem>>($"/api/admin/exams/{s.Exam.Id}/manual-grading?status=ALL")).Body.Data!.Items.Single();

    private async Task<int> AuditCountAsync(Submitted s)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var attemptId = s.Attempt.AttemptId.ToString();
        return await db.AuditLogs.CountAsync(l => l.Action == "ANSWER_MANUALLY_GRADED" && l.NewValue!.Contains(attemptId));
    }

    /// <summary>Giờ chấm trả về phải dùng được ngay cho lần lưu sau: đồng hồ có phần lẻ dưới micro giây mà PostgreSQL không giữ.</summary>
    [Fact]
    public async Task Autosave_chains_on_the_returned_time_and_an_unchanged_grade_writes_nothing()
    {
        var s = await SubmitAsync("x = 60");
        var now = factory.Time.GetUtcNow();
        factory.Time.Advance(TimeSpan.FromTicks(TimeSpan.TicksPerMicrosecond - (now.Ticks % TimeSpan.TicksPerMicrosecond) + 7));

        var (_, first) = await AutosaveAsync(s, 1.5m, null, null);
        (first.Data!.TotalScore, first.Data.PendingManualCount).Should().Be((7.5m, 0));
        first.Data.ManualGradedAt.Should().Be((await GradedItemAsync(s)).ManualGradedAt);

        factory.Time.Advance(TimeSpan.FromSeconds(5));
        var (_, second) = await AutosaveAsync(s, 1.5m, "Thiếu kết luận", first.Data.ManualGradedAt);
        second.Data.Should().NotBeNull(string.Join(",", second.Errors.Select(e => e.Code)));
        second.Data!.ManualGradedAt.Should().NotBe(first.Data.ManualGradedAt);
        second.Data.TotalScore.Should().Be(7.5m, "chỉ sửa nhận xét thì tổng điểm giữ nguyên");
        (await ResultAsync(s)).Questions!.Single(q => q.Type == "ESSAY").ManualComment.Should().Be("Thiếu kết luận");
        (await AuditCountAsync(s)).Should().Be(2);

        // Gửi lại đúng nội dung đã ghi, kể cả với giờ chấm cũ (mất phản hồi của lần trước)
        factory.Time.Advance(TimeSpan.FromSeconds(5));
        foreach (var expected in new[] { second.Data.ManualGradedAt, first.Data.ManualGradedAt, null })
        {
            var (_, same) = await AutosaveAsync(s, 1.50m, " Thiếu kết luận ", expected);
            same.Data.Should().Be(second.Data);
        }

        (await AuditCountAsync(s)).Should().Be(2, "không đổi gì thì không ghi audit");
    }

    [Fact]
    public async Task Autosave_never_overwrites_a_grade_it_has_not_seen()
    {
        var s = await SubmitAsync("x = 60");
        (await GradeAsync(s.Kit.Admin, s, 1m, "Người khác")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var seen = (await GradedItemAsync(s)).ManualGradedAt;

        // Màn hình còn thấy "chưa chấm"
        var (unseen, unseenBody) = await AutosaveAsync(s, 2m, "Của tôi", null);
        (unseen.StatusCode, unseenBody.Errors.Single().Code).Should().Be((HttpStatusCode.Conflict, "GRADE_CHANGED"));

        factory.Time.Advance(TimeSpan.FromSeconds(1));
        await GradeAsync(s.Kit.Admin, s, 1.25m, "Người khác sửa lại");
        var (stale, staleBody) = await AutosaveAsync(s, 2m, "Của tôi", seen);
        (stale.StatusCode, staleBody.Errors.Single().Code).Should().Be((HttpStatusCode.Conflict, "GRADE_CHANGED"));
        var current = await GradedItemAsync(s);
        (current.ManualScore, current.ManualComment).Should().Be((1.25m, "Người khác sửa lại"));
        (await AuditCountAsync(s)).Should().Be(2);

        // Người dùng xem điểm mới rồi chọn ghi đè
        (await AutosaveAsync(s, 2m, "Của tôi", current.ManualGradedAt)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GradedItemAsync(s)).ManualScore.Should().Be(2m);
    }

    [Fact]
    public async Task Concurrent_autosaves_from_the_same_starting_point_let_only_one_win()
    {
        var s = await SubmitAsync("x = 60");

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => AutosaveAsync(s, 0.5m + (0.25m * i), null, null)));

        results.Select(r => r.Response.StatusCode).Should().BeEquivalentTo(
            [HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict]);
        (await AuditCountAsync(s)).Should().Be(1);
    }

    /// <summary>D-93: sửa đề, đổi loại đề và tạo phiên bản mới của đề luyện không tự đưa cách chấm về NONE.</summary>
    [Fact]
    public async Task Practice_draft_switches_the_mode_and_keeps_it_through_edits_and_new_versions()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, created) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("LT-"),
            name = "Đề luyện",
            maxAttempts = 1,
            accessMode = "PUBLIC",
            durationMinutes = 0,
            scoreVisibility = "IMMEDIATE",
            reviewPolicy = "AFTER_SUBMIT",
            kind = "PRACTICE",
        });
        var examUrl = $"/api/exams/{created.Data!.Id}";
        var versionUrl = $"{examUrl}/versions/{created.Data.DraftVersionId}";

        async Task<VersionMode> VersionAsync() => (await kit.Admin.GetJsonAsync<VersionMode>(versionUrl)).Body.Data!;
        async Task<string> SetModeAsync(string? mode)
        {
            var (response, body) = await kit.Admin.SendJsonAsync<VersionMode>(HttpMethod.Put, versionUrl, new
            {
                durationMinutes = 0,
                scoreVisibility = "IMMEDIATE",
                reviewPolicy = "AFTER_SUBMIT",
                essayGradingMode = mode,
                rowVersion = (await VersionAsync()).RowVersion,
            });
            response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Code)));
            return body.Data!.EssayGradingMode;
        }

        async Task ChangeKindAsync(string kind)
        {
            var (_, current) = await kit.Admin.GetJsonAsync<RowVersionRef>(examUrl);
            var (response, body) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, examUrl, new
            {
                name = "Đề luyện",
                maxAttempts = 1,
                accessMode = "PUBLIC",
                kind,
                rowVersion = current.Data!.RowVersion,
            });
            response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Code)));
        }

        (await VersionAsync()).EssayGradingMode.Should().Be("MANUAL", "mặc định khi tạo đề");
        (await SetModeAsync("NONE")).Should().Be("NONE");
        (await SetModeAsync("MANUAL")).Should().Be("MANUAL");
        (await SetModeAsync(null)).Should().Be("MANUAL", "không gửi thì giữ nguyên");
        await ChangeKindAsync("GRADED");
        await ChangeKindAsync("PRACTICE");
        (await VersionAsync()).EssayGradingMode.Should().Be("MANUAL");

        var published = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], kind: "PRACTICE");
        var (_, draft) = await kit.Admin.PostJsonAsync<VersionMode>($"/api/exams/{published.Id}/versions", new { });
        (draft.Data!.Status, draft.Data.EssayGradingMode).Should().Be(("DRAFT", "MANUAL"));
        var (_, clone) = await kit.Admin.PostJsonAsync<ExamDetail>($"/api/exams/{published.Id}/clone", new { });
        (await kit.Admin.GetJsonAsync<VersionMode>($"/api/exams/{clone.Data!.Id}/versions/{clone.Data.DraftVersionId}")).Body.Data!
            .EssayGradingMode.Should().Be("MANUAL", "nhân bản giữ chế độ chấm");
    }

    /// <summary>Đề luyện có giáo viên chấm thì câu tự luận phải có điểm; tắt chấm thì không cần (D-82, D-93).</summary>
    [Theory]
    [InlineData("MANUAL", false)]
    [InlineData("NONE", true)]
    public async Task Practice_essay_without_a_score_blocks_publishing_only_when_graded_by_hand(string mode, bool publishable)
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.Mixed());
        var (_, url) = await kit.CreateDraftAsync(kind: "PRACTICE", essayGradingMode: mode);
        await kit.AddItemsAsync(url, file);

        var (response, body) = await kit.Admin.PostJsonAsync<object>($"{url}/publish");

        response.IsSuccessStatusCode.Should().Be(publishable);
        body.Errors.Exists(e => e.Code == "SCORE_MISSING").Should().Be(!publishable);
    }

    /// <summary>Trước đây danh sách phiên bản cộng cả điểm quy tắc bốc câu tự luận dù đề không chấm tự luận.</summary>
    [Theory]
    [InlineData("MANUAL", 3)]
    [InlineData("NONE", 1)]
    public async Task Version_list_counts_essay_pool_rules_only_when_graded_by_hand(string mode, double total)
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.Mixed());
        var (exam, url) = await kit.CreateDraftAsync(kind: "PRACTICE", essayGradingMode: mode);
        await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, questionType = "SINGLE_CHOICE", drawCount = 1, scorePerQuestion = 1 });
        await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, questionType = "ESSAY", drawCount = 1, scorePerQuestion = 2 });

        var (_, versions) = await kit.Admin.GetJsonAsync<List<VersionMode>>($"/api/exams/{exam.Id}/versions");
        var (_, detail) = await kit.Admin.GetJsonAsync<VersionList>($"/api/exams/{exam.Id}");

        versions.Data!.Single().MaxScore.Should().Be((decimal)total);
        detail.Data!.Versions.Single().MaxScore.Should().Be((decimal)total);
        (await kit.VersionAsync(url)).MaxScore.Should().Be((decimal)total);
    }

    /// <summary>AC-17: làm lại từ video hủy lượt cũ nên bài đó rời hàng chờ và không chấm được nữa.</summary>
    [Fact]
    public async Task Restarting_from_a_video_removes_the_old_attempt_from_the_queue()
    {
        var s = await SubmitAsync("x = 60", kind: "PRACTICE");
        var queueUrl = $"/api/admin/exams/{s.Exam.Id}/manual-grading?status=PENDING";
        (await s.Kit.Admin.GetJsonAsync<Paged<GradingItem>>(queueUrl)).Body.Data!.Items.Should().ContainSingle();
        var (_, video) = await s.Kit.Admin.PostJsonAsync<VideoRef>("/api/videos", new
        {
            title = ApiClientExtensions.UniqueName("Bài "),
            videoUrl = "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            practiceExamIds = new[] { s.Exam.Id },
        });

        var (restart, _) = await s.Student.PostJsonAsync<object>(
            $"/api/student/videos/{video.Data!.Id}/practice", new { examId = s.Exam.Id, restart = true });

        restart.StatusCode.Should().Be(HttpStatusCode.OK);
        (await s.Kit.Admin.GetJsonAsync<Paged<GradingItem>>(queueUrl)).Body.Data!.Items.Should().BeEmpty();
        var (response, body) = await GradeAsync(s.Kit.Admin, s, 1m);
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.Errors.Single().Code.Should().Be("RESULT_NOT_AVAILABLE");
    }

    /// <summary>D-93: bài đề luyện chờ chấm như đề tính điểm; làm lại thì mỗi lượt có điểm riêng.</summary>
    [Fact]
    public async Task Practice_essay_waits_for_the_teacher_then_shows_the_total_on_every_retake()
    {
        var first = await SubmitAsync("x = 60", image: true, kind: "PRACTICE");

        first.Essay.Score.Should().Be(3m);
        (first.Result.PendingManualGrading, first.Result.TotalScore, first.Result.Questions).Should().Be((true, null, null));
        (first.Result.AutoScore, first.Result.AutoMaxScore).Should().Be((6m, 6m));
        var raw = await first.Student.GetStringAsync($"/api/student/attempts/{first.Attempt.AttemptId}/result");
        AttemptTestKit.AllPropertyNames(raw).Should().NotContain(["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation"]);
        raw.Should().NotContain("LOIGIAI-MAU");

        var (_, queue) = await first.Kit.Admin.GetJsonAsync<Paged<GradingItem>>($"/api/admin/exams/{first.Exam.Id}/manual-grading?status=PENDING");
        queue.Data!.Items.Should().ContainSingle().Which.Images.Should().ContainSingle();
        (await GradeAsync(first.Kit.Admin, first, 2m)).Body.Data!.Should().Be(new GradeResult(8m, 9m, true, 0));

        var second = await SubmitAsync(first.Kit, first.Exam, first.Student, first.StudentId, "x = 61", image: false);
        second.Result.PendingManualGrading.Should().BeTrue();
        var graded = await ResultAsync(first);
        (graded.TotalScore, graded.PendingManualGrading).Should().Be((8m, false), "làm lại không đụng tới lượt đã chấm");
        graded.Questions!.Single(q => q.Type == "ESSAY").Score.Should().Be(2m);
        (await GradeAsync(first.Kit.Admin, second, 3m)).Body.Data!.TotalScore.Should().Be(9m);
        (await ResultAsync(second)).TotalScore.Should().Be(9m);
    }

    [Theory]
    [InlineData("GRADED")]
    [InlineData("PRACTICE")]
    public async Task Blank_essay_is_zero_and_never_waits(string kind)
    {
        var s = await SubmitAsync(essayText: null, kind: kind);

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

    private sealed record VideoRef(Guid Id);

    private sealed record VersionList(List<VersionMode> Versions);

    private sealed record RowVersionRef(string RowVersion);

    private sealed record ResultRow(Guid AttemptId, decimal TotalScore, int PendingManualCount);

    private sealed record VersionQuestions(List<VersionQuestionRef> Questions);

    private sealed record VersionQuestionRef(Guid Id, string Content);
}
