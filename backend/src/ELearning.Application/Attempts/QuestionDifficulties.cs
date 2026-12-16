using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Attempts;

/// <summary>
/// Mức độ của câu gốc trong ngân hàng cho các câu snapshot, chỉ để tính ngưỡng "làm lâu" khi xem lại bài
/// (không dùng để chấm điểm, D-01). Câu đã xóa mềm vẫn lấy được mức độ.
/// </summary>
internal static class QuestionDifficulties
{
    public static async Task<IReadOnlyDictionary<Guid, QuestionDifficulty?>> LoadAsync(
        IAppDbContext db, IEnumerable<ExamQuestion> snapshot, CancellationToken ct)
    {
        var ids = snapshot.Where(q => q.SourceQuestionId is not null).Select(q => q.SourceQuestionId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, QuestionDifficulty?>();
        }

        return await db.Questions.AsNoTracking().IgnoreQueryFilters()
            .Where(q => ids.Contains(q.Id))
            .ToDictionaryAsync(q => q.Id, q => q.Difficulty, ct);
    }

    public static QuestionDifficulty? Of(IReadOnlyDictionary<Guid, QuestionDifficulty?> difficulties, ExamQuestion question) =>
        question.SourceQuestionId is { } id && difficulties.TryGetValue(id, out var d) ? d : null;
}
