using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Shared.Paging;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

public sealed record QuestionSetListQuery : PageRequest
{
    public string? Keyword { get; init; }
}

/// <summary><c>QuestionCount</c>: số câu đang bật, tức số câu tối đa một quy tắc pool lấy được từ ngân hàng nhỏ này.</summary>
public sealed record QuestionSetDto(
    Guid Id, string Name, string? SourceFileName, int QuestionCount, DateTime CreatedAt, string CreatedByName);

public interface IQuestionSetService
{
    /// <summary>Ngân hàng nhỏ còn ít nhất một câu đang bật, mới nhất trước.</summary>
    Task<PagedResult<QuestionSetDto>> ListAsync(QuestionSetListQuery query, CancellationToken ct);
}

/// <summary>Ngân hàng nhỏ: mỗi file đề đã nhập là một bộ câu (D-81, docs/02-nghiep-vu.md mục 1.6).</summary>
internal sealed class QuestionSetService(IAppDbContext db) : IQuestionSetService
{
    public async Task<PagedResult<QuestionSetDto>> ListAsync(QuestionSetListQuery query, CancellationToken ct)
    {
        var sets = db.QuestionSets.AsNoTracking().Where(s => db.Questions.Any(q => q.QuestionSetId == s.Id && q.IsActive));
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            sets = sets.Where(s => EF.Functions.ILike(s.Name, kw) || (s.SourceFileName != null && EF.Functions.ILike(s.SourceFileName, kw)));
        }

        var total = await sets.CountAsync(ct);
        var items = await sets
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(s => new QuestionSetDto(
                s.Id,
                s.Name,
                s.SourceFileName,
                db.Questions.Count(q => q.QuestionSetId == s.Id && q.IsActive),
                s.CreatedAt,
                db.Users.Where(u => u.Id == s.CreatedBy).Select(u => u.FullName).First()))
            .ToListAsync(ct);
        return new PagedResult<QuestionSetDto>(items, query.Page, query.PageSize, total);
    }
}
