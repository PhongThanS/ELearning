using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Media;
using ELearning.Domain.Enums;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

public interface IQuestionService
{
    Task<PagedResult<QuestionListItemDto>> ListAsync(QuestionListQuery query, CancellationToken ct);

    /// <summary>Các tag đang dùng (không trùng, xếp A→Z, tối đa 500) để chọn khi lọc / gắn tag.</summary>
    Task<IReadOnlyList<string>> ListTagsAsync(CancellationToken ct);

    Task<Result<QuestionDetailDto>> GetAsync(Guid id, CancellationToken ct);

    Task<Result<QuestionDetailDto>> CreateAsync(QuestionInput request, CancellationToken ct);

    Task<Result<QuestionDetailDto>> UpdateAsync(Guid id, UpdateQuestionRequest request, CancellationToken ct);

    Task<Result<QuestionDetailDto>> SetActiveAsync(Guid id, SetActiveRequest request, CancellationToken ct);

    Task<Result<QuestionDetailDto>> SetClassificationAsync(Guid id, SetQuestionClassificationRequest request, CancellationToken ct);

    Task<Result<QuestionDetailDto>> CloneAsync(Guid id, CancellationToken ct);

    Task<Result> DeleteAsync(Guid id, bool force = false, CancellationToken ct = default);
}

/// <summary>Sinh mã tự động từ SEQUENCE trong DB (an toàn khi nhiều request đồng thời).</summary>
public interface ICodeGenerator
{
    Task<string> NextQuestionCodeAsync(CancellationToken ct);

    /// <summary>
    /// Mã câu hỏi theo chuyên đề: <c>&lt;mã chuyên đề&gt;-&lt;mức độ 2 số&gt;-&lt;số thứ tự 6 số&gt;</c>, ví dụ "12.HS-01-000001".
    /// Số thứ tự đếm chung cả chuyên đề (tiếp sau số lớn nhất đã có), mức độ trống ghi "00". Phải gọi trong transaction.
    /// </summary>
    Task<IReadOnlyList<string>> NextCategoryQuestionCodesAsync(
        string categoryCode, IReadOnlyList<QuestionDifficulty?> difficulties, CancellationToken ct);
}

