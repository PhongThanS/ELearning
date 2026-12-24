using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Application.Users;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>
/// Đề luyện cũ sau migration ConvertPracticeEssayGrading (D-94), đi qua API thật. Lùi rồi tiến migration nên dùng database riêng.
/// </summary>
public class EssayConversionFlowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Previous = "20261223150650_ExamSlugs";

    private sealed record EssayResult(decimal? TotalScore, decimal? MaxScore, decimal? Percentage, bool? Passed, bool PendingManualGrading, bool ReviewAvailable, List<EssayReview>? Questions);

    private sealed record EssayReview(string Type, decimal Score, string? ManualComment);

    private sealed record VersionMode(Guid Id, string EssayGradingMode, string RowVersion);

    private sealed record Taker(HttpClient Client, Guid Id, AttemptView Attempt)
    {
        public AttemptQuestionView Essay => Attempt.Questions.Single(q => q.Type == "ESSAY");

        public async Task<EssayResult> SubmitAsync() =>
            (await Client.PostJsonAsync<EssayResult>($"/api/student/attempts/{Attempt.AttemptId}/submit")).Body.Data!;

        public async Task<EssayResult> ResultAsync() =>
            (await Client.GetJsonAsync<EssayResult>($"/api/student/attempts/{Attempt.AttemptId}/result")).Body.Data!;
    }

    private async Task MigrateAsync(string? target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>Đề luyện 6 điểm tự động + 3 điểm tự luận, đang tắt chấm tự luận như trước D-93.</summary>
    private static Task<ExamDetail> OldPracticeAsync(AttemptTestKit kit) =>
        kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()], kind: "PRACTICE", essayGradingMode: "NONE");

    /// <summary>Làm đúng hết phần tự động và có viết bài tự luận, chưa nộp.</summary>
    private static async Task<Taker> AnswerAsync(AttemptTestKit kit, ExamDetail exam)
    {
        var (client, id, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(client, exam.Id);
        var taker = new Taker(client, id, attempt);
        var answers = attempt.Questions.Where(q => q.Type != "ESSAY").OrderBy(q => q.Order)
            .Select((q, i) => AttemptTestKit.Merge(AttemptTestKit.CorrectAnswers[i], q.Id, 1))
            .Append(AttemptTestKit.Merge(new { answerText = "x = 60" }, taker.Essay.Id, 1));
        (await AttemptTestKit.SaveAsync(client, attempt, answers)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        return taker;
    }

    private static async Task<int> PendingCountAsync(AttemptTestKit kit) =>
        (await kit.Admin.GetJsonAsync<int>("/api/admin/essay-grading/pending-count")).Body.Data;

    [Fact]
    public async Task Old_submissions_enter_the_grading_queue_and_can_be_graded_to_the_end()
    {
        await MigrateAsync(Previous);
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await OldPracticeAsync(kit);
        var old = await AnswerAsync(kit, exam);
        (await old.SubmitAsync()).Should().Match<EssayResult>(r => r.TotalScore == 6 && r.MaxScore == 6 && !r.PendingManualGrading);
        var cancelled = await AnswerAsync(kit, exam);
        await cancelled.SubmitAsync();
        (await kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{cancelled.Attempt.AttemptId}/cancel", new { reason = "Làm lại" }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var running = await AnswerAsync(kit, exam);
        var (_, draft) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("AT-"),
            name = "Nháp",
            maxAttempts = 1,
            accessMode = "PUBLIC",
            durationMinutes = 30,
            reviewPolicy = "AFTER_SUBMIT",
            scoreVisibility = "IMMEDIATE",
            kind = "PRACTICE",
            essayGradingMode = "NONE",
            retakeScoringPolicy = "HIGHEST",
        });
        var draftUrl = $"/api/exams/{draft.Data!.Id}/versions/{draft.Data.DraftVersionId}";
        var (_, essay) = await kit.Admin.PostJsonAsync<Questions.QuestionDetail>("/api/questions", EssaySubmissionKit.Essay());
        await kit.Admin.PostJsonAsync<object>($"{draftUrl}/questions", new { items = new[] { new { questionId = essay.Data!.Id, score = 1 } } });
        var opened = (await kit.Admin.GetJsonAsync<VersionMode>(draftUrl)).Body.Data!;
        var before = await PendingCountAsync(kit);

        await MigrateAsync(null);

        (await PendingCountAsync(kit)).Should().Be(before + 1, "bài đã nộp vào hàng chờ; lượt đã hủy và lượt đang làm thì không");
        (await old.ResultAsync()).Should().Match<EssayResult>(r => r.TotalScore == null && r.PendingManualGrading && r.Questions == null);
        (await running.SubmitAsync()).PendingManualGrading.Should().BeTrue("lượt đang làm lúc chuyển nộp sau thì theo chế độ mới");
        (await PendingCountAsync(kit)).Should().Be(before + 2);

        var (graded, _) = await kit.Admin.PostJsonAsync<object>(
            $"/api/admin/attempts/{old.Attempt.AttemptId}/questions/{old.Essay.Id}/manual-grade", new { score = 1.5, comment = "Thiếu kết luận" });
        graded.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await old.ResultAsync();
        (result.TotalScore, result.MaxScore, result.Percentage, result.Passed, result.ReviewAvailable).Should().Be((7.5m, 9m, 83.33m, true, true));
        result.Questions!.Single(q => q.Type == "ESSAY").Should().Be(new EssayReview("ESSAY", 1.5m, "Thiếu kết luận"));
        (await PendingCountAsync(kit)).Should().Be(before + 1);

        // Màn soạn bản nháp mở từ trước khi chuyển: lưu thì báo xung đột, không ghi đè về NONE
        var (stale, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, draftUrl, new
        {
            durationMinutes = 30,
            essayGradingMode = "NONE",
            scoreVisibility = "IMMEDIATE",
            reviewPolicy = "AFTER_SUBMIT",
            rowVersion = opened.RowVersion,
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (opened.EssayGradingMode, (await kit.Admin.GetJsonAsync<VersionMode>(draftUrl)).Body.Data!.EssayGradingMode).Should().Be(("NONE", "MANUAL"));
    }

    [Fact]
    public async Task Exams_and_locked_accounts_can_still_be_deleted_and_the_revert_ignores_them()
    {
        await MigrateAsync(Previous);
        var kit = await AttemptTestKit.CreateAsync(factory);
        var deletedExam = await OldPracticeAsync(kit);
        await (await AnswerAsync(kit, deletedExam)).SubmitAsync();
        var keptExam = await OldPracticeAsync(kit);
        var locked = await AnswerAsync(kit, keptExam);
        await locked.SubmitAsync();
        var kept = await AnswerAsync(kit, keptExam);
        await kept.SubmitAsync();

        await MigrateAsync(null);

        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{deletedExam.Id}?force=true"))
            .Response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await kit.Admin.PostJsonAsync<object>("/api/users/bulk-status", new { userIds = new[] { locked.Id }, isActive = false, reason = "Nghỉ học" });
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Database.ExecuteSqlAsync(
                $"""UPDATE "Users" SET "DeactivatedAt" = now() - interval '100 days' WHERE "Id" = {locked.Id}""");
            await scope.ServiceProvider.GetRequiredService<ILockedUserCleanupService>().DeleteExpiredAsync(CancellationToken.None);
            (await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().ExamResults.AnyAsync(r => r.UserId == locked.Id)).Should().BeFalse();
        }

        await MigrateAsync(Previous);

        (await kept.ResultAsync()).Should().Match<EssayResult>(r => r.TotalScore == 6 && r.MaxScore == 6 && !r.PendingManualGrading);

        // Dọn đề còn lại để test kia (chung database) không đếm thêm bài này khi chuyển đổi. Tiến schema trước: code xóa đề cần cả
        // các bảng của migration sau (D-95)
        await MigrateAsync(null);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{keptExam.Id}?force=true"))
            .Response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
