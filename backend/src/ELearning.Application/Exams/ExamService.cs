using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Questions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Exams;

public interface IExamService
{
    Task<PagedResult<ExamListItemDto>> ListAsync(ExamListQuery query, CancellationToken ct);

    Task<Result<ExamDetailDto>> GetAsync(Guid id, CancellationToken ct);

    Task<Result<ExamDetailDto>> CreateAsync(CreateExamRequest request, CancellationToken ct);

    Task<Result<ExamDetailDto>> UpdateAsync(Guid id, UpdateExamRequest request, CancellationToken ct);

    Task<Result> DeleteAsync(Guid id, bool force, CancellationToken ct);

    /// <summary>Kiểm tra nhiều đề trước khi xóa (D-54): số lượt / học sinh đã làm, số lượt đang làm.</summary>
    Task<Result<IReadOnlyList<ExamDeleteCheckDto>>> CheckDeleteAsync(IReadOnlyList<Guid> ids, CancellationToken ct);

    /// <summary>Xóa nhiều đề (D-54): cùng quy tắc với xóa một đề, kiểm tra hết rồi mới xóa.</summary>
    Task<Result<BulkDeleteExamsResult>> BulkDeleteAsync(BulkDeleteExamsRequest request, CancellationToken ct);

    Task<Result<ExamDetailDto>> CloneAsync(Guid id, CloneExamRequest request, CancellationToken ct);

    Task<Result<ExamDetailDto>> CloseAsync(Guid id, CloseExamRequest request, CancellationToken ct);

    Task<Result<ExamDetailDto>> ReopenAsync(Guid id, CancellationToken ct);

    Task<Result<ExamDetailDto>> SetReviewPolicyAsync(Guid id, SetReviewPolicyRequest request, CancellationToken ct);

    Task<Result<AssignmentsDto>> SetClassroomReviewPolicyAsync(
        Guid id, Guid classroomId, SetClassroomReviewPolicyRequest request, CancellationToken ct);

    Task<Result<AssignmentsDto>> GetAssignmentsAsync(Guid id, CancellationToken ct);

    Task<Result<AssignmentsDto>> SetAssignmentsAsync(Guid id, SetAssignmentsRequest request, CancellationToken ct);

    Task<Result<UserOverrideDto>> SetUserOverrideAsync(Guid id, Guid userId, SetUserOverrideRequest request, CancellationToken ct);

    Task<Result<PagedResult<UserOverrideListItemDto>>> ListUserOverridesAsync(Guid id, PageRequest query, CancellationToken ct);
}

/// <summary>
/// Buộc nộp mọi lượt đang làm của một đề khi đóng đề với forceSubmitInProgress (D-06).
/// Được hiện thực ở module lượt thi (M5).
/// </summary>
public interface IExamAttemptCloser
{
    Task<int> ForceSubmitInProgressAsync(Guid examId, CancellationToken ct);
}

