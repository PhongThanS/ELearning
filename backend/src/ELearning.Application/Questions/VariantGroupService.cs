using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

public interface IVariantGroupService
{
    /// <summary>Đưa hai câu vào một nhóm: tạo nhóm mới, thêm vào nhóm có sẵn, hoặc gộp hai nhóm khi được phép.</summary>
    Task<Result<VariantGroupRefDto>> GroupAsync(GroupVariantsRequest request, CancellationToken ct);

    Task<Result<VariantGroupDto>> GetAsync(Guid questionId, CancellationToken ct);

    /// <summary>Bỏ câu khỏi nhóm; nhóm còn một câu thì giải tán.</summary>
    Task<Result> LeaveAsync(Guid questionId, CancellationToken ct);
}

/// <summary>
/// Nhóm biến thể (docs/02-nghiep-vu.md mục 1.9, D-105). Ghi thẳng cột <c>VariantGroupId</c>, không qua <c>SaveChanges</c>, để
/// <c>RowVersion</c> của câu không đổi.
/// </summary>
internal sealed class VariantGroupService(IAppDbContext db, IAuditService audit) : IVariantGroupService
{
    private static readonly Error QuestionNotFound = Error.NotFound(ErrorCodes.QuestionNotFound, "Không tìm thấy câu hỏi.");

    public Task<Result<VariantGroupRefDto>> GroupAsync(GroupVariantsRequest request, CancellationToken ct) =>
        db.InTransactionAsync(() => GroupCoreAsync(request, ct), ct);

    private async Task<Result<VariantGroupRefDto>> GroupCoreAsync(GroupVariantsRequest request, CancellationToken ct)
    {
        var ids = (request.QuestionIds ?? []).ToArray();
        if (ids.Length != 2 || ids[0] == ids[1])
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Cần chọn đúng hai câu khác nhau.", "questionIds");
        }

        await db.LockQuestionRelationsAsync(ct);
        var questions = await db.Questions.AsNoTracking()
            .Where(q => ids.Contains(q.Id))
            .Select(q => new { q.Id, q.VariantGroupId })
            .ToListAsync(ct);
        if (questions.Count != 2)
        {
            return QuestionNotFound;
        }

        // Giữ nhóm của câu đứng trước trong yêu cầu
        var groups = ids.Select(id => questions.Single(q => q.Id == id).VariantGroupId).OfType<Guid>().Distinct().ToArray();
        var before = await MembersAsync(groups, ct);
        if (groups.Length == 1 && before.Count(m => ids.Contains(m.Id)) == 2)
        {
            return new VariantGroupRefDto(groups[0], before.Count);
        }

        if (groups.Length == 2 && !request.Merge)
        {
            var sizes = groups.Select(g => before.Count(m => m.GroupId == g)).ToArray();
            return Error.Conflict(
                ErrorCodes.VariantGroupMergeRequired, $"Hai câu đang ở hai nhóm biến thể khác nhau ({sizes[0]} câu và {sizes[1]} câu).");
        }

        var memberIds = before.Select(m => m.Id).Union(ids).ToArray();
        if (memberIds.Length > VariantGroup.MaxSize)
        {
            return Error.Validation(
                ErrorCodes.VariantGroupTooLarge, $"Nhóm sẽ có {memberIds.Length} câu, vượt quá {VariantGroup.MaxSize} câu.", "questionIds");
        }

        // Thành viên không đổi được nữa (LockQuestionRelationsAsync), nên khóa hết theo Id một lần
        await db.LockQuestionsAsync(memberIds, ct);
        var groupId = groups.Length > 0 ? groups[0] : Guid.CreateVersion7();
        await db.Questions.Where(q => memberIds.Contains(q.Id) && q.VariantGroupId != groupId)
            .ExecuteUpdateAsync(s => s.SetProperty(q => q.VariantGroupId, groupId), ct);
        await db.RescanFullPartnersAsync(ids, ct);
        await WriteAuditAsync(groupId, before, [groupId], ct);
        return new VariantGroupRefDto(groupId, memberIds.Length);
    }

    public async Task<Result<VariantGroupDto>> GetAsync(Guid questionId, CancellationToken ct)
    {
        var question = await db.Questions.AsNoTracking()
            .Where(q => q.Id == questionId)
            .Select(q => new { q.VariantGroupId })
            .SingleOrDefaultAsync(ct);
        if (question is null)
        {
            return QuestionNotFound;
        }

        if (question.VariantGroupId is not { } groupId)
        {
            return new VariantGroupDto(null, 0, []);
        }

        // Tối đa 100 câu nên không phân trang
        var members = await QuestionPairService.ToPairedQuestionsAsync(db, db.Questions.Where(q => q.VariantGroupId == groupId), ct);
        return new VariantGroupDto(groupId, members.Count, members);
    }

    public Task<Result> LeaveAsync(Guid questionId, CancellationToken ct) =>
        db.InTransactionAsync(
            async () =>
            {
                await db.LockQuestionRelationsAsync(ct);
                var question = await db.Questions.AsNoTracking()
                    .Where(q => q.Id == questionId)
                    .Select(q => new { q.VariantGroupId })
                    .SingleOrDefaultAsync(ct);
                if (question is null)
                {
                    return QuestionNotFound;
                }

                if (question.VariantGroupId is not { } groupId)
                {
                    return Result.Success();
                }

                var before = await MembersAsync([groupId], ct);
                var leaving = before.Count <= 2 ? before.Select(m => m.Id).ToArray() : [questionId];
                await db.LockQuestionsAsync(leaving, ct);
                await db.Questions.Where(q => leaving.Contains(q.Id))
                    .ExecuteUpdateAsync(s => s.SetProperty(q => q.VariantGroupId, (Guid?)null), ct);
                // Các cặp cũ trong nhóm nay lại là cặp cần xem, có thể có cặp chưa được ghi
                await db.RequestScanAsync(leaving, ct);
                await WriteAuditAsync(groupId, before, leaving.Length == before.Count ? [] : [groupId], ct);
                return Result.Success();
            },
            ct);

    private sealed record Member(Guid Id, string Code, Guid GroupId);

    private async Task<List<Member>> MembersAsync(Guid[] groupIds, CancellationToken ct) =>
        await db.Questions.AsNoTracking()
            .Where(q => q.VariantGroupId != null && groupIds.Contains(q.VariantGroupId.Value))
            .OrderBy(q => q.Code)
            .Select(q => new Member(q.Id, q.Code, q.VariantGroupId!.Value))
            .ToListAsync(ct);

    private async Task WriteAuditAsync(Guid groupId, List<Member> before, Guid[] groupsAfter, CancellationToken ct)
    {
        var after = await MembersAsync(groupsAfter, ct);
        audit.Write(AuditActions.QuestionVariantGroupChanged, nameof(VariantGroup), groupId, Describe(before), Describe(after));
        await db.SaveChangesAsync(ct);
    }

    private sealed record GroupSnapshot(Guid GroupId, IReadOnlyList<string> Questions);

    private static List<GroupSnapshot> Describe(List<Member> members) =>
        members.GroupBy(m => m.GroupId).Select(g => new GroupSnapshot(g.Key, g.Select(m => m.Code).ToList())).ToList();
}
