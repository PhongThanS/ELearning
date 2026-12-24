using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.EssayPackages;

internal sealed class GradableEssay
{
    public required AttemptQuestion Question { get; init; }
    public required AttemptAnswer Answer { get; init; }
    public required ExamAttempt Attempt { get; init; }
    public required ExamQuestion Snapshot { get; init; }
}

internal static class GradableEssays
{
    /// <summary>
    /// Câu tự luận chưa hủy trong các lượt đã nộp của phiên bản MANUAL, của mọi học sinh (D-92). Câu có trả lời
    /// (<c>IsAnswered</c>) là câu cần chấm. Nối thẳng bảng câu trả lời thay cho <c>Question.Answer</c> để EF không sinh truy vấn con.
    /// </summary>
    public static IQueryable<GradableEssay> Query(IAppDbContext db) =>
        from a in db.ExamAttempts.AsNoTracking()
        join aq in db.AttemptQuestions.AsNoTracking() on a.Id equals aq.AttemptId
        join answer in db.AttemptAnswers.AsNoTracking() on aq.Id equals answer.AttemptQuestionId
        join v in db.ExamVersions.AsNoTracking() on a.ExamVersionId equals v.Id
        join eq in db.ExamQuestions.AsNoTracking() on aq.ExamQuestionId equals eq.Id
        where (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted)
            && v.EssayGradingMode == EssayGradingMode.Manual
            && eq.QuestionType == QuestionType.Essay
            && !eq.IsVoided
        select new GradableEssay { Question = aq, Answer = answer, Attempt = a, Snapshot = eq };

    /// <summary>
    /// Mã câu Q1, Q2... theo phiên bản rồi thứ tự trong đề. Tính trên mọi câu tự luận (kể cả câu đã hủy) nên không đổi theo bộ lọc, phần tải hay khi hủy câu.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> QuestionCodesAsync(IAppDbContext db, Guid examId, CancellationToken ct)
    {
        var ids = await (
            from v in db.ExamVersions.AsNoTracking()
            join eq in db.ExamQuestions.AsNoTracking() on v.Id equals eq.ExamVersionId
            where v.ExamId == examId && eq.QuestionType == QuestionType.Essay
            orderby v.VersionNumber, eq.QuestionOrder, eq.Id
            select eq.Id).ToListAsync(ct);
        return ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => $"Q{x.i + 1}");
    }
}
