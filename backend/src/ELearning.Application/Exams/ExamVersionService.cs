using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Media;
using ELearning.Application.Questions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Grading;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Exams;

public interface IExamVersionService
{
    Task<Result<IReadOnlyList<VersionSummaryDto>>> ListAsync(Guid examId, CancellationToken ct);

    Task<Result<VersionDetailDto>> GetAsync(Guid examId, Guid versionId, CancellationToken ct);

    Task<Result<VersionDetailDto>> CreateAsync(Guid examId, CreateVersionRequest request, CancellationToken ct);

    /// <summary>Sửa chữ của phiên bản đang dùng bằng cách tạo bản nháp mới (D-79).</summary>
    Task<Result<VersionDetailDto>> ReviseContentAsync(Guid examId, Guid versionId, ReviseContentRequest request, CancellationToken ct);

    Task<Result<VersionDetailDto>> UpdateAsync(Guid examId, Guid versionId, UpdateVersionRequest request, CancellationToken ct);

    Task<Result> DeleteAsync(Guid examId, Guid versionId, CancellationToken ct);

    Task<Result<VersionDetailDto>> AddQuestionsAsync(Guid examId, Guid versionId, AddVersionQuestionsRequest request, CancellationToken ct);

    Task<Result<VersionDetailDto>> UpdateQuestionAsync(
        Guid examId, Guid versionId, Guid examQuestionId, UpdateVersionQuestionRequest request, CancellationToken ct);

    /// <summary>Cân đối điểm cả đề (D-82): lưu tất cả hoặc không.</summary>
    Task<Result<VersionDetailDto>> SetScoresAsync(Guid examId, Guid versionId, SetVersionScoresRequest request, CancellationToken ct);

    Task<Result<VersionDetailDto>> RemoveQuestionAsync(Guid examId, Guid versionId, Guid examQuestionId, CancellationToken ct);

    Task<Result<VersionDetailDto>> ReorderAsync(Guid examId, Guid versionId, ReorderQuestionsRequest request, CancellationToken ct);

    Task<Result<VersionDetailDto>> SyncAsync(Guid examId, Guid versionId, SyncQuestionsRequest request, CancellationToken ct);

    Task<Result<ExamPreviewDto>> PreviewAsync(Guid examId, Guid versionId, CancellationToken ct);

    Task<Result<ExamPreviewDto>> PreviewPublishedAsync(Guid examId, CancellationToken ct);

    Task<Result<VersionDetailDto>> AddPoolRuleAsync(Guid examId, Guid versionId, AddPoolRuleRequest request, CancellationToken ct);

    Task<Result<VersionDetailDto>> RefreshPoolRuleAsync(Guid examId, Guid versionId, Guid poolRuleId, CancellationToken ct);

    Task<Result<VersionDetailDto>> RemovePoolRuleAsync(Guid examId, Guid versionId, Guid poolRuleId, CancellationToken ct);

    Task<Result<MatrixStatsDto>> GetMatrixStatsAsync(Guid examId, Guid versionId, MatrixStatsQuery query, CancellationToken ct);

    Task<Result<VersionDetailDto>> MatrixDrawAsync(Guid examId, Guid versionId, MatrixDrawRequest request, CancellationToken ct);

    Task<Result<PublishValidationDto>> ValidateAsync(Guid examId, Guid versionId, CancellationToken ct);

    Task<Result<VersionDetailDto>> PublishAsync(Guid examId, Guid versionId, CancellationToken ct);
}

