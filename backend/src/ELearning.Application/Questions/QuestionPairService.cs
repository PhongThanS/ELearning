using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

public interface IQuestionPairService
{
    Task<PagedResult<QuestionPairDto>> ListAsync(QuestionPairListQuery query, CancellationToken ct);

    Task<QuestionPairProgressDto> GetProgressAsync(CancellationToken ct);

    Task<Result<QuestionPairDetailDto>> GetAsync(Guid pairId, CancellationToken ct);

    /// <summary>Tắt một câu của cặp. Khóa cả hai câu nên hai người không thể tắt mỗi người một câu.</summary>
    Task<Result> DeactivateAsync(Guid pairId, DeactivatePairQuestionRequest request, CancellationToken ct);

    /// <summary>Đánh dấu "không trùng": cặp không hiện lại cho tới khi nội dung một trong hai câu đổi.</summary>
    Task<Result> DismissAsync(Guid pairId, DismissPairRequest request, CancellationToken ct);

    Task<Result> ReopenAsync(Guid pairId, CancellationToken ct);
}

/// <summary>Màn "Rà câu trùng" (docs/02-nghiep-vu.md mục 1.8, D-105).</summary>
internal sealed class QuestionPairService(
    IAppDbContext db, IQuestionService questions, IAuditService audit, ICurrentUser currentUser, TimeProvider time) : IQuestionPairService
{
    private const int PreviewLength = 200;
    private const int MaxListedExams = 10;

    private static readonly Error PairNotFound = Error.NotFound(
        ErrorCodes.SimilarPairNotFound, "Cặp câu này không còn: một câu đã bị xóa hoặc vừa được sửa.");

    private static readonly Error AlreadyResolved = Error.Conflict(
        ErrorCodes.PairAlreadyResolved, "Cặp này đã có người xử lý: một câu đã bị tắt, hai câu đã cùng nhóm biến thể hoặc đã đánh dấu \"không trùng\".");

    private static readonly Error QuestionChanged = Error.Conflict(
        ErrorCodes.ConcurrencyConflict, "Câu hỏi vừa được người khác sửa. Tải lại rồi so lại hai câu.");

    public async Task<PagedResult<QuestionPairDto>> ListAsync(QuestionPairListQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pairs = Filter(query.Status, query.MinSimilarity);
        if (query.Kind is { } kind)
        {
            pairs = pairs.Where(p => p.Kind == kind);
        }

        if (await MatchingQuestionsAsync(query, ct) is { } matching)
        {
            pairs = pairs.Where(p => matching.Contains(p.LeftQuestionId) || matching.Contains(p.RightQuestionId));
        }

        var total = await pairs.CountAsync(ct);
        var items = await pairs
            // Enum lưu dạng chữ nên phải tự xếp thứ tự cần xem trước
            .OrderBy(p => p.Kind == QuestionMatchKind.AnswerConflict ? 1
                : p.Kind == QuestionMatchKind.Exact ? 2
                : p.Kind == QuestionMatchKind.CaseOnly ? 3
                : p.Kind == QuestionMatchKind.SameForm ? 4 : 5)
            .ThenByDescending(p => p.Similarity)
            .ThenBy(p => p.LeftQuestionId)
            .ThenBy(p => p.RightQuestionId)
            .Skip(query.Skip).Take(query.PageSize)
            .ToListAsync(ct);

        var ids = items.SelectMany(p => new[] { p.LeftQuestionId, p.RightQuestionId }).Distinct().ToList();
        var shown = (await ToPairedQuestionsAsync(db.Questions.Where(q => ids.Contains(q.Id)), ct)).ToDictionary(q => q.Id);
        return new PagedResult<QuestionPairDto>(
            items
                // Câu có thể vừa bị xóa giữa hai truy vấn
                .Where(p => shown.ContainsKey(p.LeftQuestionId) && shown.ContainsKey(p.RightQuestionId))
                .Select(p => new QuestionPairDto(p.Id, p.Kind, p.Similarity, p.ImageCheck, shown[p.LeftQuestionId], shown[p.RightQuestionId]))
                .ToList(),
            query.Page,
            query.PageSize,
            total);
    }

    public async Task<QuestionPairProgressDto> GetProgressAsync(CancellationToken ct)
    {
        var total = await db.Questions.CountAsync(q => q.IsActive, ct);
        var waiting = await db.Questions.CountAsync(
            q => q.IsActive && !db.QuestionFingerprints.Any(f =>
                f.QuestionId == q.Id && f.RuleVersion == QuestionFingerprint.CurrentRuleVersion && f.PairsScannedAt != null),
            ct);
        var open = await Filter(QuestionPairStatus.Open, minSimilarity: null).CountAsync(ct);
        return new QuestionPairProgressDto(total, total - waiting, open);
    }

    public async Task<Result<QuestionPairDetailDto>> GetAsync(Guid pairId, CancellationToken ct)
    {
        var pair = await db.QuestionPairs.AsNoTracking().SingleOrDefaultAsync(p => p.Id == pairId && p.IsDetected, ct);
        if (pair is null || await SideAsync(pair.LeftQuestionId, ct) is not { } left || await SideAsync(pair.RightQuestionId, ct) is not { } right)
        {
            return PairNotFound;
        }

        return new QuestionPairDetailDto(pair.Id, pair.Kind, pair.Similarity, pair.ImageCheck, left, right);
    }

    public Task<Result> DeactivateAsync(Guid pairId, DeactivatePairQuestionRequest request, CancellationToken ct) =>
        db.InTransactionAsync(
            async () =>
            {
                var locked = await LockPairAsync(pairId, request.LeftRowVersion, request.RightRowVersion, ct);
                if (locked.IsFailure)
                {
                    return Result.Failure(locked.Errors);
                }

                var (_, left, right) = locked.Value;
                if (request.QuestionId != left.Id && request.QuestionId != right.Id)
                {
                    return Error.Validation(ErrorCodes.ValidationFailed, "Câu cần tắt không thuộc cặp này.", "questionId");
                }

                var (question, kept) = request.QuestionId == left.Id ? (left, right) : (right, left);
                question.SetActive(false, currentUser.RequiredUserId, time.GetUtcNow().UtcDateTime);
                audit.Write(
                    AuditActions.QuestionStatusChanged, nameof(Question), question.Id,
                    new { IsActive = true }, new { IsActive = false, DuplicateOf = kept.Code });
                await db.SaveChangesAsync(ct);
                await db.RescanFullPartnersAsync([question.Id], ct);
                return Result.Success();
            },
            ct);

    public Task<Result> DismissAsync(Guid pairId, DismissPairRequest request, CancellationToken ct) =>
        db.InTransactionAsync(
            async () =>
            {
                var locked = await LockPairAsync(pairId, request.LeftRowVersion, request.RightRowVersion, ct);
                if (locked.IsFailure)
                {
                    return Result.Failure(locked.Errors);
                }

                var (pair, left, right) = locked.Value;
                if (left.Fingerprint is not { } leftKeys || right.Fingerprint is not { } rightKeys)
                {
                    return PairNotFound;
                }

                pair.Dismiss(leftKeys.StampHash, rightKeys.StampHash, currentUser.RequiredUserId, time.GetUtcNow().UtcDateTime);
                audit.Write(AuditActions.QuestionPairDismissed, nameof(QuestionPair), pair.Id, newValue: new { Questions = new[] { left.Code, right.Code }, pair.Kind });
                await db.SaveChangesAsync(ct);
                await db.RescanFullPartnersAsync([left.Id, right.Id], ct);
                return Result.Success();
            },
            ct);

    public Task<Result> ReopenAsync(Guid pairId, CancellationToken ct) =>
        db.InTransactionAsync(
            async () =>
            {
                var ends = await FindEndsAsync(pairId, ct);
                if (ends is null)
                {
                    return PairNotFound;
                }

                await db.LockQuestionsAsync(ends, ct);
                var pair = await db.QuestionPairs.SingleOrDefaultAsync(p => p.Id == pairId && p.IsDetected, ct);
                if (pair is null)
                {
                    return PairNotFound;
                }

                if (pair.DismissedAt is null)
                {
                    return Result.Success();
                }

                pair.Reopen();
                var codes = await db.Questions.Where(q => ends.Contains(q.Id)).OrderBy(q => q.Id).Select(q => q.Code).ToListAsync(ct);
                audit.Write(AuditActions.QuestionPairReopened, nameof(QuestionPair), pair.Id, newValue: new { Questions = codes });
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            ct);

    /// <summary>Khóa hai câu rồi mới nạp, để kiểm tra trạng thái và <c>rowVersion</c> trên dữ liệu không đổi được nữa.</summary>
    private async Task<Result<(QuestionPair Pair, Question Left, Question Right)>> LockPairAsync(
        Guid pairId, string? leftRowVersion, string? rightRowVersion, CancellationToken ct)
    {
        if (await FindEndsAsync(pairId, ct) is not { } ends)
        {
            return PairNotFound;
        }

        await db.LockQuestionsAsync(ends, ct);
        var pair = await db.QuestionPairs.SingleOrDefaultAsync(p => p.Id == pairId && p.IsDetected, ct);
        var loaded = await db.Questions.Include(q => q.Fingerprint).Where(q => ends.Contains(q.Id)).ToListAsync(ct);
        if (pair is null || loaded.Count != 2)
        {
            return PairNotFound;
        }

        var left = loaded.Single(q => q.Id == pair.LeftQuestionId);
        var right = loaded.Single(q => q.Id == pair.RightQuestionId);
        // Đánh dấu "không trùng" và gắn nhóm không đổi rowVersion nên phải kiểm tra riêng
        if (!left.IsActive || !right.IsActive
            || (left.VariantGroupId is { } groupId && groupId == right.VariantGroupId)
            || pair.IsDismissedFor(left.Fingerprint?.StampHash, right.Fingerprint?.StampHash))
        {
            return AlreadyResolved;
        }

        if (string.IsNullOrWhiteSpace(leftRowVersion) || string.IsNullOrWhiteSpace(rightRowVersion))
        {
            return RowVersionExtensions.MissingRowVersion();
        }

        return left.RowVersion.ToBase64() == leftRowVersion && right.RowVersion.ToBase64() == rightRowVersion
            ? (pair, left, right)
            : QuestionChanged;
    }

    private async Task<Guid[]?> FindEndsAsync(Guid pairId, CancellationToken ct) =>
        await db.QuestionPairs.AsNoTracking().Where(p => p.Id == pairId && p.IsDetected)
            .Select(p => new[] { p.LeftQuestionId, p.RightQuestionId })
            .SingleOrDefaultAsync(ct);

    private IQueryable<QuestionPair> Filter(QuestionPairStatus status, int? minSimilarity)
    {
        var pairs = db.QuestionPairs.AsNoTracking().Where(p => p.IsDetected);
        var minimum = minSimilarity ?? (status == QuestionPairStatus.Open ? QuestionPairListQuery.DefaultMinSimilarity : 0);
        if (minimum > 0)
        {
            pairs = pairs.Where(p => p.Kind != QuestionMatchKind.Similar || p.Similarity >= minimum);
        }

        // Quyết định chỉ có hiệu lực khi dấu nội dung hai câu vẫn như lúc quyết định
        var dismissed = db.QuestionPairs.Where(p => p.DismissedAt != null
            && db.QuestionFingerprints.Any(f => f.QuestionId == p.LeftQuestionId && f.StampHash == p.LeftStamp)
            && db.QuestionFingerprints.Any(f => f.QuestionId == p.RightQuestionId && f.StampHash == p.RightStamp));
        return status switch
        {
            QuestionPairStatus.NotDuplicate => pairs.Where(p => dismissed.Any(d => d.Id == p.Id)),
            QuestionPairStatus.SameGroup =>
                from p in pairs
                join l in db.Questions on p.LeftQuestionId equals l.Id
                join r in db.Questions on p.RightQuestionId equals r.Id
                where l.VariantGroupId != null && l.VariantGroupId == r.VariantGroupId
                select p,
            _ =>
                from p in pairs
                join l in db.Questions on p.LeftQuestionId equals l.Id
                join r in db.Questions on p.RightQuestionId equals r.Id
                where l.IsActive && r.IsActive
                    && (l.VariantGroupId == null || r.VariantGroupId == null || l.VariantGroupId != r.VariantGroupId)
                    // Không viết "chưa quyết định HOẶC dấu đã khác": chi phí ước tính vọt lên làm PostgreSQL biên dịch JIT, chậm hơn 0,5 giây
                    && !dismissed.Any(d => d.Id == p.Id)
                select p,
        };
    }

    /// <summary>Id các câu khớp mọi tiêu chí về câu hỏi; null khi không lọc theo câu.</summary>
    private async Task<IQueryable<Guid>?> MatchingQuestionsAsync(QuestionPairListQuery query, CancellationToken ct)
    {
        var matching = db.Questions.AsNoTracking();
        var filtered = false;
        if (query.CategoryId is { } categoryId)
        {
            var family = await db.CategoryFamilyIdsAsync(categoryId, ct);
            matching = matching.Where(q => q.CategoryId != null && family.Contains(q.CategoryId.Value));
            filtered = true;
        }

        if (query.QuestionType is { } type)
        {
            matching = matching.Where(q => q.QuestionType == type);
            filtered = true;
        }

        if (query.QuestionSetId is { } questionSetId)
        {
            matching = matching.Where(q => q.QuestionSetId == questionSetId);
            filtered = true;
        }

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = Like.Contains(query.Keyword);
            matching = matching.Where(q => EF.Functions.ILike(q.Code, keyword) || EF.Functions.ILike(q.Content, keyword));
            filtered = true;
        }

        return filtered ? matching.Select(q => q.Id) : null;
    }

    /// <summary>Câu dạng rút gọn, dùng chung cho danh sách cặp và nhóm biến thể.</summary>
    internal static async Task<List<PairedQuestionDto>> ToPairedQuestionsAsync(IAppDbContext db, IQueryable<Question> source, CancellationToken ct) =>
        await source.AsNoTracking()
            .OrderBy(q => q.Code)
            .Select(q => new PairedQuestionDto(
                q.Id,
                q.Code,
                q.Content.Length > PreviewLength ? q.Content.Substring(0, PreviewLength) : q.Content,
                q.QuestionType,
                db.QuestionCategories.Where(c => c.Id == q.CategoryId).Select(c => c.Name).FirstOrDefault(),
                q.IsActive))
            .ToListAsync(ct);

    private Task<List<PairedQuestionDto>> ToPairedQuestionsAsync(IQueryable<Question> source, CancellationToken ct) =>
        ToPairedQuestionsAsync(db, source, ct);

    private async Task<QuestionPairSideDto?> SideAsync(Guid questionId, CancellationToken ct)
    {
        var question = await questions.GetAsync(questionId, ct);
        if (question.IsFailure)
        {
            return null;
        }

        var creator = await db.Questions.Where(q => q.Id == questionId)
            .Join(db.Users, q => q.CreatedBy, u => u.Id, (_, u) => u.FullName)
            .FirstOrDefaultAsync(ct);

        // Gồm cả câu ứng viên của quy tắc pool; đề luyện cá nhân (D-64) không phải đề của giáo viên
        var exams = from e in db.Exams
                    where e.OwnerUserId == null
                    join v in db.ExamVersions on e.Id equals v.ExamId
                    where db.ExamQuestions.Any(x => x.ExamVersionId == v.Id && x.SourceQuestionId == questionId)
                    select new { e.Id, e.Name, v.Status };
        // Mỗi đề có tối đa một bản nháp và một phiên bản đang dùng (D-04) nên không cần lọc trùng
        var drafts = exams.Where(e => e.Status == ExamVersionStatus.Draft);
        return new QuestionPairSideDto(
            question.Value,
            creator,
            new QuestionUsageDto(
                await drafts.OrderBy(e => e.Name).ThenBy(e => e.Id).Take(MaxListedExams).Select(e => new ExamReferenceDto(e.Id, e.Name)).ToListAsync(ct),
                await drafts.CountAsync(ct),
                await exams.CountAsync(e => e.Status == ExamVersionStatus.Published, ct)));
    }
}