/// <summary>Ngân hàng câu hỏi (docs/02-nghiep-vu.md mục 1, docs/05-api.md mục 6.3). Không có xóa cứng (D-16).</summary>
internal sealed class QuestionService(
    IAppDbContext db,
    ICodeGenerator codeGenerator,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    IMediaService media,
    MediaLinks mediaLinks,
    IValidator<QuestionInput> createValidator,
    IValidator<UpdateQuestionRequest> updateValidator) : IQuestionService
{
    private static readonly Error QuestionNotFound = Error.NotFound(ErrorCodes.QuestionNotFound, "Không tìm thấy câu hỏi.");
    private static readonly string[] ChoiceCodes = ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J"];

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<QuestionListItemDto>> ListAsync(QuestionListQuery query, CancellationToken ct)
    {
        var questions = db.Questions.AsNoTracking();
        if (query.CategoryId is { } categoryId)
        {
            // Chuyên đề cha gồm cả câu của các chuyên đề con
            var family = await db.CategoryFamilyIdsAsync(categoryId, ct);
            questions = questions.Where(q => q.CategoryId != null && family.Contains(q.CategoryId.Value));
        }
        else if (query.Uncategorized)
        {
            questions = questions.Where(q => q.CategoryId == null);
        }

        if (query.QuestionType is { } type)
        {
            questions = questions.Where(q => q.QuestionType == type);
        }

        if (query.IsActive is { } isActive)
        {
            questions = questions.Where(q => q.IsActive == isActive);
        }

        if (query.Difficulty is { } difficulty)
        {
            questions = questions.Where(q => q.Difficulty == difficulty);
        }

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var tag = Question.NormalizeTag(query.Tag);
            questions = questions.Where(q => q.Tags.Any(t => t.Tag == tag));
        }

        if (query.QuestionSetId is { } questionSetId)
        {
            questions = questions.Where(q => q.QuestionSetId == questionSetId);
        }

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            questions = questions.Where(q => EF.Functions.ILike(q.Code, kw) || EF.Functions.ILike(q.Content, kw));
        }

        questions = (query.SortBy?.ToLowerInvariant(), query.SortDescending) switch
        {
            ("code", false) => questions.OrderBy(q => q.Code),
            ("code", true) => questions.OrderByDescending(q => q.Code),
            ("updatedat", false) => questions.OrderBy(q => q.UpdatedAt ?? q.CreatedAt),
            ("updatedat", true) => questions.OrderByDescending(q => q.UpdatedAt ?? q.CreatedAt),
            ("createdat", false) => questions.OrderBy(q => q.CreatedAt),
            _ => questions.OrderByDescending(q => q.CreatedAt),
        };

        var total = await questions.CountAsync(ct);
        var items = await questions
            .Skip(query.Skip).Take(query.PageSize)
            .Select(q => new QuestionListItemDto(
                q.Id,
                q.Code,
                q.Content.Length > 200 ? q.Content.Substring(0, 200) : q.Content,
                q.QuestionType,
                q.AnswerDataType,
                q.CategoryId,
                db.QuestionCategories.Where(c => c.Id == q.CategoryId).Select(c => c.Name).FirstOrDefault(),
                q.IsActive,
                q.CreatedAt,
                q.UpdatedAt,
                q.Difficulty,
                q.Tags.OrderBy(t => t.Tag).Select(t => t.Tag).ToList()))
            .ToListAsync(ct);

        return new PagedResult<QuestionListItemDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<string>> ListTagsAsync(CancellationToken ct) =>
        await db.Questions.AsNoTracking().SelectMany(q => q.Tags).Select(t => t.Tag).Distinct().OrderBy(t => t).Take(500).ToListAsync(ct);

    public async Task<Result<QuestionDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var question = await LoadAsync(id, tracking: false, ct);
        return question is null ? QuestionNotFound : await ToDetailAsync(question, ct);
    }

    public async Task<Result<QuestionDetailDto>> CreateAsync(QuestionInput request, CancellationToken ct)
    {
        var errors = await createValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count == 0)
        {
            errors = [.. await media.ValidateReferencesAsync(MediaTexts(request), "content", ct)];
        }

        if (errors.Count > 0)
        {
            return Result<QuestionDetailDto>.Failure(errors);
        }

        if (await ValidateCategoryAsync(request.CategoryId, ct) is { } categoryError)
        {
            return categoryError;
        }

        string code;
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            code = await codeGenerator.NextQuestionCodeAsync(ct);
        }
        else
        {
            code = request.Code.Trim();
            if (await db.Questions.AnyAsync(q => q.Code == code, ct))
            {
                return Error.Conflict(ErrorCodes.DuplicateCode, "Mã câu hỏi đã tồn tại.");
            }
        }

        var question = Question.Create(code, ToData(request), currentUser.RequiredUserId, Now);
        db.Questions.Add(question);
        audit.Write(AuditActions.QuestionCreated, nameof(Question), question.Id, newValue: new { question.Code, question.QuestionType });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(question, ct);
    }

    public async Task<Result<QuestionDetailDto>> UpdateAsync(Guid id, UpdateQuestionRequest request, CancellationToken ct)
    {
        var errors = await updateValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count == 0)
        {
            errors = [.. await media.ValidateReferencesAsync(MediaTexts(request), "content", ct)];
        }

        if (errors.Count > 0)
        {
            return Result<QuestionDetailDto>.Failure(errors);
        }

        var updated = await db.InTransactionAsync<Result<Question>>(
            async () =>
            {
                // Khóa trước khi nạp: job tính dữ liệu so trùng có thể đang ghi QuestionFingerprints của chính câu này (D-104)
                await db.LockQuestionAsync(id, ct);
                var question = await LoadAsync(id, tracking: true, ct);
                if (question is null)
                {
                    return QuestionNotFound;
                }

                if (!db.TryApplyRowVersion(question, request.RowVersion))
                {
                    return RowVersionExtensions.MissingRowVersion();
                }

                if (request.CategoryId != question.CategoryId && await ValidateCategoryAsync(request.CategoryId, ct) is { } categoryError)
                {
                    return categoryError;
                }

                var old = new { question.QuestionType, question.Content };
                var oldStamp = question.Fingerprint?.StampHash;
                question.Update(ToData(request), currentUser.RequiredUserId, Now);
                audit.Write(AuditActions.QuestionUpdated, nameof(Question), question.Id, old, new { question.QuestionType, question.Content });
                await db.SaveChangesAsync(ct);
                if (question.Fingerprint?.StampHash != oldStamp)
                {
                    await db.ForgetPairsAsync(id, ct);
                }

                return question;
            },
            ct);
        return updated.IsSuccess ? await ToDetailAsync(updated.Value, ct) : Result<QuestionDetailDto>.Failure(updated.Errors);
    }

    public async Task<Result<QuestionDetailDto>> SetActiveAsync(Guid id, SetActiveRequest request, CancellationToken ct)
    {
        var changed = await db.InTransactionAsync<Result<Question>>(
            async () =>
            {
                await db.LockQuestionAsync(id, ct);
                var question = await LoadAsync(id, tracking: true, ct);
                if (question is null)
                {
                    return QuestionNotFound;
                }

                if (question.IsActive != request.IsActive)
                {
                    question.SetActive(request.IsActive, currentUser.RequiredUserId, Now);
                    audit.Write(
                        AuditActions.QuestionStatusChanged, nameof(Question), question.Id, new { IsActive = !request.IsActive }, new { request.IsActive });
                    await db.SaveChangesAsync(ct);
                    // Câu đang tắt không được dò cặp (D-105): bật lại thì dò, tắt đi thì nhường chỗ cho cặp khác
                    await (request.IsActive ? db.RequestScanAsync([id], ct) : db.RescanFullPartnersAsync([id], ct));
                }

                return question;
            },
            ct);
        return changed.IsSuccess ? await ToDetailAsync(changed.Value, ct) : Result<QuestionDetailDto>.Failure(changed.Errors);
    }

    public async Task<Result<QuestionDetailDto>> SetClassificationAsync(Guid id, SetQuestionClassificationRequest request, CancellationToken ct)
    {
        if (request.Difficulty is { } d && !Enum.IsDefined(d))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Độ khó không hợp lệ.", "difficulty");
        }

        var question = await LoadAsync(id, tracking: true, ct);
        if (question is null)
        {
            return QuestionNotFound;
        }

        var tags = request.Tags is null ? null : Question.NormalizeTags(request.Tags);
        if (tags is { Count: > Question.MaxTags })
        {
            return Error.Validation("TAGS_TOO_MANY", $"Tối đa {Question.MaxTags} tag.", "tags");
        }

        if (tags is not null && tags.Exists(t => t.Length > Question.MaxTagLength))
        {
            return Error.Validation("TAG_TOO_LONG", $"Mỗi tag tối đa {Question.MaxTagLength} ký tự.", "tags");
        }

        var oldTags = question.Tags.Select(t => t.Tag).Order(StringComparer.Ordinal).ToList();
        var tagsChanged = tags is not null && !tags.Order(StringComparer.Ordinal).SequenceEqual(oldTags);
        if (question.CategoryId == request.CategoryId && question.Difficulty == request.Difficulty && !tagsChanged)
        {
            return await ToDetailAsync(question, ct);
        }

        if (request.CategoryId != question.CategoryId && await ValidateCategoryAsync(request.CategoryId, ct) is { } categoryError)
        {
            return categoryError;
        }

        var old = new { question.CategoryId, question.Difficulty, Tags = oldTags };
        question.SetClassification(request.CategoryId, request.Difficulty, currentUser.RequiredUserId, Now);
        if (tagsChanged)
        {
            question.SetTags(tags, currentUser.RequiredUserId, Now);
        }

        audit.Write(AuditActions.QuestionUpdated, nameof(Question), question.Id, old, new { request.CategoryId, request.Difficulty, Tags = tags ?? oldTags });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(question, ct);
    }

    public async Task<Result<QuestionDetailDto>> CloneAsync(Guid id, CancellationToken ct)
    {
        var source = await LoadAsync(id, tracking: false, ct);
        if (source is null)
        {
            return QuestionNotFound;
        }

        var clone = source.Clone(await codeGenerator.NextQuestionCodeAsync(ct), currentUser.RequiredUserId, Now);
        db.Questions.Add(clone);
        audit.Write(AuditActions.QuestionCreated, nameof(Question), clone.Id, newValue: new { clone.Code, ClonedFrom = source.Code });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(clone, ct);
    }

    /// <summary>Gỡ khỏi snapshot, dọn dữ liệu so trùng, cặp và nhóm biến thể rồi xóa câu, trong cùng một transaction (D-104, D-105).</summary>
    public Task<Result> DeleteAsync(Guid id, bool force = false, CancellationToken ct = default) =>
        db.InTransactionAsync(() => DeleteCoreAsync(id, force, ct), ct);

    private async Task<Result> DeleteCoreAsync(Guid id, bool force, CancellationToken ct)
    {
        await db.LockForDeletionAsync(id, ct);
        var question = await db.Questions
            .Include(q => q.Fingerprint)
            .Include(q => q.Options)
            .Include(q => q.AcceptedAnswers)
            .Include(q => q.Tags)
            .SingleOrDefaultAsync(q => q.Id == id, ct);

        if (question is null)
        {
            return QuestionNotFound;
        }

        var usedInExamVersions = await db.ExamQuestions
            .Where(eq => eq.SourceQuestionId == id)
            .Select(eq => eq.ExamVersionId)
            .Distinct()
            .ToListAsync(ct);

        if (usedInExamVersions.Count > 0)
        {
            // Đề luyện cá nhân (D-64) không chặn xóa: snapshot của nó vẫn giữ nguyên nội dung
            var blocking = !force && await db.ExamVersions.AnyAsync(
                ev => usedInExamVersions.Contains(ev.Id) && db.Exams.Any(e => e.Id == ev.ExamId && e.OwnerUserId == null), ct);
            if (blocking)
            {
                var examNames = await db.ExamVersions
                    .Where(ev => usedInExamVersions.Contains(ev.Id))
                    .Join(db.Exams.Where(e => e.OwnerUserId == null), ev => ev.ExamId, e => e.Id, (ev, e) => e.Name)
                    .Distinct()
                    .Take(3)
                    .ToListAsync(ct);

                var namesText = string.Join(", ", examNames);
                return Error.Conflict(
                    "QUESTION_IN_USE",
                    $"Câu hỏi '{question.Code}' đang được sử dụng trong đề thi ({namesText}). Vui lòng xác nhận để xóa câu hỏi này.");
            }

            // Gỡ liên kết SourceQuestionId ở ExamQuestions để snapshot đề thi không bị lỗi và không vi phạm ràng buộc FK
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"ExamQuestions\" SET \"SourceQuestionId\" = NULL WHERE \"SourceQuestionId\" = {id}",
                ct);
        }

        await db.DetachForDeletionAsync([id], ct);
        db.Questions.Remove(question);
        audit.Write(AuditActions.QuestionDeleted, nameof(Question), question.Id, new { question.Code, question.QuestionType, question.Content }, null);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>Chuẩn hóa input: mã option mặc định A, B, C…; nhãn Đúng/Sai cho TRUE_FALSE.</summary>
    internal static QuestionData ToData(QuestionInput input)
    {
        var options = new List<OptionData>();
        if (input.QuestionType is QuestionType.SingleChoice or QuestionType.MultipleChoice && input.Options is not null)
        {
            var used = input.Options.Where(o => !string.IsNullOrWhiteSpace(o.OptionCode))
                .Select(o => o.OptionCode!.Trim().ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
            var free = new Queue<string>(ChoiceCodes.Where(c => !used.Contains(c)));
            options.AddRange(input.Options.Select(o => new OptionData(
                string.IsNullOrWhiteSpace(o.OptionCode) ? free.Dequeue() : o.OptionCode.Trim().ToUpperInvariant(),
                o.Content,
                o.IsCorrect)));
        }
        else if (input.QuestionType == QuestionType.TrueFalse && input.Options is not null)
        {
            options.AddRange(input.Options
                .Select(o => (Code: o.OptionCode!.Trim().ToUpperInvariant(), o.Content, o.IsCorrect))
                .OrderBy(o => o.Code == Question.TrueCode ? 0 : 1)
                .Select(o => new OptionData(
                    o.Code,
                    string.IsNullOrWhiteSpace(o.Content) ? (o.Code == Question.TrueCode ? "Đúng" : "Sai") : o.Content,
                    o.IsCorrect)));
        }

        return new QuestionData(
            input.CategoryId,
            input.Content,
            input.ContentFormat,
            input.QuestionType,
            input.QuestionType == QuestionType.FillIn ? input.AnswerDataType : null,
            input.CorrectAnswerNumber,
            input.AnswerDataType == AnswerDataType.Number ? input.NumericTolerance ?? 0 : null,
            input.CaseSensitive,
            input.IgnoreAccent,
            input.Explanation,
            options,
            input.QuestionType == QuestionType.FillIn ? input.AcceptedAnswers?.ToList() ?? [] : [],
            input.Difficulty,
            input.Tags?.ToList() ?? [],
            input.QuestionType == QuestionType.MultipleChoice && input.PartialScoring,
            input.TheoryBasis);
    }

    private async Task<Error?> ValidateCategoryAsync(Guid? categoryId, CancellationToken ct)
    {
        if (categoryId is not { } id)
        {
            return null;
        }

        if (!await db.QuestionCategories.AnyAsync(c => c.Id == id && c.IsActive, ct))
        {
            return Error.Validation("CATEGORY_INVALID", "Danh mục không tồn tại hoặc đã bị tắt.", "categoryId");
        }

        return await db.CategoryHasChildrenAsync(id, ct)
            ? Error.Validation("CATEGORY_HAS_CHILDREN", CategoryFamily.HasChildrenMessage, "categoryId")
            : null;
    }

    private Task<Question?> LoadAsync(Guid id, bool tracking, CancellationToken ct)
    {
        IQueryable<Question> query = db.Questions.Include(q => q.Options).Include(q => q.AcceptedAnswers).Include(q => q.Tags);
        return (tracking ? query.Include(q => q.Fingerprint) : query.AsNoTracking()).SingleOrDefaultAsync(q => q.Id == id, ct);
    }

    private async Task<QuestionDetailDto> ToDetailAsync(Question q, CancellationToken ct)
    {
        var categoryName = q.CategoryId is null
            ? null
            : await db.QuestionCategories.Where(c => c.Id == q.CategoryId).Select(c => c.Name).SingleOrDefaultAsync(ct);
        var variantGroupSize = q.VariantGroupId is { } groupId ? await db.Questions.CountAsync(x => x.VariantGroupId == groupId, ct) : (int?)null;

        return new QuestionDetailDto(
            q.Id,
            q.Code,
            q.CategoryId,
            categoryName,
            q.Content,
            q.ContentFormat,
            q.QuestionType,
            q.AnswerDataType,
            q.CorrectAnswerNumber,
            q.NumericTolerance,
            q.CaseSensitive,
            q.IgnoreAccent,
            q.Explanation,
            q.IsActive,
            q.Options.OrderBy(o => o.DisplayOrder)
                .Select(o => new QuestionOptionDto(o.Id, o.OptionCode, o.Content, o.IsCorrect, o.DisplayOrder)).ToList(),
            q.AcceptedAnswers.OrderBy(a => a.DisplayOrder).Select(a => a.AnswerText).ToList(),
            q.CreatedAt,
            q.UpdatedAt,
            q.RowVersion.ToBase64(),
            q.Difficulty,
            q.Tags.Select(t => t.Tag).Order(StringComparer.Ordinal).ToList(),
            q.PartialScoring,
            mediaLinks.For([q.Content, q.Explanation, q.TheoryBasis, .. q.Options.Select(o => o.Content)]),
            q.TheoryBasis,
            q.VariantGroupId,
            variantGroupSize);
    }

    /// <summary>Các trường Markdown có thể chứa ảnh <c>media:&lt;id&gt;</c> (D-27).</summary>
    internal static IEnumerable<string?> MediaTexts(QuestionInput input) =>
        [input.Content, input.Explanation, input.TheoryBasis, .. (input.Options ?? []).Select(o => o.Content)];
}