/// <summary>Đề thi (docs/02-nghiep-vu.md mục 4–5, docs/05-api.md mục 6.4).</summary>
internal sealed class ExamService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    IEnumerable<IExamAttemptCloser> attemptClosers,
    IValidator<CreateExamRequest> createValidator,
    IValidator<UpdateExamRequest> updateValidator) : IExamService
{
    internal static readonly Error ExamNotFound = Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");

    private static readonly Error CategoryNotFound =
        Error.Validation("CATEGORY_NOT_FOUND", "Chuyên đề không tồn tại hoặc đã tắt.", "categoryId");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<ExamListItemDto>> ListAsync(ExamListQuery query, CancellationToken ct)
    {
        // Đề luyện cá nhân do hệ thống sinh (D-64) không thuộc danh sách quản trị
        var exams = db.Exams.AsNoTracking().Where(e => e.OwnerUserId == null);
        if (query.Status is { } status)
        {
            exams = exams.Where(e => e.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            exams = exams.Where(e => EF.Functions.ILike(e.Code, kw) || EF.Functions.ILike(e.Name, kw));
        }

        if (query.CategoryId is { } categoryId)
        {
            var family = await db.CategoryFamilyIdsAsync(categoryId, ct);
            exams = exams.Where(e => e.CategoryId != null && family.Contains(e.CategoryId.Value));
        }

        if (query.Kind is { } kind)
        {
            exams = exams.Where(e => e.Kind == kind);
        }

        exams = (query.SortBy?.ToLowerInvariant(), query.SortDescending) switch
        {
            ("code", false) => exams.OrderBy(e => e.Code),
            ("code", true) => exams.OrderByDescending(e => e.Code),
            ("name", false) => exams.OrderBy(e => e.Name),
            ("name", true) => exams.OrderByDescending(e => e.Name),
            ("startat", false) => exams.OrderBy(e => e.StartAt),
            ("startat", true) => exams.OrderByDescending(e => e.StartAt),
            ("createdat", false) => exams.OrderBy(e => e.CreatedAt),
            _ => exams.OrderByDescending(e => e.CreatedAt),
        };

        var total = await exams.CountAsync(ct);
        var items = await exams.Skip(query.Skip).Take(query.PageSize)
            .Select(e => new ExamListItemDto(
                e.Id,
                e.Code,
                e.Name,
                e.Status,
                e.StartAt,
                e.EndAt,
                e.MaxAttempts,
                e.AccessMode,
                e.Versions.Where(v => v.Status == ExamVersionStatus.Published).Select(v => (int?)v.VersionNumber).FirstOrDefault(),
                e.Versions.Any(v => v.Status == ExamVersionStatus.Draft),
                db.ExamAttempts.Count(a => a.ExamId == e.Id),
                e.CreatedAt,
                e.UpdatedAt,
                e.CategoryId,
                db.QuestionCategories.Where(c => c.Id == e.CategoryId).Select(c => c.Name).FirstOrDefault(),
                e.Kind))
            .ToListAsync(ct);

        return new PagedResult<ExamListItemDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<Result<ExamDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct);
        return exam is null ? ExamNotFound : await ToDetailAsync(exam, ct);
    }

    public async Task<Result<ExamDetailDto>> CreateAsync(CreateExamRequest request, CancellationToken ct)
    {
        var errors = await createValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<ExamDetailDto>.Failure(errors);
        }

        var code = request.Code.Trim();
        if (await db.Exams.AnyAsync(e => e.Code == code, ct))
        {
            return Error.Conflict(ErrorCodes.DuplicateCode, "Mã đề đã tồn tại.");
        }

        if (request.CategoryId is { } categoryId && !await db.QuestionCategories.AnyAsync(c => c.Id == categoryId && c.IsActive, ct))
        {
            return CategoryNotFound;
        }

        var settings = new VersionSettings(
            request.DurationMinutes, request.PassPercentage, request.ScoreVisibility, request.ReviewPolicy, request.ShuffleQuestions, request.ShuffleOptions,
            request.HintsEnabled, request.MaxHints);
        var exam = Exam.Create(code, request.ToDetails(), settings, currentUser.RequiredUserId, Now);
        db.Exams.Add(exam);
        audit.Write(AuditActions.ExamCreated, nameof(Exam), exam.Id, newValue: new { exam.Code, exam.Name });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(exam, ct);
    }

    public async Task<Result<ExamDetailDto>> UpdateAsync(Guid id, UpdateExamRequest request, CancellationToken ct)
    {
        var errors = await updateValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<ExamDetailDto>.Failure(errors);
        }

        var exam = await db.Exams.Include(e => e.Versions).Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        if (!db.TryApplyRowVersion(exam, request.RowVersion))
        {
            return RowVersionExtensions.MissingRowVersion();
        }

        var details = request.ToDetails();

        // Loại đề (D-33) chỉ đổi được khi đề chưa từng mở: đề đã mở có học viên làm theo quy tắc của loại hiện tại
        if (details.Kind != exam.Kind && exam.Status != ExamStatus.Draft)
        {
            return Error.Conflict("EXAM_KIND_LOCKED", "Đề đã mở nên không đổi được loại đề (đề tính điểm / đề luyện).");
        }

        if (details.RetakeScoringPolicy != exam.RetakeScoringPolicy && await db.ExamAttempts.AnyAsync(a => a.ExamId == id, ct))
        {
            return Error.Conflict(ErrorCodes.RetakePolicyLocked, "Không thể đổi cách tính điểm khi đề đã có lượt thi.");
        }

        if (!string.IsNullOrWhiteSpace(request.Code) && request.Code.Trim() != exam.Code)
        {
            if (exam.Status != ExamStatus.Draft)
            {
                return Error.Conflict(ErrorCodes.ExamNotDraft, "Chỉ đổi được mã khi đề chưa từng publish.");
            }

            var code = request.Code.Trim();
            if (await db.Exams.AnyAsync(e => e.Code == code && e.Id != id, ct))
            {
                return Error.Conflict(ErrorCodes.DuplicateCode, "Mã đề đã tồn tại.");
            }

            exam.ChangeCode(code);
        }

        if (details.CategoryId != exam.CategoryId && details.CategoryId is { } newCategory)
        {
            if (!await db.QuestionCategories.AnyAsync(c => c.Id == newCategory && c.IsActive, ct))
            {
                return CategoryNotFound;
            }

            if (await CategoryMismatchAsync(exam, newCategory, ct) is { } mismatch)
            {
                return mismatch;
            }
        }

        // Quy tắc chéo với version đang publish (docs/02-nghiep-vu.md mục 4.5)
        if (exam.Versions.SingleOrDefault(v => v.Status == ExamVersionStatus.Published) is { } published)
        {
            var issues = CrossRuleIssues(details, published.Settings, exam.Assignments.Count > 0);
            if (issues.Count > 0)
            {
                return Result<ExamDetailDto>.Failure(issues);
            }
        }

        var old = Snapshot(exam);
        exam.UpdateDetails(details, currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.ExamUpdated, nameof(Exam), exam.Id, old, Snapshot(exam));
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(exam, ct);
    }

    public async Task<Result> DeleteAsync(Guid id, bool force, CancellationToken ct)
    {
        var exam = await db.Exams
            .Include(e => e.Assignments)
            .Include(e => e.Versions).ThenInclude(v => v.Questions).ThenInclude(q => q.Options)
            .Include(e => e.Versions).ThenInclude(v => v.Questions).ThenInclude(q => q.AcceptedAnswers)
            .Include(e => e.Versions).ThenInclude(v => v.PoolRules)
            .SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        var activeCount = await db.ExamAttempts.CountAsync(a => a.ExamId == id && a.Status == AttemptStatus.InProgress, ct);
        if (activeCount > 0)
        {
            return Error.Conflict(ErrorCodes.ExamHasActiveAttempts,
                $"Đề thi đang có {activeCount} học sinh đang làm bài. Hãy bắt nộp bài (đóng đề và buộc nộp) rồi mới xóa được.");
        }

        var attemptCount = await db.ExamAttempts.CountAsync(a => a.ExamId == id, ct);
        if (attemptCount > 0 && !force)
        {
            return Error.Conflict(ErrorCodes.ExamHasAttempts,
                $"Đề thi này đã có học sinh làm ({attemptCount} lượt thi). Nếu xóa, toàn bộ kết quả của học sinh đó cũng bị xóa hết.");
        }

        await db.InTransactionAsync(async () =>
        {
            if (attemptCount > 0)
            {
                // Xóa theo thứ tự phụ thuộc FK: câu trả lời → câu hỏi lượt thi → kết quả → lượt thi
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM "AttemptAnswerOptions" WHERE "AttemptAnswerId" IN (
                        SELECT aa."Id" FROM "AttemptAnswers" aa
                        JOIN "AttemptQuestions" aq ON aq."Id" = aa."AttemptQuestionId"
                        JOIN "ExamAttempts" a ON a."Id" = aq."AttemptId" WHERE a."ExamId" = {id})
                    """, ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM "AttemptAnswers" WHERE "AttemptQuestionId" IN (
                        SELECT aq."Id" FROM "AttemptQuestions" aq
                        JOIN "ExamAttempts" a ON a."Id" = aq."AttemptId" WHERE a."ExamId" = {id})
                    """, ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "QuestionReports" WHERE "ExamId" = {id}""", ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM "AttemptQuestions" WHERE "AttemptId" IN (SELECT "Id" FROM "ExamAttempts" WHERE "ExamId" = {id})
                    """, ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM "AttemptEvents" WHERE "AttemptId" IN (SELECT "Id" FROM "ExamAttempts" WHERE "ExamId" = {id})
                    """, ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM "ExamResultHistory" WHERE "ExamResultId" IN (SELECT "Id" FROM "ExamResults" WHERE "ExamId" = {id})
                    """, ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "ExamResults" WHERE "ExamId" = {id}""", ct);
                await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "ExamAttempts" WHERE "ExamId" = {id}""", ct);
            }

            // Lịch sử sửa đáp án của các câu thuộc đề này (đã hết kết quả tham chiếu)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM "AnswerKeyCorrections" WHERE "ExamQuestionId" IN (
                    SELECT q."Id" FROM "ExamQuestions" q JOIN "ExamVersions" v ON v."Id" = q."ExamVersionId" WHERE v."ExamId" = {id})
                """, ct);
            db.ExamUserOverrides.RemoveRange(await db.ExamUserOverrides.Where(o => o.ExamId == id).ToListAsync(ct));
            // Video đang dùng đề này làm đề luyện (D-38): chỉ bỏ liên kết, giữ video
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"VideoLessonPracticeExams\" WHERE \"ExamId\" = {id}", ct);
            // Phòng luyện (D-49): chỉ bỏ đề khỏi các mục, giữ mục
            await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "PracticeSectionExams" WHERE "ExamId" = {id}""", ct);
            db.Exams.Remove(exam);
            audit.Write(AuditActions.ExamDeleted, nameof(Exam), exam.Id, new { exam.Code, exam.Name, exam.Status, DeletedAttempts = attemptCount });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<ExamDeleteCheckDto>>> CheckDeleteAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ValidateBulkIds(ids) is { } invalid)
        {
            return invalid;
        }

        var distinct = ids.Distinct().ToList();
        var checks = await db.Exams.AsNoTracking()
            .Where(e => distinct.Contains(e.Id))
            .OrderBy(e => e.Code)
            .Select(e => new ExamDeleteCheckDto(
                e.Id,
                e.Code,
                e.Name,
                e.Status,
                db.ExamAttempts.Count(a => a.ExamId == e.Id),
                db.ExamAttempts.Where(a => a.ExamId == e.Id).Select(a => a.UserId).Distinct().Count(),
                db.ExamAttempts.Count(a => a.ExamId == e.Id && a.Status == AttemptStatus.InProgress)))
            .ToListAsync(ct);
        return checks;
    }

    public async Task<Result<BulkDeleteExamsResult>> BulkDeleteAsync(BulkDeleteExamsRequest request, CancellationToken ct)
    {
        var check = await CheckDeleteAsync(request.ExamIds, ct);
        if (check.IsFailure)
        {
            return Result<BulkDeleteExamsResult>.Failure(check.Errors);
        }

        var exams = check.Value;
        if (exams.Count == 0)
        {
            return ExamNotFound;
        }

        // Kiểm tra hết rồi mới xóa: một đề còn học sinh đang thi thì không xóa đề nào
        var active = exams.Where(e => e.ActiveAttemptCount > 0).ToList();
        if (active.Count > 0)
        {
            return Error.Conflict(ErrorCodes.ExamHasActiveAttempts,
                $"Có học sinh đang làm bài ở {active.Count} đề: {string.Join(", ", active.Select(e => e.Code))}. "
                + "Hãy bắt nộp bài (đóng đề và buộc nộp) rồi mới xóa được.");
        }

        var withAttempts = exams.Where(e => e.AttemptCount > 0).ToList();
        if (withAttempts.Count > 0 && !request.Force)
        {
            return Error.Conflict(ErrorCodes.ExamHasAttempts,
                $"{withAttempts.Count} đề đã có học sinh làm ({withAttempts.Sum(e => e.AttemptCount)} lượt thi). "
                + "Nếu xóa, toàn bộ kết quả của học sinh ở các đề đó cũng bị xóa hết.");
        }

        var deleted = 0;
        foreach (var exam in exams)
        {
            // Mỗi đề một transaction như xóa một đề; học sinh vừa bắt đầu thi giữa chừng thì đề đó báo lỗi và dừng
            var result = await DeleteAsync(exam.Id, request.Force, ct);
            if (result.IsFailure)
            {
                return deleted == 0
                    ? Result<BulkDeleteExamsResult>.Failure(result.Errors)
                    : Error.Conflict(result.FirstError.Code, $"Đã xóa {deleted} đề; dừng ở đề {exam.Code}: {result.FirstError.Message}");
            }

            deleted++;
        }

        return new BulkDeleteExamsResult(deleted, exams.Sum(e => e.AttemptCount));
    }

    private static Error? ValidateBulkIds(IReadOnlyList<Guid>? ids)
    {
        if (ids is null || ids.Count == 0)
        {
            return Error.Validation("EXAM_IDS_REQUIRED", "Chọn ít nhất một đề thi.", "examIds");
        }

        return ids.Count > BulkDeleteExamsRequest.MaxExams
            ? Error.Validation("TOO_MANY_EXAMS", $"Mỗi lần xóa tối đa {BulkDeleteExamsRequest.MaxExams} đề.", "examIds")
            : null;
    }

    public async Task<Result<ExamDetailDto>> CloneAsync(Guid id, CloneExamRequest request, CancellationToken ct)
    {
        var source = await db.Exams.AsNoTracking()
            .Include(e => e.Versions).ThenInclude(v => v.Questions).ThenInclude(q => q.Options)
            .Include(e => e.Versions).ThenInclude(v => v.Questions).ThenInclude(q => q.AcceptedAnswers)
            .Include(e => e.Versions).ThenInclude(v => v.PoolRules)
            .SingleOrDefaultAsync(e => e.Id == id, ct);
        if (source is null)
        {
            return ExamNotFound;
        }

        string code;
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            code = request.Code.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(code, ExamRules.CodePattern))
            {
                return Error.Validation("CODE_INVALID", "Mã đề không hợp lệ.", "code");
            }

            if (await db.Exams.AnyAsync(e => e.Code == code, ct))
            {
                return Error.Conflict(ErrorCodes.DuplicateCode, "Mã đề đã tồn tại.");
            }
        }
        else
        {
            code = await NextCopyCodeAsync(source.Code, ct);
        }

        // Nguồn: version đang publish, nếu không có thì version mới nhất
        var sourceVersion = source.Versions.SingleOrDefault(v => v.Status == ExamVersionStatus.Published)
            ?? source.Versions.OrderByDescending(v => v.VersionNumber).First();

        var details = new ExamDetails(
            string.IsNullOrWhiteSpace(request.Name) ? $"{source.Name} (bản sao)" : request.Name.Trim(),
            source.Description,
            source.Instructions,
            null,
            null,
            source.MaxAttempts,
            source.AccessMode,
            source.RetakeScoringPolicy,
            source.CategoryId,
            source.Kind);
        var clone = Exam.Create(code, details, sourceVersion.Settings, currentUser.RequiredUserId, Now);
        clone.Versions.Single().CopyFrom(sourceVersion, Now);
        db.Exams.Add(clone);
        audit.Write(AuditActions.ExamCreated, nameof(Exam), clone.Id, newValue: new { clone.Code, ClonedFrom = source.Code });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(clone, ct);
    }

    public async Task<Result<ExamDetailDto>> CloseAsync(Guid id, CloseExamRequest request, CancellationToken ct)
    {
        var exam = await db.Exams.SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        exam.Close(currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.ExamClosed, nameof(Exam), exam.Id, newValue: new { request.ForceSubmitInProgress });
        await db.SaveChangesAsync(ct);

        if (request.ForceSubmitInProgress)
        {
            foreach (var closer in attemptClosers)
            {
                await closer.ForceSubmitInProgressAsync(id, ct);
            }
        }

        return await ToDetailAsync(exam, ct);
    }

    public async Task<Result<ExamDetailDto>> ReopenAsync(Guid id, CancellationToken ct)
    {
        var exam = await db.Exams.SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        exam.Reopen(currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.ExamReopened, nameof(Exam), exam.Id);
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(exam, ct);
    }

    public async Task<Result<ExamDetailDto>> SetReviewPolicyAsync(Guid id, SetReviewPolicyRequest request, CancellationToken ct)
    {
        var exam = await db.Exams.Include(e => e.Versions).SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        foreach (var v in exam.Versions)
        {
            v.SetReviewPolicy(request.ReviewPolicy);
        }

        audit.Write(AuditActions.ExamUpdated, nameof(Exam), exam.Id, newValue: new { ReviewPolicy = request.ReviewPolicy.ToString() });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(exam, ct);
    }

    public async Task<Result<AssignmentsDto>> SetClassroomReviewPolicyAsync(
        Guid id, Guid classroomId, SetClassroomReviewPolicyRequest request, CancellationToken ct)
    {
        if (request.ReviewPolicy is { } policy && !Enum.IsDefined(policy))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Chính sách xem lại không hợp lệ.", "reviewPolicy");
        }

        var exam = await db.Exams.Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        var old = exam.Assignments.FirstOrDefault(a => a.ClassroomId == classroomId)?.ReviewPolicy;
        if (!exam.SetClassroomReviewPolicy(classroomId, request.ReviewPolicy))
        {
            return Error.NotFound(ErrorCodes.ClassroomNotFound, "Lớp chưa được gán đề này.");
        }

        if (old != request.ReviewPolicy)
        {
            audit.Write(
                AuditActions.ExamUpdated,
                nameof(Exam),
                exam.Id,
                new { ClassroomId = classroomId, ReviewPolicy = old?.ToString() },
                new { ClassroomId = classroomId, ReviewPolicy = request.ReviewPolicy?.ToString() });
            await db.SaveChangesAsync(ct);
        }

        return await ToAssignmentsAsync(exam, ct);
    }

    public async Task<Result<AssignmentsDto>> GetAssignmentsAsync(Guid id, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == id, ct);
        return exam is null ? ExamNotFound : await ToAssignmentsAsync(exam, ct);
    }

    public async Task<Result<AssignmentsDto>> SetAssignmentsAsync(Guid id, SetAssignmentsRequest request, CancellationToken ct)
    {
        var groupIds = request.GroupIds?.Distinct().ToList() ?? [];
        var userIds = request.UserIds?.Distinct().ToList() ?? [];
        var classroomIds = request.ClassroomIds?.Distinct().ToList() ?? [];
        if (groupIds.Count + userIds.Count + classroomIds.Count > 1000)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tối đa 1000 lớp, nhóm và người được gán.", "userIds");
        }

        var exam = await db.Exams.Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        if (await db.UserGroups.CountAsync(g => groupIds.Contains(g.Id), ct) != groupIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có nhóm không tồn tại.", "groupIds");
        }

        if (await db.Users.CountAsync(u => userIds.Contains(u.Id), ct) != userIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có người dùng không tồn tại.", "userIds");
        }

        if (await db.Classrooms.CountAsync(c => classroomIds.Contains(c.Id), ct) != classroomIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có lớp học không tồn tại.", "classroomIds");
        }

        if (request.AccessMode is { } requested && !Enum.IsDefined(requested))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Chế độ người được thi không hợp lệ.", "accessMode");
        }

        var accessMode = request.AccessMode ?? exam.AccessMode;
        if (exam.Status != ExamStatus.Draft && accessMode == AccessMode.Assigned && groupIds.Count + userIds.Count + classroomIds.Count == 0)
        {
            return Error.Business("NO_ASSIGNMENTS", "Đề đã publish ở chế độ giới hạn người thi phải được gán cho ít nhất một lớp, nhóm hoặc người.");
        }

        var changed = exam.SetAssignments(groupIds, userIds, currentUser.RequiredUserId, Now, classroomIds);
        if (accessMode != exam.AccessMode)
        {
            audit.Write(AuditActions.ExamUpdated, nameof(Exam), exam.Id, new { exam.AccessMode }, new { AccessMode = accessMode });
            exam.ChangeAccessMode(accessMode, currentUser.RequiredUserId, Now);
            changed = true;
        }

        if (changed)
        {
            audit.Write(AuditActions.ExamAssignmentsChanged, nameof(Exam), exam.Id, newValue: new { GroupIds = groupIds, UserIds = userIds, ClassroomIds = classroomIds });
            await db.SaveChangesAsync(ct);
        }

        return await ToAssignmentsAsync(exam, ct);
    }

    public async Task<Result<UserOverrideDto>> SetUserOverrideAsync(
        Guid id, Guid userId, SetUserOverrideRequest request, CancellationToken ct)
    {
        if (request.ExtraAttempts is < 0 or > Exam.MaxAttemptsLimit)
        {
            return Error.Validation("EXTRA_ATTEMPTS_INVALID", $"Số lượt cấp thêm phải từ 0 đến {Exam.MaxAttemptsLimit}.", "extraAttempts");
        }

        if (!await db.Exams.AnyAsync(e => e.Id == id, ct))
        {
            return ExamNotFound;
        }

        if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
        {
            return Error.NotFound(message: "Không tìm thấy người dùng.");
        }

        var entry = await db.ExamUserOverrides.SingleOrDefaultAsync(o => o.ExamId == id && o.UserId == userId, ct);
        var old = entry?.ExtraAttempts ?? 0;
        if (entry is null)
        {
            entry = new ExamUserOverride(id, userId, request.ExtraAttempts, request.Note, currentUser.RequiredUserId, Now);
            db.ExamUserOverrides.Add(entry);
        }
        else
        {
            entry.Set(request.ExtraAttempts, request.Note, currentUser.RequiredUserId, Now);
        }

        audit.Write(
            AuditActions.AttemptsGranted,
            nameof(Exam),
            id,
            new { UserId = userId, ExtraAttempts = old },
            new { UserId = userId, request.ExtraAttempts },
            request.Note);
        await db.SaveChangesAsync(ct);
        return new UserOverrideDto(entry.ExamId, entry.UserId, entry.ExtraAttempts, entry.Note, entry.UpdatedAt);
    }

    public async Task<Result<PagedResult<UserOverrideListItemDto>>> ListUserOverridesAsync(
        Guid id, PageRequest query, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == id, ct))
        {
            return ExamNotFound;
        }

        // Chỉ liệt kê các override còn hiệu lực (ExtraAttempts = 0 tương đương chưa cấp)
        var overrides =
            from o in db.ExamUserOverrides.AsNoTracking()
            join u in db.Users.AsNoTracking() on o.UserId equals u.Id
            where o.ExamId == id && o.ExtraAttempts > 0
            orderby o.UpdatedAt descending
            select new UserOverrideListItemDto(u.Id, u.UserName, u.FullName, o.ExtraAttempts, o.Note, o.UpdatedAt);

        var total = await overrides.CountAsync(ct);
        var items = await overrides.Skip(query.Skip).Take(query.PageSize).ToListAsync(ct);
        return new PagedResult<UserOverrideListItemDto>(items, query.Page, query.PageSize, total);
    }

    internal static List<Error> CrossRuleIssues(ExamDetails details, VersionSettings settings, bool hasAssignments)
    {
        var issues = new List<Error>();
        if (settings.ReviewPolicy == ReviewPolicy.AfterSubmit && details.MaxAttempts > 1)
        {
            issues.Add(Error.Business(
                "REVIEW_AFTER_SUBMIT_WITH_RETAKES", "Phiên bản đang publish cho xem đáp án ngay sau khi nộp nên đề chỉ được 1 lượt thi."));
        }

        if (details.EndAt is null
            && (settings.ReviewPolicy == ReviewPolicy.AfterExamEnd || settings.ScoreVisibility == ScoreVisibility.AfterExamEnd))
        {
            issues.Add(Error.Business("END_AT_REQUIRED", "Phiên bản đang publish cần có thời điểm kết thúc."));
        }

        if (details.AccessMode == AccessMode.Assigned && !hasAssignments)
        {
            issues.Add(Error.Business("NO_ASSIGNMENTS", "Đề giới hạn người thi nhưng chưa gán cho nhóm hoặc người nào."));
        }

        return issues;
    }

    private async Task<string> NextCopyCodeAsync(string sourceCode, CancellationToken ct)
    {
        var baseCode = sourceCode.Length > 90 ? sourceCode[..90] : sourceCode;
        for (var i = 1; ; i++)
        {
            var candidate = i == 1 ? $"{baseCode}-COPY" : $"{baseCode}-COPY{i}";
            if (!await db.Exams.AnyAsync(e => e.Code == candidate, ct))
            {
                return candidate;
            }
        }
    }

    private static object Snapshot(Exam e) => new
    {
        e.Code,
        e.Name,
        e.StartAt,
        e.EndAt,
        e.MaxAttempts,
        e.AccessMode,
        e.RetakeScoringPolicy,
        e.CategoryId,
        e.Kind,
    };

    /// <summary>
    /// Đổi sang chuyên đề <paramref name="categoryId"/> chỉ được khi mọi câu trong các version còn dùng (nháp, đang publish)
    /// thuộc chuyên đề đó và mọi quy tắc ngẫu nhiên lấy câu từ chính chuyên đề đó (D-30).
    /// </summary>
    private async Task<Error?> CategoryMismatchAsync(Exam exam, Guid categoryId, CancellationToken ct)
    {
        var versionIds = exam.Versions.Where(v => v.Status != ExamVersionStatus.Archived).Select(v => v.Id).ToList();
        var family = await db.CategoryFamilyIdsAsync(categoryId, ct);
        var outside = await db.ExamQuestions.AsNoTracking()
            .Where(q => versionIds.Contains(q.ExamVersionId) && q.PoolRuleId == null && q.SourceQuestionId != null)
            .Join(db.Questions, eq => eq.SourceQuestionId, q => q.Id, (eq, q) => q.CategoryId)
            .CountAsync(c => c == null || !family.Contains(c.Value), ct);
        var ruleCategories = await db.ExamVersions.AsNoTracking()
            .Where(v => versionIds.Contains(v.Id))
            .SelectMany(v => v.PoolRules)
            .Select(r => r.CategoryIds)
            .ToListAsync(ct);
        var rules = ruleCategories.Count(ids => ids.Length == 0 || !ids.All(family.Contains));
        if (outside == 0 && rules == 0)
        {
            return null;
        }

        var parts = new List<string>();
        if (outside > 0)
        {
            parts.Add($"{outside} câu hỏi");
        }

        if (rules > 0)
        {
            parts.Add($"{rules} quy tắc chọn ngẫu nhiên");
        }

        return Error.Business(
            ErrorCodes.ExamCategoryMismatch,
            $"Không đổi được chuyên đề: đề đang có {string.Join(" và ", parts)} không thuộc chuyên đề đã chọn. Gỡ chúng khỏi đề (hoặc để trống chuyên đề) rồi thử lại.");
    }

    private async Task<AssignmentsDto> ToAssignmentsAsync(Exam exam, CancellationToken ct)
    {
        var groupIds = exam.Assignments.Where(a => a.GroupId != null).Select(a => a.GroupId!.Value).ToList();
        var userIds = exam.Assignments.Where(a => a.UserId != null).Select(a => a.UserId!.Value).ToList();
        var groups = await db.UserGroups.AsNoTracking().Where(g => groupIds.Contains(g.Id))
            .OrderBy(g => g.Code)
            .Select(g => new AssignedGroupDto(g.Id, g.Code, g.Name, g.Members.Count)).ToListAsync(ct);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .OrderBy(u => u.UserName)
            .Select(u => new AssignedUserDto(u.Id, u.UserName, u.FullName)).ToListAsync(ct);
        var classroomIds = exam.Assignments.Where(a => a.ClassroomId != null).Select(a => a.ClassroomId!.Value).ToList();
        var classrooms = await db.Classrooms.AsNoTracking().Where(c => classroomIds.Contains(c.Id)).OrderBy(c => c.Code)
            .Select(c => new AssignedClassroomDto(c.Id, c.Code, c.Name, c.SchoolYear, c.Students.Count)).ToListAsync(ct);
        var policies = exam.Assignments.Where(a => a.ClassroomId != null).ToDictionary(a => a.ClassroomId!.Value, a => a.ReviewPolicy);
        classrooms = classrooms.ConvertAll(c => c with { ReviewPolicy = policies[c.Id] });
        return new AssignmentsDto(exam.AccessMode, groups, users, classrooms);
    }

    internal async Task<ExamDetailDto> ToDetailAsync(Exam exam, CancellationToken ct)
    {
        var versions = await db.ExamVersions.AsNoTracking().Where(v => v.ExamId == exam.Id)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new VersionSummaryDto(
                v.Id,
                v.VersionNumber,
                v.Status,
                v.Questions.Count(q => q.PoolRuleId == null) + (v.PoolRules.Sum(r => (int?)r.DrawCount) ?? 0),
                (v.Questions.Where(q => q.PoolRuleId == null && q.QuestionType != QuestionType.Essay).Sum(q => (decimal?)q.Score) ?? 0) + (v.PoolRules.Sum(r => (decimal?)(r.DrawCount * r.ScorePerQuestion)) ?? 0),
                v.PublishedAt,
                v.ArchivedAt,
                v.CreatedAt,
                v.ReviewPolicy))
            .ToListAsync(ct);
        var assignmentCount = await db.ExamAssignments.CountAsync(a => a.ExamId == exam.Id, ct);
        var hasAttempts = await db.ExamAttempts.AnyAsync(a => a.ExamId == exam.Id, ct);

        return new ExamDetailDto(
            exam.Id,
            exam.Code,
            exam.Name,
            exam.Description,
            exam.Instructions,
            exam.Status,
            exam.StartAt,
            exam.EndAt,
            exam.MaxAttempts,
            exam.AccessMode,
            exam.RetakeScoringPolicy,
            versions.SingleOrDefault(v => v.Status == ExamVersionStatus.Published)?.Id,
            versions.SingleOrDefault(v => v.Status == ExamVersionStatus.Draft)?.Id,
            assignmentCount,
            hasAttempts,
            versions,
            exam.CreatedAt,
            exam.UpdatedAt,
            exam.ClosedAt,
            exam.RowVersion.ToBase64(),
            versions.FirstOrDefault(v => v.Status == ExamVersionStatus.Published)?.ReviewPolicy,
            exam.CategoryId,
            exam.CategoryId is { } categoryId
                ? await db.QuestionCategories.AsNoTracking().Where(c => c.Id == categoryId).Select(c => c.Name).SingleOrDefaultAsync(ct)
                : null,
            exam.Kind);
    }
}