/// <summary>Phiên bản đề và snapshot câu hỏi (docs/02-nghiep-vu.md mục 4.3–4.5, docs/05-api.md mục 6.4–6.5).</summary>
internal sealed class ExamVersionService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    MediaLinks mediaLinks,
    IMediaService media,
    IAttemptLock uniqueErrors,
    IValidator<UpdateVersionRequest> updateValidator,
    IValidator<AddVersionQuestionsRequest> addQuestionsValidator,
    IValidator<SetVersionScoresRequest> scoresValidator,
    IValidator<MatrixDrawRequest> matrixDrawValidator) : IExamVersionService
{
    private static readonly Error VersionNotFound = Error.NotFound(message: "Không tìm thấy phiên bản đề.");

    private static readonly Error DraftExists = Error.Conflict(ErrorCodes.DraftVersionExists, "Đề đã có một phiên bản nháp.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result<IReadOnlyList<VersionSummaryDto>>> ListAsync(Guid examId, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return ExamService.ExamNotFound;
        }

        var versions = await db.ExamVersions.AsNoTracking().Where(v => v.ExamId == examId)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new VersionSummaryDto(
                v.Id, v.VersionNumber, v.Status,
                v.Questions.Count(q => q.PoolRuleId == null) + (v.PoolRules.Sum(r => (int?)r.DrawCount) ?? 0),
                (v.Questions.Where(q => q.PoolRuleId == null && (v.EssayGradingMode == EssayGradingMode.Manual || q.QuestionType != QuestionType.Essay)).Sum(q => (decimal?)q.Score) ?? 0) + (v.PoolRules.Where(r => v.EssayGradingMode == EssayGradingMode.Manual || r.QuestionType != QuestionType.Essay).Sum(r => (decimal?)(r.DrawCount * r.ScorePerQuestion)) ?? 0),
                v.PublishedAt, v.ArchivedAt, v.CreatedAt, null, v.EssayGradingMode))
            .ToListAsync(ct);
        return versions;
    }

    public async Task<Result<VersionDetailDto>> GetAsync(Guid examId, Guid versionId, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: false, ct);
        return version is null ? VersionNotFound : await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> CreateAsync(Guid examId, CreateVersionRequest request, CancellationToken ct)
    {
        var exam = await db.Exams.Include(e => e.Versions).SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ExamService.ExamNotFound;
        }

        if (exam.Versions.Any(v => v.IsDraft))
        {
            return DraftExists;
        }

        var sourceId = request.CopyFromVersionId
            ?? exam.Versions.SingleOrDefault(v => v.Status == ExamVersionStatus.Published)?.Id
            ?? exam.Versions.OrderByDescending(v => v.VersionNumber).First().Id;
        var source = await LoadVersionAsync(examId, sourceId, tracking: false, ct);
        if (source is null)
        {
            return VersionNotFound;
        }

        var draft = source.CopyAsDraft(examId, exam.Versions.Max(v => v.VersionNumber) + 1, currentUser.RequiredUserId, Now);
        db.ExamVersions.Add(draft);
        audit.Write(
            AuditActions.ExamVersionCreated, nameof(ExamVersion), draft.Id,
            newValue: new { ExamId = examId, draft.VersionNumber, CopiedFrom = source.VersionNumber });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(draft, ct);
    }

    public async Task<Result<VersionDetailDto>> ReviseContentAsync(
        Guid examId, Guid versionId, ReviseContentRequest request, CancellationToken ct)
    {
        var source = await LoadVersionAsync(examId, versionId, tracking: false, ct);
        if (source is null)
        {
            return VersionNotFound;
        }

        if (source.Status != ExamVersionStatus.Published)
        {
            return Error.Business(ErrorCodes.InvalidStateTransition, "Chỉ sửa được chữ của phiên bản đang dùng.");
        }

        var versions = await db.ExamVersions.AsNoTracking().Where(v => v.ExamId == examId)
            .Select(v => new { v.VersionNumber, v.Status }).ToListAsync(ct);
        if (versions.Exists(v => v.Status == ExamVersionStatus.Draft))
        {
            return DraftExists;
        }

        if (!source.HasFixedLayout)
        {
            return Error.Validation(
                ErrorCodes.ValidationFailed, "Không sửa được chữ khi đề có xáo câu, xáo đáp án hoặc câu bốc ngẫu nhiên.", "questions");
        }

        var (changes, errors) = ReadRevisions(source, request.Questions ?? []);
        if (errors.Count == 0)
        {
            errors.AddRange(await media.ValidateReferencesAsync(
                changes.Values.SelectMany(t => t.Options.Values.Append(t.Content)), "questions", ct));
        }

        if (errors.Count > 0)
        {
            return Result<VersionDetailDto>.Failure(errors);
        }

        var draft = source.ReviseText(versions.Max(v => v.VersionNumber) + 1, changes, currentUser.RequiredUserId, Now);
        db.ExamVersions.Add(draft);
        audit.Write(
            AuditActions.ExamVersionCreated, nameof(ExamVersion), draft.Id,
            newValue: new
            {
                ExamId = examId,
                draft.VersionNumber,
                CopiedFrom = source.VersionNumber,
                RevisedQuestions = source.Questions.Where(q => changes.ContainsKey(q.Id)).OrderBy(q => q.QuestionOrder)
                    .Select(q => new { q.Id, Order = q.QuestionOrder }).ToList(),
            });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (uniqueErrors.IsUniqueViolation(ex))
        {
            // Người khác vừa tạo bản nháp giữa lúc kiểm tra và lúc lưu
            return DraftExists;
        }

        return await ToDetailAsync(draft, ct);
    }

    /// <summary>Kiểm tra chữ gửi lên và chỉ giữ câu thật sự đổi chữ. Lỗi ghi theo vị trí câu trong request.</summary>
    private static (Dictionary<Guid, QuestionText> Changes, List<Error> Errors) ReadRevisions(
        ExamVersion source, IReadOnlyList<QuestionRevisionInput?> items)
    {
        var errors = new List<Error>();
        var changes = new Dictionary<Guid, QuestionText>();
        var seen = new HashSet<Guid>();
        void Fail(string message, string field) => errors.Add(Error.Validation(ErrorCodes.ValidationFailed, message, field));

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var field = $"questions[{i}]";
            if (item is null)
            {
                Fail("Thiếu dữ liệu câu hỏi.", field);
                continue;
            }

            var question = source.Questions.FirstOrDefault(q => q.Id == item.ExamQuestionId);
            if (question is null || !seen.Add(item.ExamQuestionId))
            {
                Fail(question is null ? "Câu hỏi không thuộc phiên bản này." : "Câu hỏi bị gửi trùng.", $"{field}.examQuestionId");
                continue;
            }

            var content = Clean(item.Content);
            if (content.Length is 0 or > CreateQuestionValidator.MaxContentLength)
            {
                Fail($"Nội dung câu hỏi phải có từ 1 đến {CreateQuestionValidator.MaxContentLength} ký tự.", $"{field}.content");
            }

            // Câu Đúng / Sai kiểu cũ có hai phương án cố định: chỉ sửa được phần đề
            var fixedOptions = question.QuestionType == QuestionType.TrueFalse
                && TrueFalseGrader.IsClassic(question.Options.Select(o => o.OptionCode).ToList());
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            var codes = new HashSet<string>(StringComparer.Ordinal);
            for (var j = 0; j < (item.Options?.Count ?? 0); j++)
            {
                var input = item.Options![j];
                var optionField = $"{field}.options[{j}]";
                if (input is null)
                {
                    Fail("Thiếu dữ liệu phương án.", optionField);
                    continue;
                }

                var option = question.Options.FirstOrDefault(o => string.Equals(o.OptionCode, input.OptionCode?.Trim(), StringComparison.OrdinalIgnoreCase));
                if (option is null || !codes.Add(option.OptionCode))
                {
                    Fail(option is null ? "Mã phương án không thuộc câu hỏi." : "Mã phương án bị trùng.", $"{optionField}.optionCode");
                    continue;
                }

                var text = Clean(input.Content);
                if (text.Length is 0 or > CreateQuestionValidator.MaxOptionLength)
                {
                    Fail($"Nội dung phương án phải có từ 1 đến {CreateQuestionValidator.MaxOptionLength} ký tự.", $"{optionField}.content");
                }
                else if (!SameText(text, option.Content))
                {
                    if (fixedOptions)
                    {
                        Fail("Phương án Đúng / Sai cố định không sửa được chữ.", $"{optionField}.content");
                    }

                    options[option.OptionCode] = text;
                }
            }

            if (options.Count > 0 || !SameText(content, question.Content))
            {
                changes[question.Id] = new QuestionText(content, options);
            }
        }

        if (errors.Count == 0 && changes.Count == 0)
        {
            Fail("Chưa có câu nào đổi chữ.", "questions");
        }

        return (changes, errors);
    }

    private static string Clean(string? text) => AnswerNormalizer.CleanContent(text ?? string.Empty);

    /// <summary>So chữ sau khi chuẩn hóa; ô nhập trên trình duyệt đổi CRLF thành LF nên không tính là sửa.</summary>
    private static bool SameText(string cleaned, string stored) =>
        string.Equals(NormalizeLines(cleaned), NormalizeLines(Clean(stored)), StringComparison.Ordinal);

    private static string NormalizeLines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    public async Task<Result<VersionDetailDto>> UpdateAsync(Guid examId, Guid versionId, UpdateVersionRequest request, CancellationToken ct)
    {
        var errors = await updateValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<VersionDetailDto>.Failure(errors);
        }

        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        if (!db.TryApplyRowVersion(version, request.RowVersion))
        {
            return RowVersionExtensions.MissingRowVersion();
        }

        // Đề luyện cá nhân không có giáo viên chấm (D-93); client không gửi trường này thì giữ nguyên (D-80)
        var isPersonal = await db.Exams.AnyAsync(e => e.Id == examId && e.OwnerUserId != null, ct);
        var essayGrading = isPersonal ? EssayGradingMode.None : request.EssayGradingMode ?? version.EssayGradingMode;
        var old = version.Settings;
        version.UpdateSettings(new VersionSettings(
            request.DurationMinutes, request.PassPercentage, request.ScoreVisibility, request.ReviewPolicy, request.ShuffleQuestions, request.ShuffleOptions,
            request.HintsEnabled, request.MaxHints, essayGrading));
        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, old, version.Settings);
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result> DeleteAsync(Guid examId, Guid versionId, CancellationToken ct)
    {
        var exam = await db.Exams.SingleOrDefaultAsync(e => e.Id == examId, ct);
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (exam is null || version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        if (exam.Status == ExamStatus.Draft)
        {
            return Error.Conflict(ErrorCodes.ExamNotDraft, "Đề chưa publish chỉ có một phiên bản; hãy xóa đề thay vì xóa phiên bản.");
        }

        db.ExamVersions.Remove(version);
        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, new { Deleted = version.VersionNumber });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<VersionDetailDto>> AddQuestionsAsync(
        Guid examId, Guid versionId, AddVersionQuestionsRequest request, CancellationToken ct)
    {
        var errors = await addQuestionsValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<VersionDetailDto>.Failure(errors);
        }

        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        // Hai dạng body (D-82): items có điểm từng câu; questionIds dùng chung một điểm, câu gửi trùng được bỏ qua
        var perQuestion = request.Items is { Count: > 0 };
        var items = perQuestion
            ? request.Items!.Select(i => (i!.QuestionId, i.Score)).ToList()
            : request.QuestionIds!.Distinct().Select(id => (QuestionId: id, request.Score)).ToList();
        var field = perQuestion ? "items" : "questionIds";
        var ids = items.ConvertAll(i => i.QuestionId);
        var questions = await db.Questions.AsNoTracking()
            .Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .Where(q => ids.Contains(q.Id))
            .ToListAsync(ct);
        if (questions.Count != ids.Count)
        {
            return Error.Validation(ErrorCodes.QuestionNotFound, "Có câu hỏi không tồn tại.", field);
        }

        if (questions.Exists(q => !q.IsActive))
        {
            return Error.Validation("QUESTION_INACTIVE", "Không thêm được câu hỏi đã bị tắt.", field);
        }

        if (await ExamFamilyAsync(examId, ct) is { } examFamily
            && questions.Count(q => q.CategoryId is not { } c || !examFamily.Contains(c)) is var outside and > 0)
        {
            return Error.Business(
                ErrorCodes.QuestionCategoryMismatch,
                $"Đề thuộc một chuyên đề: chỉ thêm được câu hỏi của chuyên đề đó ({outside} câu đã chọn thuộc chuyên đề khác).");
        }

        // Giữ đúng thứ tự admin chọn
        var added = 0;
        foreach (var (questionId, score) in items)
        {
            if (version.AddQuestion(questions.First(q => q.Id == questionId), score, Now) is not null)
            {
                added++;
            }
        }

        if (added > 0)
        {
            audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new { AddedQuestionIds = ids });
            await db.SaveChangesAsync(ct);
        }

        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> UpdateQuestionAsync(
        Guid examId, Guid versionId, Guid examQuestionId, UpdateVersionQuestionRequest request, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.SetQuestionScore(examQuestionId, request.Score);
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> SetScoresAsync(
        Guid examId, Guid versionId, SetVersionScoresRequest request, CancellationToken ct)
    {
        var errors = await scoresValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<VersionDetailDto>.Failure(errors);
        }

        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        var questionScores = (request.Questions ?? []).ToDictionary(q => q!.ExamQuestionId, q => q!.Score!.Value);
        var ruleScores = (request.PoolRules ?? []).ToDictionary(r => r!.PoolRuleId, r => r!.ScorePerQuestion!.Value);
        var fixedScores = version.FixedQuestions.ToDictionary(q => q.Id, q => q.Score);
        var ruleOldScores = version.PoolRules.ToDictionary(r => r.Id, r => r.ScorePerQuestion);
        if (!questionScores.Keys.All(fixedScores.ContainsKey))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có câu không phải câu cố định của phiên bản này. Tải lại trang rồi thử lại.", "questions");
        }

        if (!ruleScores.Keys.All(ruleOldScores.ContainsKey))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có quy tắc pool không thuộc phiên bản này. Tải lại trang rồi thử lại.", "poolRules");
        }

        version.SetScores(questionScores, ruleScores);
        // EF chỉ ghi những câu đổi điểm, nên hai người lưu cùng lúc sẽ trộn hai bộ điểm. Đổi RowVersion của phiên bản để
        // người lưu sau (hoặc người đang phát hành) nhận 409 và tải lại.
        db.Entry(version).Property(v => v.RowVersion).IsModified = true;
        audit.Write(
            AuditActions.ExamUpdated,
            nameof(ExamVersion),
            version.Id,
            new
            {
                Scores = questionScores.Keys.Select(id => new { Id = id, Score = fixedScores[id] }),
                PoolRuleScores = ruleScores.Keys.Select(id => new { Id = id, ScorePerQuestion = ruleOldScores[id] }),
            },
            new
            {
                Scores = questionScores.Select(q => new { Id = q.Key, Score = q.Value }),
                PoolRuleScores = ruleScores.Select(r => new { Id = r.Key, ScorePerQuestion = r.Value }),
            });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> RemoveQuestionAsync(Guid examId, Guid versionId, Guid examQuestionId, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        if (!version.RemoveQuestion(examQuestionId))
        {
            return Error.NotFound(ErrorCodes.QuestionNotFound, "Câu hỏi không thuộc phiên bản này.");
        }

        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new { RemovedExamQuestionId = examQuestionId });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> ReorderAsync(
        Guid examId, Guid versionId, ReorderQuestionsRequest request, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        var fixedQuestions = version.FixedQuestions.ToList();
        if (request.ExamQuestionIds.Count != fixedQuestions.Count
            || request.ExamQuestionIds.Distinct().Count() != fixedQuestions.Count
            || !request.ExamQuestionIds.All(id => fixedQuestions.Exists(q => q.Id == id)))
        {
            return Error.Validation("ORDER_INVALID", "Danh sách sắp xếp phải chứa đúng và đủ các câu hỏi của phiên bản.", "examQuestionIds");
        }

        // Hai bước trong một transaction để không vi phạm UQ_ExamQuestions_Order (docs/10-bay-ky-thuat.md mục 8)
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            version.ShiftOrdersForReorder();
            await db.SaveChangesAsync(ct);
            version.Reorder(request.ExamQuestionIds);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });

        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> SyncAsync(Guid examId, Guid versionId, SyncQuestionsRequest request, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        var targets = version.Questions
            .Where(q => q.SourceQuestionId is not null && (request.ExamQuestionIds is null || request.ExamQuestionIds.Contains(q.Id)))
            .ToList();
        var sourceIds = targets.Select(q => q.SourceQuestionId!.Value).ToList();
        var sources = await db.Questions.AsNoTracking()
            .Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .Where(q => sourceIds.Contains(q.Id))
            .ToDictionaryAsync(q => q.Id, ct);

        foreach (var target in targets.Where(t => sources.ContainsKey(t.SourceQuestionId!.Value)))
        {
            version.SyncQuestion(target.Id, sources[target.SourceQuestionId!.Value], Now);
        }

        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new { Synced = targets.Select(t => t.Id) });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> AddPoolRuleAsync(
        Guid examId, Guid versionId, AddPoolRuleRequest request, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        var tags = Question.NormalizeTags(request.AllTags);
        if (tags.Exists(t => t.Length > Question.MaxTagLength))
        {
            return Error.Validation("TAG_TOO_LONG", $"Tag tối đa {Question.MaxTagLength} ký tự.", "tags");
        }

        if (tags.Count > Question.MaxTags)
        {
            return Error.Validation("TAGS_TOO_MANY", $"Mỗi quy tắc tối đa {Question.MaxTags} tag.", "tags");
        }

        if (request.QuestionSetId is { } questionSetId && !await db.QuestionSets.AnyAsync(s => s.Id == questionSetId, ct))
        {
            return Error.Validation(ErrorCodes.QuestionSetNotFound, "Không tìm thấy ngân hàng nhỏ đã chọn.", "questionSetId");
        }

        // Đề có chuyên đề (D-30): quy tắc không chọn chuyên đề thì lấy chuyên đề của đề; chọn chuyên đề khác là lỗi
        var examCategory = await ExamCategoryAsync(examId, ct);
        var requested = request.CategoryIds ?? [];
        if (examCategory is { } examCategoryId && requested.Count > 0
            && !requested.All((await db.CategoryFamilyIdsAsync(examCategoryId, ct)).Contains))
        {
            return Error.Business(ErrorCodes.QuestionCategoryMismatch, "Đề thuộc một chuyên đề: quy tắc chỉ được lấy câu của chuyên đề đó.");
        }

        IReadOnlyList<Guid> categoryIdsOfRule = requested.Count == 0 && examCategory is { } ownCategory ? [ownCategory] : requested;
        var criteria = new PoolRuleCriteria(categoryIdsOfRule, request.Difficulties ?? [], tags, request.QuestionType, request.QuestionSetId);
        var candidates = await LoadPoolCandidatesAsync(version, criteria, excludeRuleId: null, ct);
        if (candidates.IsFailure)
        {
            return Result<VersionDetailDto>.Failure(candidates.Errors);
        }

        // Pool từ một file (D-81): thiếu câu là chọn sai số lượng, báo ngay thay vì chờ tới lúc publish
        if (request.QuestionSetId is not null && candidates.Value.Count < request.DrawCount)
        {
            return Error.Validation(
                ErrorCodes.InsufficientPoolCandidates,
                $"Ngân hàng nhỏ chỉ có {candidates.Value.Count} câu dùng được theo tiêu chí đã chọn, không đủ {request.DrawCount} câu cần bốc.",
                "drawCount");
        }

        var rule = version.AddPoolRule(criteria, request.DrawCount, request.ScorePerQuestion, candidates.Value, Now);
        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new
        {
            PoolRuleAdded = rule.Id,
            criteria,
            request.DrawCount,
            request.ScorePerQuestion,
            Candidates = candidates.Value.Count,
        });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> RefreshPoolRuleAsync(Guid examId, Guid versionId, Guid poolRuleId, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        var rule = version?.PoolRules.FirstOrDefault(r => r.Id == poolRuleId);
        if (version is null || rule is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();
        var candidates = await LoadPoolCandidatesAsync(version, rule.Criteria, rule.Id, ct);
        if (candidates.IsFailure)
        {
            return Result<VersionDetailDto>.Failure(candidates.Errors);
        }

        version.RefreshPoolRule(rule.Id, candidates.Value, Now, await CurrentFixedGroupsAsync(version, ct));
        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new { PoolRuleRefreshed = rule.Id, Candidates = candidates.Value.Count });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<VersionDetailDto>> RemovePoolRuleAsync(Guid examId, Guid versionId, Guid poolRuleId, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null || version.PoolRules.All(r => r.Id != poolRuleId))
        {
            return VersionNotFound;
        }

        version.RemovePoolRule(poolRuleId);
        audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new { PoolRuleRemoved = poolRuleId });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(version, ct);
    }

    public async Task<Result<MatrixStatsDto>> GetMatrixStatsAsync(
        Guid examId, Guid versionId, MatrixStatsQuery query, CancellationToken ct)
    {
        var version = await LoadVersionAsync(examId, versionId, tracking: false, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        var existingSourceIds = version.Questions
            .Where(q => q.SourceQuestionId.HasValue)
            .Select(q => q.SourceQuestionId!.Value)
            .ToHashSet();

        var baseQuery = db.Questions.AsNoTracking()
            .Where(q => q.IsActive && !existingSourceIds.Contains(q.Id));

        if (query.CategoryId.HasValue)
        {
            var family = await db.CategoryFamilyIdsAsync(query.CategoryId.Value, ct);
            baseQuery = baseQuery.Where(q => q.CategoryId != null && family.Contains(q.CategoryId.Value));
        }

        if (query.QuestionType.HasValue)
        {
            baseQuery = baseQuery.Where(q => q.QuestionType == query.QuestionType.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var tag = Question.NormalizeTag(query.Tag);
            baseQuery = baseQuery.Where(q => q.Tags.Any(t => t.Tag == tag));
        }

        var stats = await baseQuery
            .GroupBy(q => q.Difficulty)
            .Select(g => new { Difficulty = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int Count(QuestionDifficulty? difficulty) => stats.FirstOrDefault(s => s.Difficulty == difficulty)?.Count ?? 0;
        var total = stats.Sum(s => s.Count);

        var categoryGrouped = await baseQuery
            .GroupBy(q => new { q.CategoryId, q.Difficulty })
            .Select(g => new { g.Key.CategoryId, g.Key.Difficulty, Count = g.Count() })
            .ToListAsync(ct);

        var byCategory = categoryGrouped
            .GroupBy(x => x.CategoryId)
            .Select(cg =>
            {
                int CatCount(QuestionDifficulty? difficulty) => cg.FirstOrDefault(x => x.Difficulty == difficulty)?.Count ?? 0;
                return new CategoryMatrixStatsDto(
                    cg.Key,
                    cg.Sum(x => x.Count),
                    CatCount(QuestionDifficulty.Level1),
                    CatCount(QuestionDifficulty.Level2),
                    CatCount(QuestionDifficulty.Level3),
                    CatCount(QuestionDifficulty.Level4),
                    CatCount(null),
                    CatCount(QuestionDifficulty.Level5),
                    CatCount(QuestionDifficulty.Level6),
                    CatCount(QuestionDifficulty.Level7),
                    CatCount(QuestionDifficulty.Level8),
                    CatCount(QuestionDifficulty.Level9),
                    CatCount(QuestionDifficulty.Level10));
            })
            .ToList();

        return Result<MatrixStatsDto>.Success(new MatrixStatsDto(
            total,
            Count(QuestionDifficulty.Level1),
            Count(QuestionDifficulty.Level2),
            Count(QuestionDifficulty.Level3),
            Count(QuestionDifficulty.Level4),
            Count(null),
            byCategory,
            Count(QuestionDifficulty.Level5),
            Count(QuestionDifficulty.Level6),
            Count(QuestionDifficulty.Level7),
            Count(QuestionDifficulty.Level8),
            Count(QuestionDifficulty.Level9),
            Count(QuestionDifficulty.Level10)));
    }

    public async Task<Result<VersionDetailDto>> MatrixDrawAsync(
        Guid examId, Guid versionId, MatrixDrawRequest request, CancellationToken ct)
    {
        var errors = await matrixDrawValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<VersionDetailDto>.Failure(errors);
        }

        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (version is null)
        {
            return VersionNotFound;
        }

        version.EnsureDraft();

        var topics = request.Topics != null && request.Topics.Count > 0
            ? request.Topics.Where(t => t.TotalCount > 0).ToList()
            : [new MatrixTopicItem(
                request.CategoryId, request.Level1Count, request.Level2Count, request.Level3Count, request.Level4Count, request.ScorePerQuestion, request.Level5Count,
                request.Level6Count, request.Level7Count, request.Level8Count, request.Level9Count, request.Level10Count)];

        // Đề có chuyên đề (D-30): mục ma trận không chọn chuyên đề thì lấy chuyên đề của đề; chuyên đề khác là lỗi
        if (await ExamCategoryAsync(examId, ct) is { } examCategory)
        {
            var examFamily = await db.CategoryFamilyIdsAsync(examCategory, ct);
            if (topics.Exists(t => t.CategoryId is { } c && !examFamily.Contains(c)))
            {
                return Error.Business(ErrorCodes.QuestionCategoryMismatch, "Đề thuộc một chuyên đề: ma trận chỉ được lấy câu của chuyên đề đó.");
            }

            topics = topics.Select(t => t with { CategoryId = t.CategoryId ?? examCategory }).ToList();
        }

        var totalRequested = topics.Sum(t => t.TotalCount);
        if (totalRequested <= 0)
        {
            return Error.Validation("TOTAL_COUNT_ZERO", "Vui lòng chọn ít nhất 1 câu hỏi.", "totalCount");
        }

        if (version.EffectiveQuestionCount + totalRequested > ExamVersion.MaxQuestions)
        {
            return Error.Validation(
                "TOO_MANY_QUESTIONS",
                $"Thêm {totalRequested} câu sẽ vượt quá giới hạn tối đa {ExamVersion.MaxQuestions} câu của đề thi (hiện có {version.EffectiveQuestionCount} câu).",
                "totalCount");
        }

        if (request.Mode == MatrixDrawMode.Static)
        {
            var existingSourceIds = version.Questions
                .Where(q => q.SourceQuestionId.HasValue)
                .Select(q => q.SourceQuestionId!.Value)
                .ToHashSet();

            var baseQuery = db.Questions.AsNoTracking()
                .Where(q => q.IsActive && !existingSourceIds.Contains(q.Id));

            if (request.QuestionType.HasValue)
            {
                baseQuery = baseQuery.Where(q => q.QuestionType == request.QuestionType.Value);
            }

            if (!string.IsNullOrWhiteSpace(request.Tag))
            {
                var tag = Question.NormalizeTag(request.Tag);
                baseQuery = baseQuery.Where(q => q.Tags.Any(t => t.Tag == tag));
            }

            var categoryIds = topics.Where(t => t.CategoryId.HasValue).Select(t => t.CategoryId!.Value).Distinct().ToList();
            var categoryNames = categoryIds.Count > 0
                ? await db.QuestionCategories.AsNoTracking()
                    .Where(c => categoryIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.Name, ct)
                : new Dictionary<Guid, string>();

            // Gom mọi mức của mọi mục rồi mới bốc một lần: hai câu cùng nhóm biến thể không được cùng vào đề (D-106)
            var cells = new List<MatrixCell>();
            var loaded = new Dictionary<Guid, Question>();
            foreach (var topic in topics)
            {
                var topicQuery = baseQuery;
                if (topic.CategoryId.HasValue)
                {
                    var family = await db.CategoryFamilyIdsAsync(topic.CategoryId.Value, ct);
                    topicQuery = topicQuery.Where(q => q.CategoryId != null && family.Contains(q.CategoryId.Value));
                }

                var topicName = topic.CategoryId.HasValue && categoryNames.TryGetValue(topic.CategoryId.Value, out var cName)
                    ? $"Chuyên đề \"{cName}\""
                    : "Ngân hàng câu hỏi";

                foreach (var (difficulty, count) in LevelCounts(topic))
                {
                    var candidates = await topicQuery.Where(q => q.Difficulty == difficulty)
                        .Include(q => q.Options).Include(q => q.AcceptedAnswers)
                        .ToListAsync(ct);
                    // Hai mục có thể cùng chuyên đề: một câu phải là một đối tượng để không bị bốc hai lần
                    var shared = candidates.ConvertAll(q => loaded.TryGetValue(q.Id, out var known) ? known : loaded[q.Id] = q);
                    cells.Add(new MatrixCell(topicName, (int)difficulty, topic.ScorePerQuestion ?? request.ScorePerQuestion, new DrawDemand<Question>(shared, count)));
                }
            }

            var fixedGroups = version.FixedVariantGroups().Concat((await CurrentFixedGroupsAsync(version, ct)).Values.OfType<Guid>()).ToHashSet();
            var draw = DrawMatrix(cells, fixedGroups);
            if (draw.IsFailure)
            {
                return Result<VersionDetailDto>.Failure(draw.Errors);
            }

            var chosen = new List<Question>();
            foreach (var (cell, picked) in cells.Zip(draw.Value))
            {
                chosen.AddRange(picked);
                foreach (var question in picked)
                {
                    version.AddQuestion(question, cell.Score, Now);
                }
            }

            audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new
            {
                MatrixDrawMode = "STATIC",
                request.CategoryId,
                request.Level1Count,
                request.Level2Count,
                request.Level3Count,
                request.Level4Count,
                request.Level5Count,
                request.Level6Count,
                request.Level7Count,
                request.Level8Count,
                request.Level9Count,
                request.Level10Count,
                request.ScorePerQuestion,
                TopicCount = topics.Count,
                AddedCount = chosen.Count,
                QuestionIds = chosen.Select(q => q.Id).ToList()
            });

            await db.SaveChangesAsync(ct);
            return await ToDetailAsync(version, ct);
        }
        else // MatrixDrawMode.Pool
        {
            var addedRuleIds = new List<Guid>();

            foreach (var topic in topics)
            {
                var score = (topic.ScorePerQuestion ?? request.ScorePerQuestion)!.Value; // validator bắt buộc với POOL

                foreach (var item in LevelCounts(topic).Select(x => (x.Difficulty, x.Count)))
                {
                    var criteria = new PoolRuleCriteria(topic.CategoryId is { } topicCategory ? [topicCategory] : [], [item.Difficulty], string.IsNullOrWhiteSpace(request.Tag) ? [] : [request.Tag], request.QuestionType);
                    var candidates = await LoadPoolCandidatesAsync(version, criteria, excludeRuleId: null, ct);
                    if (candidates.IsFailure)
                    {
                        return Result<VersionDetailDto>.Failure(candidates.Errors);
                    }

                    if (candidates.Value.Count < item.Count)
                    {
                        return Error.Validation(
                            ErrorCodes.InsufficientPoolCandidates,
                            $"Số câu ứng viên ({candidates.Value.Count}) cho Mức {(int)item.Difficulty} không đủ số câu bốc {item.Count}.",
                            "drawCount");
                    }

                    var rule = version.AddPoolRule(criteria, item.Count, score, candidates.Value, Now);
                    addedRuleIds.Add(rule.Id);
                }
            }

            audit.Write(AuditActions.ExamUpdated, nameof(ExamVersion), version.Id, newValue: new
            {
                MatrixDrawMode = "POOL",
                request.CategoryId,
                request.Level1Count,
                request.Level2Count,
                request.Level3Count,
                request.Level4Count,
                request.Level5Count,
                request.Level6Count,
                request.Level7Count,
                request.Level8Count,
                request.Level9Count,
                request.Level10Count,
                TopicCount = topics.Count,
                PoolRuleIds = addedRuleIds
            });

            await db.SaveChangesAsync(ct);
            return await ToDetailAsync(version, ct);
        }
    }

    /// <summary>Một mức của một mục ma trận.</summary>
    private sealed record MatrixCell(string TopicName, int Level, decimal? Score, DrawDemand<Question> Demand);

    /// <summary>
    /// Bốc câu cho cả ma trận, không có hai câu cùng nhóm biến thể (D-106). Thiếu thì trả lỗi và không bốc gì: khác với pool,
    /// bộ câu được chốt ngay lúc này nên không thể chờ tới lúc phát hành mới báo.
    /// </summary>
    private static Result<IReadOnlyList<IReadOnlyList<Question>>> DrawMatrix(List<MatrixCell> cells, HashSet<Guid> fixedGroups)
    {
        var demands = cells.ConvertAll(c => c.Demand);

        // Thiếu câu trong ngân hàng, chưa xét nhóm biến thể
        var ignoringGroups = VariantGroupDraw.Pick(demands, _ => null, fixedGroups, random: null);
        for (var i = 0; i < cells.Count; i++)
        {
            var (cell, available) = (cells[i], ignoringGroups[i].Count);
            if (available < cell.Demand.Count)
            {
                return Error.Validation(
                    $"INSUFFICIENT_LEVEL{cell.Level}_QUESTIONS",
                    $"{cell.TopicName} chỉ còn {available} câu Mức {cell.Level} khả dụng, không đủ {cell.Demand.Count} câu yêu cầu.",
                    $"level{cell.Level}Count");
            }
        }

        var picked = VariantGroupDraw.Pick(demands, q => q.VariantGroupId, fixedGroups, Random.Shared);
        if (picked.Zip(demands).All(x => x.First.Count == x.Second.Count))
        {
            return Result<IReadOnlyList<IReadOnlyList<Question>>>.Success(picked);
        }

        foreach (var cell in cells)
        {
            var alone = VariantGroupDraw.Pick([cell.Demand], q => q.VariantGroupId, fixedGroups, random: null)[0].Count;
            if (alone < cell.Demand.Count)
            {
                return Error.Validation(
                    ErrorCodes.InsufficientVariantGroups,
                    $"{cell.TopicName}, Mức {cell.Level}: cần {cell.Demand.Count} câu nhưng chỉ có {alone} câu khác nhóm biến thể, thiếu {cell.Demand.Count - alone} câu.",
                    $"level{cell.Level}Count");
            }
        }

        var (needed, found) = (demands.Sum(d => d.Count), picked.Sum(p => p.Count));
        return Error.Validation(
            ErrorCodes.InsufficientVariantGroups,
            $"Các mục của ma trận dùng chung nhóm biến thể: cần {needed} câu nhưng chỉ xếp được {found} câu khác nhóm, thiếu {needed - found} câu.",
            "totalCount");
    }

    /// <summary>Nhóm biến thể hiện tại trong ngân hàng của các câu cố định, theo Id câu gốc.</summary>
    private async Task<Dictionary<Guid, Guid?>> CurrentFixedGroupsAsync(ExamVersion version, CancellationToken ct)
    {
        var ids = version.FixedQuestions.Select(q => q.SourceQuestionId).OfType<Guid>().ToList();
        return await db.Questions.AsNoTracking().Where(q => ids.Contains(q.Id)).ToDictionaryAsync(q => q.Id, q => q.VariantGroupId, ct);
    }

    /// <summary>Số câu cần bốc theo từng mức độ (Mức 1 … Mức 10) của một mục ma trận; bỏ mức 0 câu.</summary>
    private static IEnumerable<(QuestionDifficulty Difficulty, int Count)> LevelCounts(MatrixTopicItem topic) =>
        new (QuestionDifficulty Difficulty, int Count)[]
        {
            (QuestionDifficulty.Level1, topic.Level1Count),
            (QuestionDifficulty.Level2, topic.Level2Count),
            (QuestionDifficulty.Level3, topic.Level3Count),
            (QuestionDifficulty.Level4, topic.Level4Count),
            (QuestionDifficulty.Level5, topic.Level5Count),
            (QuestionDifficulty.Level6, topic.Level6Count),
            (QuestionDifficulty.Level7, topic.Level7Count),
            (QuestionDifficulty.Level8, topic.Level8Count),
            (QuestionDifficulty.Level9, topic.Level9Count),
            (QuestionDifficulty.Level10, topic.Level10Count),
        }.Where(x => x.Count > 0);

    /// <summary>
    /// Câu ứng viên: đang hoạt động, khớp mọi tiêu chí, chưa có trong version (trừ câu của chính quy tắc đang làm mới).
    /// Đếm trước để không nạp cả ngân hàng khi tiêu chí quá rộng.
    /// </summary>
    private async Task<Result<IReadOnlyList<Question>>> LoadPoolCandidatesAsync(
        ExamVersion version, PoolRuleCriteria criteria, Guid? excludeRuleId, CancellationToken ct)
    {
        var existing = version.Questions
            .Where(q => q.SourceQuestionId != null && (excludeRuleId == null || q.PoolRuleId != excludeRuleId))
            .Select(q => q.SourceQuestionId!.Value)
            .ToList();
        var query = db.Questions.AsNoTracking().Where(q => q.IsActive && !existing.Contains(q.Id));
        if (criteria.CategoryIds.Count > 0)
        {
            var families = new HashSet<Guid>();
            foreach (var categoryId in criteria.CategoryIds)
            {
                families.UnionWith(await db.CategoryFamilyIdsAsync(categoryId, ct));
            }

            var wanted = families.ToList();
            query = query.Where(q => q.CategoryId != null && wanted.Contains(q.CategoryId.Value));
        }

        if (criteria.Difficulties.Count > 0)
        {
            var levels = criteria.Difficulties.ToList();
            query = query.Where(q => q.Difficulty != null && levels.Contains(q.Difficulty.Value));
        }

        if (criteria.QuestionSetId is { } questionSetId)
        {
            query = query.Where(q => q.QuestionSetId == questionSetId);
        }

        if (criteria.QuestionType is { } type)
        {
            query = query.Where(q => q.QuestionType == type);
        }
        else if (criteria.QuestionSetId is not null)
        {
            // Đề bốc từ file dùng như BTVN chấm tự động: muốn có tự luận thì phải chọn loại câu Tự luận (D-81)
            query = query.Where(q => q.QuestionType != QuestionType.Essay);
        }

        if (criteria.Tags.Count > 0)
        {
            var tags = Question.NormalizeTags(criteria.Tags);
            query = query.Where(q => q.Tags.Any(t => tags.Contains(t.Tag)));
        }

        var count = await query.CountAsync(ct);
        if (count > ExamPoolRule.MaxCandidates)
        {
            return Error.Validation(
                "POOL_TOO_LARGE",
                $"Tiêu chí khớp {count} câu, vượt quá {ExamPoolRule.MaxCandidates}. Hãy lọc thêm theo danh mục, độ khó, tag hoặc loại câu.",
                "criteria");
        }

        var candidates = await query.Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .OrderBy(q => q.Code)
            .ToListAsync(ct);
        return Result<IReadOnlyList<Question>>.Success(candidates);
    }

    public async Task<Result<ExamPreviewDto>> PreviewAsync(Guid examId, Guid versionId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId, ct);
        var version = await LoadVersionAsync(examId, versionId, tracking: false, ct);
        if (exam is null || version is null)
        {
            return VersionNotFound;
        }

        // Xem trước như học viên: pool được bốc thử một lần (mỗi lần xem trước một bộ khác)
        var questions = version.DrawQuestions(Random.Shared, allowPartial: version.IsDraft)
            .Select((q, index) => ToPlayerQuestion(q, q.Id, index + 1, optionOrder: null, version.EssayGradingMode))
            .ToList();
        return new ExamPreviewDto(
            exam.Id,
            version.Id,
            exam.Name,
            exam.Instructions,
            version.DurationMinutes,
            questions.Count,
            version.EffectiveMaxScore,
            questions,
            mediaLinks.For(questions.SelectMany(MediaTexts)));
    }

    public async Task<Result<ExamPreviewDto>> PreviewPublishedAsync(Guid examId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return VersionNotFound;
        }

        var version = await db.ExamVersions.AsNoTracking()
            .Where(v => v.ExamId == examId && v.Status == ExamVersionStatus.Published)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(ct);

        version ??= await db.ExamVersions.AsNoTracking()
            .Where(v => v.ExamId == examId)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(ct);

        if (version is null)
        {
            return VersionNotFound;
        }

        return await PreviewAsync(examId, version.Id, ct);
    }

    /// <summary>Nội dung học viên nhìn thấy của một câu: đề và lựa chọn (không có giải thích), cho bảng ảnh (D-27).</summary>
    internal static IEnumerable<string?> MediaTexts(PlayerQuestionDto q) => [q.Content, .. q.Options.Select(o => o.Content)];

    public async Task<Result<PublishValidationDto>> ValidateAsync(Guid examId, Guid versionId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == examId, ct);
        var version = await LoadVersionAsync(examId, versionId, tracking: false, ct);
        if (exam is null || version is null)
        {
            return VersionNotFound;
        }

        var issues = version.ValidateForPublish(exam, exam.Assignments.Count > 0, Now);
        return new PublishValidationDto(issues.Count == 0, issues);
    }

    public async Task<Result<VersionDetailDto>> PublishAsync(Guid examId, Guid versionId, CancellationToken ct)
    {
        var exam = await db.Exams.Include(e => e.Assignments).Include(e => e.Versions).SingleOrDefaultAsync(e => e.Id == examId, ct);
        var version = await LoadVersionAsync(examId, versionId, tracking: true, ct);
        if (exam is null || version is null)
        {
            return VersionNotFound;
        }

        var issues = version.ValidateForPublish(exam, exam.Assignments.Count > 0, Now);
        if (issues.Count > 0)
        {
            var errors = new List<Error>
            {
                Error.Business(ErrorCodes.PublishValidationFailed, $"Không thể publish đề thi: có {issues.Count} lỗi."),
            };
            errors.AddRange(issues.Select(i => new Error(ErrorType.BusinessRule, i.Code, i.Message, i.Field)));
            return Result<VersionDetailDto>.Failure(errors);
        }

        // Một transaction: archive version cũ → publish version mới → audit (docs/02-nghiep-vu.md mục 4.5).
        // RowVersion của Exam / ExamVersion chặn hai admin publish cùng lúc (→ 409).
        var previous = exam.Versions.SingleOrDefault(v => v.Status == ExamVersionStatus.Published);
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (previous is not null)
            {
                // Archive và lưu trước, để UX_ExamVersions_OnePublished không bị vi phạm giữa chừng.
                previous.Archive(Now);
                await db.SaveChangesAsync(ct);
            }

            version.Publish(currentUser.RequiredUserId, Now);
            exam.MarkPublished(currentUser.RequiredUserId, Now);
            await db.AssignSlugAsync(exam, ct);
            audit.Write(
                AuditActions.ExamPublished, nameof(ExamVersion), version.Id,
                previous is null ? null : new { ArchivedVersion = previous.VersionNumber },
                new { ExamId = examId, version.VersionNumber, version.QuestionCount, version.MaxScore });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });

        return await ToDetailAsync(version, ct);
    }

    /// <summary>Câu hỏi dạng học viên thấy; optionOrder = thứ tự option riêng của lượt thi (null = mặc định).</summary>
    internal static PlayerQuestionDto ToPlayerQuestion(
        ExamQuestion q, Guid id, int order, string? optionOrder, EssayGradingMode essayGrading)
    {
        var options = q.Options.OrderBy(o => o.DisplayOrder).ToList();
        if (!string.IsNullOrEmpty(optionOrder))
        {
            var codes = optionOrder.Split(',');
            options = [.. options.OrderBy(o => Array.IndexOf(codes, o.OptionCode))];
        }

        // Không gợi ý độ dài đáp án (lộ đáp án): ô trả lời ngắn luôn mặc định 4 ô ở frontend.
        int? expectedLength = null;

        return new PlayerQuestionDto(
            id,
            order,
            q.Content,
            q.ContentFormat,
            q.QuestionType,
            q.AnswerDataType,
            q.CountedScore(essayGrading),
            options.Select(o => new PlayerOptionDto(o.OptionCode, o.Content)).ToList(),
            expectedLength);
    }

    private Task<Guid?> ExamCategoryAsync(Guid examId, CancellationToken ct) =>
        db.Exams.AsNoTracking().Where(e => e.Id == examId).Select(e => e.CategoryId).SingleOrDefaultAsync(ct);

    /// <summary>Chuyên đề của đề kèm các chuyên đề con; null nếu đề không thuộc chuyên đề nào.</summary>
    private async Task<List<Guid>?> ExamFamilyAsync(Guid examId, CancellationToken ct) =>
        await ExamCategoryAsync(examId, ct) is { } categoryId ? await db.CategoryFamilyIdsAsync(categoryId, ct) : null;

    private Task<ExamVersion?> LoadVersionAsync(Guid examId, Guid versionId, bool tracking, CancellationToken ct)
    {
        IQueryable<ExamVersion> query = db.ExamVersions
            .Include(v => v.Questions).ThenInclude(q => q.Options)
            .Include(v => v.Questions).ThenInclude(q => q.AcceptedAnswers)
            .Include(v => v.PoolRules)
            // Một câu truy vấn thì số dòng = câu × phương án × quy tắc bốc
            .AsSplitQuery();
        return (tracking ? query : query.AsNoTracking()).SingleOrDefaultAsync(v => v.Id == versionId && v.ExamId == examId, ct);
    }

    private async Task<VersionDetailDto> ToDetailAsync(ExamVersion version, CancellationToken ct)
    {
        var sourceIds = version.Questions.Where(q => q.SourceQuestionId != null).Select(q => q.SourceQuestionId!.Value).ToList();
        var sources = await db.Questions.AsNoTracking()
            .Where(q => sourceIds.Contains(q.Id))
            .Select(q => new { q.Id, q.Code, q.RowVersion, q.VariantGroupId })
            .ToDictionaryAsync(q => q.Id, ct);

        // Nhóm trong ngân hàng khác bản chụp: câu ứng viên của quy tắc, hoặc câu cố định cùng nhóm với một câu ứng viên
        Guid? CurrentGroup(ExamQuestion q) =>
            q.SourceQuestionId is { } sid && sources.TryGetValue(sid, out var s) ? s.VariantGroupId : q.VariantGroupId;
        var movedFixedGroups = version.FixedQuestions.Where(q => CurrentGroup(q) != q.VariantGroupId)
            .SelectMany(q => new[] { CurrentGroup(q), q.VariantGroupId }).OfType<Guid>().ToHashSet();
        bool GroupsChanged(Guid ruleId) => version.IsDraft && version.PoolCandidates(ruleId)
            .Any(q => CurrentGroup(q) is var current && (current != q.VariantGroupId || (current is { } group && movedFixedGroups.Contains(group))));

        var questions = version.Questions.OrderBy(q => q.QuestionOrder).Select(q =>
        {
            var source = q.SourceQuestionId is { } sid && sources.TryGetValue(sid, out var s) ? s : null;
            var changed = version.IsDraft && source is not null
                && (q.SourceRowVersion is null || !source.RowVersion.AsSpan().SequenceEqual(q.SourceRowVersion));
            return new VersionQuestionDto(
                q.Id,
                q.QuestionOrder,
                q.SourceQuestionId,
                source?.Code,
                changed,
                q.Content,
                q.ContentFormat,
                q.QuestionType,
                q.AnswerDataType,
                q.Score,
                q.IsVoided,
                q.Options.OrderBy(o => o.DisplayOrder).Select(o => new VersionOptionDto(o.OptionCode, o.Content, o.IsCorrect, o.DisplayOrder)).ToList(),
                q.AcceptedAnswers.OrderBy(a => a.DisplayOrder).Select(a => a.AnswerText).ToList(),
                q.CorrectAnswerNumber,
                q.NumericTolerance,
                q.CaseSensitive,
                q.IgnoreAccent,
                q.Explanation,
                q.PoolRuleId,
                q.TheoryBasis,
                q.VariantGroupId);
        }).ToList();

        var categoryIds = version.PoolRules.SelectMany(r => r.CategoryIds).Distinct().ToList();
        var categoryNames = await db.QuestionCategories.AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var setIds = version.PoolRules.Where(r => r.QuestionSetId != null).Select(r => r.QuestionSetId!.Value).Distinct().ToList();
        var setNames = setIds.Count == 0
            ? []
            : await db.QuestionSets.AsNoTracking().Where(s => setIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var poolRules = version.PoolRules.OrderBy(r => r.RuleOrder).Select(r => new PoolRuleDto(
                r.Id,
                r.RuleOrder,
                r.CategoryIds,
                r.CategoryIds.Where(categoryNames.ContainsKey).Select(cid => categoryNames[cid]).ToList(),
                r.Difficulties,
                r.Tags,
                r.QuestionType,
                r.DrawCount,
                r.ScorePerQuestion,
                version.PoolCandidates(r.Id).Count(),
                r.QuestionSetId,
                r.QuestionSetId is { } setId ? setNames.GetValueOrDefault(setId) : null,
                version.DistinctVariantCount(r.Id),
                GroupsChanged(r.Id)))
            .ToList();

        return new VersionDetailDto(
            version.Id,
            version.ExamId,
            version.VersionNumber,
            version.Status,
            version.DurationMinutes,
            version.PassPercentage,
            version.ScoreVisibility,
            version.ReviewPolicy,
            version.ShuffleQuestions,
            version.ShuffleOptions,
            version.HintsEnabled,
            version.MaxHints,
            version.EffectiveQuestionCount,
            version.EffectiveMaxScore,
            version.PublishedAt,
            version.ArchivedAt,
            questions,
            version.RowVersion.ToBase64(),
            poolRules,
            mediaLinks.For(version.Questions.SelectMany(q => (IEnumerable<string?>)[q.Content, q.Explanation, q.TheoryBasis, .. q.Options.Select(o => o.Content)])),
            version.EssayGradingMode,
            version.MissingScorePositions().Count,
            version.PoolVariantShortage());
    }
}
