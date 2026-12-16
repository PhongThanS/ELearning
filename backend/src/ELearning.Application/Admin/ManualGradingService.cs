using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Grading;
using ELearning.Application.Media;
using ELearning.Domain.Enums;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Admin;

public sealed record ManualGradingQuery : PageRequest
{
    /// <summary>PENDING (mặc định): chưa chấm; GRADED: đã chấm; ALL: tất cả.</summary>
    public string? Status { get; init; }

    public Guid? ExamQuestionId { get; init; }
}

public sealed record ManualGradingItemDto(
    Guid AttemptId,
    Guid AttemptQuestionId,
    Guid UserId,
    string UserName,
    string FullName,
    int AttemptNumber,
    DateTime? SubmittedAt,
    int QuestionOrder,
    Guid ExamQuestionId,
    string Content,
    ContentFormat ContentFormat,
    string? Explanation,
    decimal MaxScore,
    string? AnswerText,
    decimal? ManualScore,
    string? ManualComment,
    DateTime? ManualGradedAt,
    IReadOnlyDictionary<string, string>? Media = null,
    string? TheoryBasis = null);

public sealed record ManualGradeRequest(decimal Score, string? Comment);

public sealed record ManualGradeResultDto(Guid AttemptId, decimal TotalScore, decimal MaxScore, decimal Percentage, bool? Passed, int PendingManualCount);

public interface IManualGradingService
{
    Task<Result<PagedResult<ManualGradingItemDto>>> ListAsync(Guid examId, ManualGradingQuery query, CancellationToken ct);

    Task<Result<ManualGradeResultDto>> GradeAsync(Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct);
}

/// <summary>
/// Danh sách bài làm câu tự luận của một đề (docs/02-nghiep-vu.md mục 2.3). Từ D-70 câu tự luận không tính điểm nên
/// không còn chấm tay: GradeAsync luôn từ chối; điểm chấm tay cũ (nếu có) chỉ còn là lịch sử.
/// </summary>
internal sealed class ManualGradingService(IAppDbContext db, MediaLinks mediaLinks) : IManualGradingService
{
    public async Task<Result<PagedResult<ManualGradingItemDto>>> ListAsync(Guid examId, ManualGradingQuery query, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var items =
            from aq in db.AttemptQuestions.AsNoTracking()
            join a in db.ExamAttempts.AsNoTracking() on aq.AttemptId equals a.Id
            join eq in db.ExamQuestions.AsNoTracking() on aq.ExamQuestionId equals eq.Id
            join u in db.Users.AsNoTracking() on a.UserId equals u.Id
            where a.ExamId == examId
                && (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted)
                && eq.QuestionType == QuestionType.Essay
                && !eq.IsVoided
                && aq.Answer.IsAnswered
            select new { aq, a, eq, u };

        if (query.ExamQuestionId is { } examQuestionId)
        {
            items = items.Where(x => x.eq.Id == examQuestionId);
        }

        items = query.Status?.ToUpperInvariant() switch
        {
            "GRADED" => items.Where(x => x.aq.Answer.ManualScore != null),
            "ALL" => items,
            _ => items.Where(x => x.aq.Answer.ManualScore == null),
        };

        var total = await items.CountAsync(ct);
        var page = await items
            .OrderBy(x => x.a.SubmittedAt).ThenBy(x => x.aq.QuestionOrder)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(x => new ManualGradingItemDto(
                x.a.Id,
                x.aq.Id,
                x.u.Id,
                x.u.UserName,
                x.u.FullName,
                x.a.AttemptNumber,
                x.a.SubmittedAt,
                x.aq.QuestionOrder,
                x.eq.Id,
                x.eq.Content,
                x.eq.ContentFormat,
                x.eq.Explanation,
                x.eq.Score,
                x.aq.Answer.AnswerText,
                x.aq.Answer.ManualScore,
                x.aq.Answer.ManualComment,
                x.aq.Answer.ManualGradedAt,
                null,
                x.eq.TheoryBasis))
            .ToListAsync(ct);
        var withMedia = page.Select(i => i with { Media = mediaLinks.For(i.Content, i.Explanation, i.TheoryBasis) }).ToList();
        return new PagedResult<ManualGradingItemDto>(withMedia, query.Page, query.PageSize, total);
    }

    /// <summary>Câu tự luận không tính điểm và không chấm tay nữa (D-70): điểm chấm tay không còn được cộng vào bài.</summary>
    public Task<Result<ManualGradeResultDto>> GradeAsync(
        Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct) =>
        Task.FromResult<Result<ManualGradeResultDto>>(
            Error.Business("ESSAY_NOT_GRADED", "Câu tự luận không tính điểm nên không cần chấm (D-70)."));
}
