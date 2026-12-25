using System.Globalization;
using ELearning.Application.AnswerImages;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Application.Exams;
using ELearning.Application.Media;
using ELearning.Application.Questions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Grading;
using ELearning.Domain.Results;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Attempts;

public interface IAttemptService
{
    Task<PagedResult<StudentExamListItemDto>> ListExamsAsync(Guid userId, StudentExamListQuery query, CancellationToken ct);

    /// <summary>Các mục Phòng luyện đang hiện, theo thứ tự quản trị sắp (D-49).</summary>
    Task<IReadOnlyList<StudentPracticeSectionDto>> ListPracticeSectionsAsync(Guid userId, CancellationToken ct);

    /// <summary>Bảng điểm theo chuyên đề, chỉ gồm điểm học viên được phép xem.</summary>
    Task<IReadOnlyList<StudentCategoryScoreDto>> CategoryScoresAsync(Guid userId, CancellationToken ct);

    Task<Result<StudentExamDetailDto>> GetExamAsync(Guid userId, Guid examId, CancellationToken ct);

    /// <summary>Như <see cref="GetExamAsync"/> nhưng tra theo địa chỉ theo tên (D-91), không phân biệt hoa / thường.</summary>
    Task<Result<StudentExamDetailDto>> GetExamBySlugAsync(Guid userId, string slug, CancellationToken ct);

    Task<Result<AttemptDto>> StartAsync(Guid userId, Guid examId, CancellationToken ct);

    Task<Result<AttemptDto>> GetAttemptAsync(Guid userId, Guid attemptId, CancellationToken ct);

    Task<Result<SaveAnswersResponse>> SaveAnswersAsync(Guid userId, Guid attemptId, SaveAnswersRequest request, CancellationToken ct);

    Task<Result<RecordEventsResponse>> RecordEventsAsync(Guid userId, Guid attemptId, RecordEventsRequest request, CancellationToken ct);

    Task<Result<RecordQuestionTimesResponse>> RecordQuestionTimesAsync(
        Guid userId, Guid attemptId, RecordQuestionTimesRequest request, CancellationToken ct);

    Task<Result<StudentResultDto>> SubmitAsync(Guid userId, Guid attemptId, CancellationToken ct);

    Task<Result<StudentResultDto>> GetResultAsync(Guid userId, Guid attemptId, CancellationToken ct);

    Task<Result<HintDto>> OpenHintAsync(Guid userId, Guid attemptId, Guid questionId, CancellationToken ct);

    /// <param name="staffView">
    /// true: quản trị / giáo viên xem lịch sử của học sinh (trang chi tiết tài khoản): hiện điểm bất kể chính sách hiển thị
    /// dành cho học sinh và hiện mọi lượt của đề luyện; false: học sinh tự xem.
    /// </param>
    Task<Result<PagedResult<StudentHistoryItemDto>>> HistoryAsync(Guid userId, StudentHistoryQuery query, CancellationToken ct, bool staffView = false);
}

/// <summary>Lượt thi của học viên (docs/02-nghiep-vu.md mục 5–7, docs/05-api.md mục 6.7).</summary>
internal sealed class AttemptService(
    IAppDbContext db,
    IAttemptLock attemptLock,
    IAttemptFinalizer finalizer,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    MediaLinks mediaLinks,
    AnswerImageLinks imageLinks,
    IOptions<ExamOptions> examOptions,
    IOptions<AppOptions> appOptions,
    IValidator<SaveAnswersRequest> saveValidator,
    IValidator<RecordEventsRequest> eventsValidator) : IAttemptService
{
    private static readonly Error ExamNotFound = Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
    private static readonly Error AttemptNotFound = Error.NotFound(ErrorCodes.AttemptNotFound, "Không tìm thấy lượt thi.");
    private static readonly Error NotInProgress = Error.Conflict(ErrorCodes.AttemptNotInProgress, "Lượt thi đã kết thúc.");
    private static readonly Error Expired = Error.Business(ErrorCodes.AttemptExpired, "Lượt thi đã hết giờ và đã được tự động nộp.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private TimeSpan Grace => TimeSpan.FromSeconds(examOptions.Value.SubmitGraceSeconds);

    // ----- Danh sách đề của học viên -----

    public async Task<PagedResult<StudentExamListItemDto>> ListExamsAsync(Guid userId, StudentExamListQuery query, CancellationToken ct)
    {
        // Đề luyện cá nhân (D-64) không nằm trong danh sách đề; học viên vào lại từ lịch sử thi
        var exams = AccessibleExams(userId).Where(e => e.OwnerUserId == null);
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            exams = exams.Where(e => EF.Functions.ILike(e.Code, kw) || EF.Functions.ILike(e.Name, kw)
                || db.QuestionCategories.Any(c => c.Id == e.CategoryId && EF.Functions.ILike(c.Name, kw)));
        }

        if (query.ClassroomId is { } classroomId)
        {
            // Lọc theo lớp chỉ khi học viên thuộc lớp đó (không để lộ đề gán cho lớp khác)
            var member = await db.ClassroomStudents.AnyAsync(s => s.UserId == userId && s.ClassroomId == classroomId, ct);
            exams = member ? exams.Where(e => e.Assignments.Any(a => a.ClassroomId == classroomId)) : exams.Where(_ => false);
        }

        if (query.Kind is { } kind)
        {
            exams = exams.Where(e => e.Kind == kind);
        }

        // D-86: đề luyện chỉ vào danh sách được giao khi có dòng gán áp dụng cho học viên, kể cả đề công khai
        if (query.Assigned)
        {
            var groupIds = ActiveGroupIds(userId);
            var classroomIds = ActiveClassroomIds(userId);
            exams = exams.Where(e => e.Kind == ExamKind.Graded
                || e.Assignments.Any(a => a.UserId == userId || groupIds.Contains(a.GroupId) || classroomIds.Contains(a.ClassroomId)));
        }

        if (query.InPracticeRoom)
        {
            exams = exams.Where(e => db.PracticeSectionExams.Any(l => l.ExamId == e.Id
                && db.PracticeSections.Any(s => s.Id == l.SectionId && s.IsActive
                    && (s.ParentId == null || db.PracticeSections.Any(p => p.Id == s.ParentId && p.IsActive)))));
        }

        // Mục Phòng luyện chỉ thu hẹp trong số đề học viên đã được thấy, không cấp thêm quyền (D-49)
        if (query.SectionId is { } sectionId)
        {
            exams = exams.Where(e => db.PracticeSectionExams.Any(l => l.ExamId == e.Id && l.SectionId == sectionId
                && db.PracticeSections.Any(s => s.Id == sectionId && s.IsActive
                    && (s.ParentId == null || db.PracticeSections.Any(p => p.Id == s.ParentId && p.IsActive)))));
        }

        var total = await exams.CountAsync(ct);
        var ordered = query.SectionId is { } orderSectionId
            ? exams.OrderBy(e => db.PracticeSectionExams
                .Where(l => l.SectionId == orderSectionId && l.ExamId == e.Id).Select(l => l.SortOrder).FirstOrDefault())
                .ThenBy(e => e.Id)
            : exams.OrderBy(e => e.StartAt == null ? 1 : 0).ThenByDescending(e => e.StartAt).ThenBy(e => e.Name).ThenBy(e => e.Id);
        var page = await ordered
            .Skip(query.Skip).Take(query.PageSize)
            .ToListAsync(ct);

        var examIds = page.Select(e => e.Id).ToList();
        var states = await LoadUserExamStatesAsync(userId, examIds, ct);
        var assignments = await LoadAssignmentInfoAsync(userId, examIds, ct);
        var categoryIds = page.Where(e => e.CategoryId != null).Select(e => e.CategoryId!.Value).Distinct().ToList();
        var categoryNames = await db.QuestionCategories.AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var items = page.Select(e =>
        {
            var state = states[e.Id];
            var assignment = assignments.GetValueOrDefault(e.Id);
            // Đề luyện (D-33): không tính giờ (0 phút) và không giới hạn lượt (MaxAttempts = 0)
            return new StudentExamListItemDto(
                e.Id, e.Code, e.Name, e.StartAt, state.CloseAt, e.IsPractice ? 0 : state.Version.DurationMinutes, state.Version.QuestionCount ?? 0,
                e.IsPractice ? 0 : state.Allowed, state.Used, Math.Max(0, state.Allowed - state.Used), state.InProgressId,
                state.OfficialScore, state.Availability, state.LatestAttemptId, state.Version.Id, e.Kind,
                e.CategoryId is { } categoryId ? categoryNames.GetValueOrDefault(categoryId) : null, state.OfficialMaxScore,
                assignment?.ByName, assignment?.At);
        }).ToList();

        return new PagedResult<StudentExamListItemDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<StudentPracticeSectionDto>> ListPracticeSectionsAsync(Guid userId, CancellationToken ct)
    {
        var accessible = AccessibleExams(userId);
        return await db.PracticeSections.AsNoTracking()
            .Where(s => s.IsActive && (s.ParentId == null || db.PracticeSections.Any(p => p.Id == s.ParentId && p.IsActive)))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Take(PracticeSection.MaxSections)
            .Select(s => new StudentPracticeSectionDto(
                s.Id,
                s.Name,
                s.Description,
                db.PracticeSectionExams.Count(l => l.SectionId == s.Id && accessible.Any(e => e.Id == l.ExamId)),
                s.ParentId,
                db.PracticeSectionExams.Count(l => l.SectionId == s.Id && accessible.Any(e => e.Id == l.ExamId)
                    && db.ExamAttempts.Any(a => a.ExamId == l.ExamId && a.UserId == userId
                        && (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted)))))
            .ToListAsync(ct);
    }

    public async Task<Result<StudentExamDetailDto>> GetExamAsync(Guid userId, Guid examId, CancellationToken ct) =>
        await ToExamDetailAsync(userId, await AccessibleExams(userId).SingleOrDefaultAsync(e => e.Id == examId, ct), ct);

    public async Task<Result<StudentExamDetailDto>> GetExamBySlugAsync(Guid userId, string slug, CancellationToken ct)
    {
        if (!ExamSlug.IsValid(slug))
        {
            return ExamNotFound;
        }

        // Slug đoán được: phải qua đúng AccessibleExams như mã đề, ngoài quyền thì trả lỗi giống hệt đề không tồn tại
        var normalized = ExamSlug.Normalize(slug);
        return await ToExamDetailAsync(userId, await AccessibleExams(userId).SingleOrDefaultAsync(e => e.NormalizedSlug == normalized, ct), ct);
    }

    private async Task<Result<StudentExamDetailDto>> ToExamDetailAsync(Guid userId, Exam? exam, CancellationToken ct)
    {
        if (exam is null)
        {
            return ExamNotFound;
        }

        var examId = exam.Id;
        var state = (await LoadUserExamStatesAsync(userId, [examId], ct))[examId];
        // Lượt học viên tự hủy khi bấm "làm lại" đề luyện ở video (D-38) không hiện cho học viên
        var attempts = await db.ExamAttempts.AsNoTracking()
            .Where(a => a.ExamId == examId && a.UserId == userId && !(a.Status == AttemptStatus.Cancelled && a.CancelledBy == userId))
            .OrderByDescending(a => a.AttemptNumber)
            .ToListAsync(ct);
        var results = await db.ExamResults.AsNoTracking()
            .Where(r => r.ExamId == examId && r.UserId == userId)
            .ToDictionaryAsync(r => r.AttemptId, ct);
        var versions = await db.ExamVersions.AsNoTracking()
            .Where(v => v.ExamId == examId)
            .ToDictionaryAsync(v => v.Id, ct);

        var summaries = attempts.Select(a =>
        {
            var version = versions[a.ExamVersionId];
            var visibility = ResultPolicy.Evaluate(
                a.Status, version.ScoreVisibility, version.ReviewPolicy, exam.EndAt, state.Used, state.Allowed, Now);
            results.TryGetValue(a.Id, out var r);
            var pending = r is { PendingManualCount: > 0 };
            var show = visibility.ScoreVisible && r is not null && !pending;
            return new StudentAttemptSummaryDto(
                a.Id, a.AttemptNumber, a.Status, a.StartedAt, a.ExpiredAt, a.SubmittedAt, show,
                show ? r!.TotalScore : null, show ? r!.MaxScore : null, show ? r!.Percentage : null, show ? r!.Passed : null, pending);
        }).ToList();

        return new StudentExamDetailDto(
            exam.Id, exam.Code, exam.Name, exam.Description, exam.Instructions, exam.StartAt, state.CloseAt,
            exam.IsPractice ? 0 : state.Version.DurationMinutes, state.Version.QuestionCount ?? 0, state.Version.MaxScore ?? 0, state.Version.PassPercentage,
            exam.IsPractice ? 0 : state.Allowed, state.Used, Math.Max(0, state.Allowed - state.Used), state.InProgressId, state.OfficialScore,
            state.Availability, summaries, exam.Kind, exam.Slug);
    }

    // ----- Bắt đầu -----

    public async Task<Result<AttemptDto>> StartAsync(Guid userId, Guid examId, CancellationToken ct)
    {
        var exam = await AccessibleExams(userId).SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return ExamNotFound;
        }

        var inProgress = await db.ExamAttempts.AsNoTracking()
            .Where(a => a.ExamId == examId && a.UserId == userId && a.Status == AttemptStatus.InProgress)
            .Select(a => (Guid?)a.Id)
            .SingleOrDefaultAsync(ct);
        if (inProgress is { } existingId)
        {
            return await GetAttemptAsync(userId, existingId, resumed: true, ct);
        }

        var state = (await LoadUserExamStatesAsync(userId, [examId], ct))[examId];
        switch (state.Availability)
        {
            // Request song song vừa tạo lượt giữa hai lần đọc → trả về lượt đó (D-07)
            case ExamAvailability.InProgress when state.InProgressId is { } racedId:
                return await GetAttemptAsync(userId, racedId, resumed: true, ct);
            case ExamAvailability.NoAttemptsLeft:
                return Error.Business(ErrorCodes.MaxAttemptsExceeded, "Bạn đã dùng hết số lượt thi.");
            case not ExamAvailability.Available:
                return Error.Business(ErrorCodes.ExamNotAvailable, "Đề thi hiện không mở.");
        }

        // Option cần cho việc xáo đáp án lúc bắt đầu (ExamAttempt.Start)
        var version = await db.ExamVersions.AsNoTracking().Include(v => v.Questions).ThenInclude(q => q.Options)
            .Include(v => v.PoolRules)
            .AsSplitQuery()
            .SingleAsync(v => v.ExamId == examId && v.Status == ExamVersionStatus.Published, ct);
        var nextNumber = (await db.ExamAttempts.Where(a => a.ExamId == examId && a.UserId == userId)
            .MaxAsync(a => (int?)a.AttemptNumber, ct) ?? 0) + 1;

        var attempt = ExamAttempt.Start(exam, version, userId, nextNumber, Now, currentUser.IpAddress, currentUser.UserAgent, closeAt: state.CloseAt);
        db.ExamAttempts.Add(attempt);
        audit.Write(AuditActions.AttemptStarted, nameof(ExamAttempt), attempt.Id, newValue: new { examId, attempt.AttemptNumber });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (attemptLock.IsUniqueViolation(ex))
        {
            // Hai request start song song: request thua trả về lượt của request thắng (D-07).
            db.ChangeTracker.Clear();
            var winner = await db.ExamAttempts.AsNoTracking()
                .Where(a => a.ExamId == examId && a.UserId == userId && a.Status == AttemptStatus.InProgress)
                .Select(a => (Guid?)a.Id)
                .SingleOrDefaultAsync(ct);
            return winner is { } winnerId
                ? await GetAttemptAsync(userId, winnerId, resumed: true, ct)
                : Error.Conflict(ErrorCodes.ConcurrencyConflict, "Vui lòng thử lại.");
        }

        return await GetAttemptAsync(userId, attempt.Id, resumed: false, ct);
    }

    public Task<Result<AttemptDto>> GetAttemptAsync(Guid userId, Guid attemptId, CancellationToken ct) =>
        GetAttemptAsync(userId, attemptId, resumed: false, ct);

    // ----- Lưu đáp án (D-18, D-21) -----

    public async Task<Result<SaveAnswersResponse>> SaveAnswersAsync(
        Guid userId, Guid attemptId, SaveAnswersRequest request, CancellationToken ct)
    {
        var errors = await saveValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<SaveAnswersResponse>.Failure(errors);
        }

        var outcome = await db.InTransactionAsync<Result<SaveAnswersResponse>>(
            async () =>
            {
                var attempt = await finalizer.LoadForUpdateAsync(attemptId, ct);
                if (attempt is null || attempt.UserId != userId)
                {
                    return AttemptNotFound;
                }

                if (!attempt.IsInProgress)
                {
                    return NotInProgress;
                }

                if (attempt.IsExpired(Now, Grace))
                {
                    // Quá ân hạn: nộp luôn trong request này (docs/02-nghiep-vu.md mục 6.5)
                    await finalizer.FinalizeLockedAsync(attempt, SubmitReason.TimeExpired, currentUser.IpAddress, ct);
                    await db.SaveChangesAsync(ct);
                    return Expired;
                }

                var snapshot = await db.ExamQuestions.AsNoTracking().Include(q => q.Options)
                    .Where(q => q.ExamVersionId == attempt.ExamVersionId)
                    .ToDictionaryAsync(q => q.Id, ct);

                var parsed = new List<(AttemptQuestion Question, SaveAnswerItem Item, string? Text, decimal? Number)>();
                var itemErrors = new List<Error>();
                for (var i = 0; i < request.Answers.Count; i++)
                {
                    var item = request.Answers[i];
                    var question = attempt.Questions.FirstOrDefault(q => q.Id == item.QuestionId);
                    if (question is null)
                    {
                        itemErrors.Add(Error.Business(ErrorCodes.InvalidAnswerShape, "Câu hỏi không thuộc lượt thi.") with { Field = $"answers[{i}].questionId" });
                        continue;
                    }

                    var check = ValidateShape(snapshot[question.ExamQuestionId], item, $"answers[{i}]");
                    if (check.Error is not null)
                    {
                        itemErrors.Add(check.Error);
                        continue;
                    }

                    parsed.Add((question, item, check.Text, check.Number));
                }

                if (itemErrors.Count > 0)
                {
                    return Result<SaveAnswersResponse>.Failure(itemErrors);
                }

                var now = Now;
                var saved = parsed.Select(p => new SavedAnswerDto(
                    p.Question.Id,
                    p.Question.Answer.Apply(
                        (p.Item.SelectedOptions ?? []).Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList(),
                        p.Text,
                        p.Number,
                        p.Item.IsMarkedForReview,
                        p.Item.ClientSeq,
                        now),
                    p.Question.Answer.ClientSeq)).ToList();

                await db.SaveChangesAsync(ct);
                return new SaveAnswersResponse(now, attempt.ExpiredAt, saved);
            },
            ct);

        return outcome;
    }

    // ----- Sự kiện -----

    public async Task<Result<RecordEventsResponse>> RecordEventsAsync(
        Guid userId, Guid attemptId, RecordEventsRequest request, CancellationToken ct)
    {
        var errors = await eventsValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<RecordEventsResponse>.Failure(errors);
        }

        var attempt = await db.ExamAttempts.AsNoTracking()
            .Where(a => a.Id == attemptId && a.UserId == userId)
            .Select(a => new { a.Status })
            .SingleOrDefaultAsync(ct);
        if (attempt is null)
        {
            return AttemptNotFound;
        }

        if (attempt.Status != AttemptStatus.InProgress)
        {
            return new RecordEventsResponse(0);
        }

        var existing = await db.AttemptEvents.CountAsync(e => e.AttemptId == attemptId, ct);
        var room = Math.Max(0, AttemptEvent.MaxEventsPerAttempt - existing);
        var now = Now;
        var accepted = request.Events.Take(room).ToList();
        db.AttemptEvents.AddRange(accepted.Select(e => new AttemptEvent(
            attemptId, e.Type, e.ClientTime is { } t ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : null, now, currentUser.IpAddress, e.Detail)));
        await db.SaveChangesAsync(ct);
        return new RecordEventsResponse(accepted.Count);
    }

    // ----- Thời gian làm từng câu (chỉ để xem lại, không ảnh hưởng điểm) -----

    public const int MaxQuestionTimeItems = 200;

    public async Task<Result<RecordQuestionTimesResponse>> RecordQuestionTimesAsync(
        Guid userId, Guid attemptId, RecordQuestionTimesRequest request, CancellationToken ct)
    {
        if (request.Items is null || request.Items.Count is 0 or > MaxQuestionTimeItems)
        {
            return Error.Validation("ITEMS_COUNT_INVALID", $"Mỗi lần gửi từ 1 đến {MaxQuestionTimeItems} câu.", "items");
        }

        if (request.Items.Any(i => i.Seconds < 0))
        {
            return Error.Validation("SECONDS_INVALID", "Số giây không được âm.", "items");
        }

        var attempt = await db.ExamAttempts.AsNoTracking()
            .Where(a => a.Id == attemptId && a.UserId == userId)
            .Select(a => new { a.Status, a.StartedAt })
            .SingleOrDefaultAsync(ct);
        if (attempt is null)
        {
            return AttemptNotFound;
        }

        // Đã nộp: bỏ qua lặng lẽ (lần gửi cuối có thể tới sau khi nộp bài)
        if (attempt.Status != AttemptStatus.InProgress)
        {
            return new RecordQuestionTimesResponse(0);
        }

        // Không tin số giây của client: mỗi câu không vượt quá thời gian đã trôi qua của lượt thi
        var elapsed = (int)Math.Ceiling(Math.Max(0, (Now - attempt.StartedAt).TotalSeconds));
        var seconds = request.Items.GroupBy(i => i.QuestionId).ToDictionary(g => g.Key, g => g.Max(i => i.Seconds));
        var ids = seconds.Keys.ToList();
        var questions = await db.AttemptQuestions.Where(q => q.AttemptId == attemptId && ids.Contains(q.Id)).ToListAsync(ct);
        var updated = questions.Count(q => q.RecordTimeSpent(seconds[q.Id], elapsed));
        if (updated > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return new RecordQuestionTimesResponse(updated);
    }

    // ----- Nộp bài (idempotent) -----

    public async Task<Result<StudentResultDto>> SubmitAsync(Guid userId, Guid attemptId, CancellationToken ct)
    {
        var outcome = await db.InTransactionAsync<Result<bool>>(
            async () =>
            {
                var attempt = await finalizer.LoadForUpdateAsync(attemptId, ct);
                if (attempt is null || attempt.UserId != userId)
                {
                    return AttemptNotFound;
                }

                if (attempt.IsInProgress)
                {
                    await finalizer.FinalizeLockedAsync(attempt, SubmitReason.Student, currentUser.IpAddress, ct);
                    await db.SaveChangesAsync(ct);
                }

                return true;
            },
            ct);

        if (outcome.IsFailure)
        {
            return Result<StudentResultDto>.Failure(outcome.Errors);
        }

        db.ChangeTracker.Clear();
        return await GetResultAsync(userId, attemptId, ct);
    }

    // ----- Kết quả và lịch sử -----

    public async Task<Result<StudentResultDto>> GetResultAsync(Guid userId, Guid attemptId, CancellationToken ct)
    {
        var attempt = await db.ExamAttempts.AsNoTracking()
            .Include(a => a.Questions).ThenInclude(q => q.Answer).ThenInclude(a => a.SelectedOptions)
            .SingleOrDefaultAsync(a => a.Id == attemptId && a.UserId == userId, ct);
        if (attempt is null)
        {
            return AttemptNotFound;
        }

        if (attempt.IsInProgress)
        {
            return Error.Business(ErrorCodes.ResultNotAvailable, "Lượt thi chưa được nộp.");
        }

        var exam = await db.Exams.AsNoTracking().SingleAsync(e => e.Id == attempt.ExamId, ct);
        var version = await db.ExamVersions.AsNoTracking().SingleAsync(v => v.Id == attempt.ExamVersionId, ct);
        var result = await db.ExamResults.AsNoTracking().SingleOrDefaultAsync(r => r.AttemptId == attemptId, ct);
        var state = (await LoadUserExamStatesAsync(userId, [exam.Id], ct))[exam.Id];
        var reviewPolicies = await ReviewPoliciesAsync(userId, exam.Id, version.ReviewPolicy, ct);
        // "Xem sau khi đóng đề" chờ mọi lớp / học viên hết giờ và không còn ai đang làm (D-78)
        var window = new ReviewWindow(
            await ExamCloseTimes.LastAsync(db, exam, ct), await ExamCloseTimes.CountInProgressAsync(db, exam.Id, ct) > 0);
        var visibility = ResultPolicy.EvaluateAny(
            attempt.Status, version.ScoreVisibility, reviewPolicies, exam.EndAt, window, state.Used, state.Allowed, Now);
        // Còn câu tự luận chờ chấm tay: chưa công bố điểm và chưa cho xem lại (điểm đang là tạm tính)
        var pending = result is { PendingManualCount: > 0 };
        var show = visibility.ScoreVisible && result is not null && !pending;

        IReadOnlyList<ReviewQuestionDto>? review = null;
        if (visibility.ReviewAvailable && result is not null && !pending)
        {
            review = await BuildReviewAsync(attempt, version, HintsAllowed(exam, version), ct);
        }

        // Phần tự động chấm không phải chờ giáo viên: hiện ngay khi chính sách cho xem điểm (D-80)
        var auto = visibility.ScoreVisible && result is not null ? await AutoScoreAsync(attempt, ct) : null;

        return new StudentResultDto(
            attempt.Id,
            exam.Id,
            exam.Name,
            attempt.AttemptNumber,
            attempt.Status,
            attempt.SubmitReason,
            attempt.StartedAt,
            attempt.SubmittedAt,
            result?.DurationSeconds,
            show,
            show ? result!.TotalScore : null,
            show ? result!.MaxScore : null,
            show ? result!.Percentage : null,
            show ? result!.CorrectCount : null,
            // Không gồm câu tự luận khi đề không chấm tay (D-70); chưa có kết quả thì theo số câu của lượt
            result?.TotalQuestion ?? attempt.QuestionCount,
            show ? result!.Passed : null,
            review is not null,
            visibility.ReviewAvailableAt,
            review,
            pending,
            // Chỉ ký ảnh của nội dung đang được trả về: chưa cho xem lại thì không có ảnh giải thích nào (D-27)
            review is null
                ? MediaLinks.EmptyMap
                : mediaLinks.For(review.SelectMany(q => (IEnumerable<string?>)[q.Content, q.Explanation, q.TheoryBasis, .. q.Options.Select(o => o.Content)])),
            auto?.Score,
            auto?.MaxScore);
    }

    private sealed record AutoScore(decimal Score, decimal MaxScore);

    /// <summary>Điểm các câu hệ thống tự chấm (mọi loại trừ tự luận), đọc từ điểm đã chấm trên snapshot.</summary>
    private async Task<AutoScore> AutoScoreAsync(ExamAttempt attempt, CancellationToken ct)
    {
        var maxScores = await db.ExamQuestions.AsNoTracking()
            .Where(q => q.ExamVersionId == attempt.ExamVersionId && q.QuestionType != QuestionType.Essay)
            .Select(q => new { q.Id, q.Score })
            .ToDictionaryAsync(q => q.Id, q => q.Score, ct);
        var auto = attempt.Questions.Where(q => maxScores.ContainsKey(q.ExamQuestionId)).ToList();
        return new AutoScore(auto.Sum(q => q.Answer.Score ?? 0m), auto.Sum(q => maxScores[q.ExamQuestionId]));
    }

    /// <summary>
    /// Chính sách xem lại áp dụng cho học viên (D-65, D-78): dòng gán trực tiếp có đặt riêng thì chỉ theo dòng đó; không thì theo các lớp được gán đề mà học viên đang thuộc (lớp đang hoạt
    /// động, lớp không đặt riêng thì theo đề). Không thuộc lớp nào được gán thì theo đề.
    /// </summary>
    private async Task<List<ReviewPolicy>> ReviewPoliciesAsync(Guid userId, Guid examId, ReviewPolicy examPolicy, CancellationToken ct)
    {
        var direct = await db.ExamAssignments.AsNoTracking()
            .Where(a => a.ExamId == examId && a.UserId == userId)
            .Select(a => a.ReviewPolicy)
            .SingleOrDefaultAsync(ct);
        if (direct is { } own)
        {
            return [own];
        }

        var classPolicies = await db.ExamAssignments.AsNoTracking()
            .Where(a => a.ExamId == examId && a.ClassroomId != null
                && db.ClassroomStudents.Any(s => s.ClassroomId == a.ClassroomId && s.UserId == userId)
                && db.Classrooms.Any(c => c.Id == a.ClassroomId && c.IsActive))
            .Select(a => a.ReviewPolicy)
            .ToListAsync(ct);
        return classPolicies.Count == 0 ? [examPolicy] : classPolicies.ConvertAll(p => p ?? examPolicy);
    }

    /// <summary>Gợi ý chỉ dành cho đề luyện (D-58) và khi version bật gợi ý (D-62).</summary>
    private static bool HintsAllowed(Exam exam, ExamVersion version) => exam.IsPractice && version.HintsEnabled;

    public async Task<Result<HintDto>> OpenHintAsync(Guid userId, Guid attemptId, Guid questionId, CancellationToken ct)
    {
        var owned = await db.ExamAttempts.AsNoTracking().AnyAsync(a => a.Id == attemptId && a.UserId == userId, ct);
        if (!owned)
        {
            return AttemptNotFound;
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            // Khóa lượt thi: hai yêu cầu cùng lúc không vượt được giới hạn
            await attemptLock.LockAsync(attemptId, ct);

            var attempt = await db.ExamAttempts.Include(a => a.Questions)
                .SingleAsync(a => a.Id == attemptId && a.UserId == userId, ct);
            var question = attempt.Questions.SingleOrDefault(q => q.Id == questionId);
            if (question is null)
            {
                return (Result<HintDto>)Error.NotFound(ErrorCodes.NotFound, "Không tìm thấy câu hỏi.");
            }

            // Chỉ mở khi đang làm (D-63): đã nộp thì gợi ý nằm sẵn trong phần xem lại
            if (!attempt.AcceptsAnswers(Now, Grace))
            {
                return NotInProgress;
            }

            var exam = await db.Exams.AsNoTracking().SingleAsync(e => e.Id == attempt.ExamId, ct);
            var version = await db.ExamVersions.AsNoTracking().SingleAsync(v => v.Id == attempt.ExamVersionId, ct);
            var theory = await db.ExamQuestions.AsNoTracking()
                .Where(q => q.Id == question.ExamQuestionId).Select(q => q.TheoryBasis).SingleAsync(ct);
            if (!HintsAllowed(exam, version) || string.IsNullOrWhiteSpace(theory))
            {
                return Error.NotFound(ErrorCodes.NotFound, "Câu này không có gợi ý.");
            }

            if (!attempt.TryOpenHint(question, version.MaxHints, Now))
            {
                return Error.Business(ErrorCodes.HintLimitReached, $"Bạn đã dùng hết {version.MaxHints} lượt gợi ý của bài này.");
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Result<HintDto>.Success(new HintDto(theory, attempt.HintsUsed, version.MaxHints, mediaLinks.For(theory)));
        });
    }

    public async Task<Result<PagedResult<StudentHistoryItemDto>>> HistoryAsync(Guid userId, StudentHistoryQuery query, CancellationToken ct, bool staffView = false)
    {
        var attempts = db.ExamAttempts.AsNoTracking()
            .Where(a => a.UserId == userId && !(a.Status == AttemptStatus.Cancelled && a.CancelledBy == userId));
        if (query.Kind is { } kind)
        {
            attempts = attempts.Where(a => db.Exams.Any(e => e.Id == a.ExamId && e.Kind == kind));
        }

        if (!string.IsNullOrWhiteSpace(query.Month))
        {
            if (!DateTime.TryParseExact(query.Month.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) || month.Year < 2000)
            {
                return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ (định dạng yyyy-MM).", "month");
            }

            // Ranh giới tháng theo giờ nghiệp vụ. Lọc trước khi gộp lượt luyện: mỗi tháng giữ lượt luyện cuối của tháng đó
            var zone = TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone);
            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(month, zone);
            var toUtc = TimeZoneInfo.ConvertTimeToUtc(month.AddMonths(1), zone);
            attempts = attempts.Where(a => a.SubmittedAt >= fromUtc && a.SubmittedAt < toUtc);
        }

        // Đề luyện cho làm lại không giới hạn: chỉ hiện lượt đã kết thúc gần nhất (giữ lượt đang làm nếu có)
        var all = attempts;
        if (!staffView)
        {
            attempts = attempts.Where(a =>
                a.Status == AttemptStatus.InProgress
                || !db.Exams.Any(e => e.Id == a.ExamId && e.Kind == ExamKind.Practice)
                || !all.Any(b => b.ExamId == a.ExamId && b.Status != AttemptStatus.InProgress && b.Status != AttemptStatus.Cancelled && b.AttemptNumber > a.AttemptNumber));
        }

        var total = await attempts.CountAsync(ct);
        var rows = await attempts
            .OrderByDescending(a => a.StartedAt).ThenBy(a => a.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(a => new
            {
                Attempt = a,
                Exam = db.Exams.Where(e => e.Id == a.ExamId).Select(e => new { e.Code, e.Name, e.EndAt }).Single(),
                Version = db.ExamVersions.Where(v => v.Id == a.ExamVersionId).Select(v => new { v.ScoreVisibility, v.ReviewPolicy }).Single(),
                Result = db.ExamResults.Where(r => r.AttemptId == a.Id)
                    .Select(r => new { r.TotalScore, r.MaxScore, r.Percentage, r.Passed, r.PendingManualCount, r.DurationSeconds, r.CorrectCount, r.TotalQuestion })
                    .SingleOrDefault(),
            })
            .ToListAsync(ct);

        var now = Now;
        var items = rows.Select(r =>
        {
            // Lịch sử chỉ cần biết có được xem điểm hay không; không cần số lượt còn lại.
            var pending = r.Result is { PendingManualCount: > 0 };
            var visible = (staffView || ResultPolicy.Evaluate(
                r.Attempt.Status, r.Version.ScoreVisibility, r.Version.ReviewPolicy, r.Exam.EndAt, 0, int.MaxValue, now).ScoreVisible)
                && r.Result is not null && !pending;
            return new StudentHistoryItemDto(
                r.Attempt.Id, r.Attempt.ExamId, r.Exam.Code, r.Exam.Name, r.Attempt.AttemptNumber, r.Attempt.Status,
                r.Attempt.StartedAt, r.Attempt.SubmittedAt, visible,
                visible ? r.Result!.TotalScore : null, visible ? r.Result!.MaxScore : null,
                visible ? r.Result!.Percentage : null, visible ? r.Result!.Passed : null, pending,
                r.Result?.DurationSeconds,
                // Số câu đúng cũng là thông tin điểm: chỉ trả khi được xem điểm
                visible ? r.Result!.CorrectCount : null, visible ? r.Result!.TotalQuestion : null);
        }).ToList();

        return new PagedResult<StudentHistoryItemDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<StudentCategoryScoreDto>> CategoryScoresAsync(Guid userId, CancellationToken ct)
    {
        // Kết quả còn câu tự luận chờ chấm và lượt đã hủy không được tính
        var rows = await (
            from r in db.ExamResults.AsNoTracking()
            join a in db.ExamAttempts on r.AttemptId equals a.Id
            join e in db.Exams on r.ExamId equals e.Id
            join v in db.ExamVersions on a.ExamVersionId equals v.Id
            where r.UserId == userId && r.PendingManualCount == 0 && a.Status != AttemptStatus.Cancelled && e.OwnerUserId == null
            select new
            {
                r.ExamId,
                r.TotalScore,
                r.Percentage,
                r.SubmittedAt,
                a.Status,
                v.ScoreVisibility,
                v.ReviewPolicy,
                e.EndAt,
                e.RetakeScoringPolicy,
                e.CategoryId,
            }).ToListAsync(ct);

        var now = Now;
        // Cùng chính sách hiển thị điểm với lịch sử thi (D-09); sau đó mỗi đề lấy một điểm chính thức (D-08)
        var official = rows
            .Where(r => ResultPolicy.Evaluate(r.Status, r.ScoreVisibility, r.ReviewPolicy, r.EndAt, 0, int.MaxValue, now).ScoreVisible)
            .GroupBy(r => r.ExamId)
            .Select(g => g.First().RetakeScoringPolicy == RetakeScoringPolicy.Highest
                ? g.OrderByDescending(r => r.TotalScore).ThenByDescending(r => r.Percentage).First()
                : g.OrderByDescending(r => r.SubmittedAt).First())
            .ToList();

        var ids = official.Where(r => r.CategoryId != null).Select(r => r.CategoryId!.Value).Distinct().ToList();
        var names = await db.QuestionCategories.AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Name,
                ParentName = db.QuestionCategories.Where(p => p.Id == c.ParentId).Select(p => p.Name).FirstOrDefault(),
            })
            .ToDictionaryAsync(c => c.Id, ct);

        return official
            .GroupBy(r => r.CategoryId)
            .Select(g =>
            {
                var category = g.Key is { } id ? names.GetValueOrDefault(id) : null;
                return new StudentCategoryScoreDto(
                    category?.Id, category?.Name, category?.ParentName, g.Count(),
                    Math.Round(g.Average(r => r.Percentage), 2, MidpointRounding.AwayFromZero),
                    g.Max(r => r.Percentage));
            })
            // Theo chuyên đề lớn rồi tới chuyên đề con; nhóm chưa gắn chuyên đề xuống cuối
            .OrderBy(s => s.CategoryId is null)
            .ThenBy(s => s.ParentName ?? s.CategoryName, StringComparer.Ordinal)
            .ThenBy(s => s.ParentName is not null)
            .ThenBy(s => s.CategoryName, StringComparer.Ordinal)
            .ToList();
    }

    // ----- Helpers -----

    /// <summary>
    /// Đề học viên được thấy: đã publish / đã đóng, và PUBLIC hoặc được gán (trực tiếp / qua nhóm đang hoạt động (D-10) /
    /// qua lớp học đang hoạt động mà học viên thuộc về (D-28)). Đề luyện cá nhân (D-64) chỉ chủ đề thấy.
    /// </summary>
    private IQueryable<Exam> AccessibleExams(Guid userId)
    {
        var groupIds = ActiveGroupIds(userId);
        var classroomIds = ActiveClassroomIds(userId);
        return db.Exams.AsNoTracking().Where(e =>
            e.Status != ExamStatus.Draft
            && (e.OwnerUserId == userId
                || (e.OwnerUserId == null && (e.AccessMode == AccessMode.Public
                    || e.Assignments.Any(a => a.UserId == userId || groupIds.Contains(a.GroupId) || classroomIds.Contains(a.ClassroomId))))));
    }

    private IQueryable<Guid?> ActiveGroupIds(Guid userId) => db.UserGroupMembers
        .Where(m => m.UserId == userId && db.UserGroups.Any(g => g.Id == m.GroupId && g.IsActive))
        .Select(m => (Guid?)m.GroupId);

    private IQueryable<Guid?> ActiveClassroomIds(Guid userId) => db.ClassroomStudents
        .Where(s => s.UserId == userId && db.Classrooms.Any(c => c.Id == s.ClassroomId && c.IsActive))
        .Select(s => (Guid?)s.ClassroomId);

    private sealed record AssignmentInfo(string? ByName, DateTime At);

    /// <summary>
    /// Người giao và ngày giao của từng đề: lấy từ dòng gán mới nhất đang áp dụng cho học viên, dù gán trực tiếp hay qua lớp / nhóm,
    /// để đề gán sau lên đầu danh sách (D-86). Đề không có dòng gán nào áp dụng (đề công khai) thì không có trong kết quả.
    /// </summary>
    private async Task<Dictionary<Guid, AssignmentInfo>> LoadAssignmentInfoAsync(
        Guid userId, IReadOnlyCollection<Guid> examIds, CancellationToken ct)
    {
        var groupIds = ActiveGroupIds(userId);
        var classroomIds = ActiveClassroomIds(userId);
        var rows = await db.ExamAssignments.AsNoTracking()
            .Where(a => examIds.Contains(a.ExamId)
                && (a.UserId == userId || groupIds.Contains(a.GroupId) || classroomIds.Contains(a.ClassroomId)))
            .Select(a => new
            {
                a.ExamId,
                a.CreatedAt,
                ByName = db.Users.Where(u => u.Id == a.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
            })
            .ToListAsync(ct);
        return rows.GroupBy(a => a.ExamId).ToDictionary(
            g => g.Key,
            g => g.OrderByDescending(a => a.CreatedAt)
                .Select(a => new AssignmentInfo(a.ByName, a.CreatedAt)).First());
    }

    private sealed record UserExamState(
        ExamVersion Version, int Allowed, int Used, Guid? InProgressId, decimal? OfficialScore, decimal? OfficialMaxScore,
        ExamAvailability Availability, Guid? LatestAttemptId, DateTime? CloseAt);

    private async Task<Dictionary<Guid, UserExamState>> LoadUserExamStatesAsync(
        Guid userId, IReadOnlyCollection<Guid> examIds, CancellationToken ct)
    {
        var exams = await db.Exams.AsNoTracking().Where(e => examIds.Contains(e.Id)).ToListAsync(ct);
        var versions = await db.ExamVersions.AsNoTracking()
            .Where(v => examIds.Contains(v.ExamId) && v.Status == ExamVersionStatus.Published)
            .ToDictionaryAsync(v => v.ExamId, ct);
        var attempts = await db.ExamAttempts.AsNoTracking()
            .Where(a => examIds.Contains(a.ExamId) && a.UserId == userId)
            .Select(a => new { a.Id, a.ExamId, a.ExamVersionId, a.Status, a.SubmittedAt })
            .ToListAsync(ct);
        var extras = await db.ExamUserOverrides.AsNoTracking()
            .Where(o => examIds.Contains(o.ExamId) && o.UserId == userId)
            .ToDictionaryAsync(o => o.ExamId, o => o.ExtraAttempts, ct);
        var results = await db.ExamResults.AsNoTracking()
            .Where(r => examIds.Contains(r.ExamId) && r.UserId == userId
                && db.ExamAttempts.Any(a => a.Id == r.AttemptId && a.Status != AttemptStatus.Cancelled))
            .Select(r => new { r.ExamId, r.TotalScore, r.MaxScore, r.SubmittedAt, r.PendingManualCount })
            .ToListAsync(ct);
        var closeTimes = await ExamCloseTimes.ForStudentAsync(db, userId, exams, ct);

        var now = Now;
        var states = new Dictionary<Guid, UserExamState>();
        foreach (var exam in exams)
        {
            if (!versions.TryGetValue(exam.Id, out var version))
            {
                continue;
            }

            var mine = attempts.Where(a => a.ExamId == exam.Id).ToList();
            // Đếm số lượt đã làm trên phiên bản hiện tại đang được xuất bản (Publish)
            var used = mine.Count(a => a.ExamVersionId == version.Id && a.Status != AttemptStatus.Cancelled);
            // Đề luyện làm lại không giới hạn (D-33): luôn còn một lượt
            var allowed = exam.IsPractice ? used + 1 : exam.MaxAttempts + extras.GetValueOrDefault(exam.Id);
            var inProgress = mine.FirstOrDefault(a => a.ExamVersionId == version.Id && a.Status == AttemptStatus.InProgress)?.Id;
            var latestAttemptId = mine
                .Where(a => a.Status is AttemptStatus.Submitted or AttemptStatus.AutoSubmitted)
                .OrderByDescending(a => a.SubmittedAt)
                .FirstOrDefault()?.Id;

            var availability = inProgress is not null ? ExamAvailability.InProgress
                : exam.Status == ExamStatus.Closed ? ExamAvailability.Closed
                : closeTimes[exam.Id] is { } end && now >= end ? ExamAvailability.Ended
                : exam.StartAt is { } start && now < start ? ExamAvailability.NotStarted
                : used >= allowed ? ExamAvailability.NoAttemptsLeft
                : ExamAvailability.Available;

            // Điểm chính thức theo RetakeScoringPolicy (D-08), chỉ hiện khi chính sách cho xem điểm.
            // Kết quả còn câu tự luận chờ chấm chưa được tính vào điểm chính thức hiển thị cho học viên
            var examResults = results.Where(r => r.ExamId == exam.Id && r.PendingManualCount == 0).ToList();
            var scoreVisible = version.ScoreVisibility == ScoreVisibility.Immediate
                || (version.ScoreVisibility == ScoreVisibility.AfterExamEnd && exam.EndAt is { } e && e <= now);
            var official = !scoreVisible ? null
                : exam.RetakeScoringPolicy == RetakeScoringPolicy.Highest
                    ? examResults.OrderByDescending(r => r.TotalScore).ThenByDescending(r => r.SubmittedAt).FirstOrDefault()
                    : examResults.OrderByDescending(r => r.SubmittedAt).FirstOrDefault();

            states[exam.Id] = new UserExamState(
                version, allowed, used, inProgress, official?.TotalScore, official?.MaxScore, availability, latestAttemptId, closeTimes[exam.Id]);
        }

        return states;
    }

    private async Task<Result<AttemptDto>> GetAttemptAsync(Guid userId, Guid attemptId, bool resumed, CancellationToken ct)
    {
        var attempt = await db.ExamAttempts.AsNoTracking()
            .Include(a => a.Questions).ThenInclude(q => q.Answer).ThenInclude(a => a.SelectedOptions)
            .SingleOrDefaultAsync(a => a.Id == attemptId && a.UserId == userId, ct);
        if (attempt is null)
        {
            return AttemptNotFound;
        }

        var exam = await db.Exams.AsNoTracking().SingleAsync(e => e.Id == attempt.ExamId, ct);
        var version = await db.ExamVersions.AsNoTracking().SingleAsync(v => v.Id == attempt.ExamVersionId, ct);
        var hintsAllowed = HintsAllowed(exam, version);
        var snapshot = await db.ExamQuestions.AsNoTracking().Include(q => q.Options)
            .Where(q => q.ExamVersionId == attempt.ExamVersionId)
            .ToDictionaryAsync(q => q.Id, ct);

        var images = await imageLinks.LoadAsync(db, QuestionsWithImages(attempt), ct);
        var questions = attempt.Questions.OrderBy(q => q.QuestionOrder).Select(q =>
        {
            var player = ExamVersionService.ToPlayerQuestion(
                snapshot[q.ExamQuestionId], q.Id, q.QuestionOrder, q.OptionOrder, version.EssayGradingMode);
            var answer = q.Answer;
            // Đang làm bài: gợi ý chỉ trả cho câu đã bấm mở (D-63), kể cả khi không giới hạn số câu
            var theory = snapshot[q.ExamQuestionId].TheoryBasis;
            var hasHint = hintsAllowed && !string.IsNullOrWhiteSpace(theory);
            var opened = hasHint && q.HintOpenedAt is not null;
            return new AttemptQuestionDto(
                player.Id,
                player.Order,
                player.Content,
                player.ContentFormat,
                player.Type,
                player.AnswerDataType,
                player.Score,
                player.Options,
                new AttemptAnswerStateDto(
                    answer.SelectedOptions.Select(o => o.OptionCode).Order(StringComparer.Ordinal).ToList(),
                    answer.AnswerText,
                    answer.IsMarkedForReview,
                    answer.ClientSeq),
                player.ExpectedLength,
                opened ? theory : null,
                hasHint && !opened,
                q.TimeSpentSeconds,
                images[q.Id].ToList());
        }).ToList();

        return new AttemptDto(
            attempt.Id, attempt.ExamId, exam.Name, attempt.AttemptNumber, attempt.Status, resumed,
            attempt.StartedAt, attempt.ExpiredAt, Now, questions,
            mediaLinks.For(questions.SelectMany(q => (IEnumerable<string?>)[q.Content, q.TheoryBasis, .. q.Options.Select(o => o.Content)])),
            exam.Kind,
            hintsAllowed ? version.MaxHints : null,
            attempt.HintsUsed);
    }

    private static List<Guid> QuestionsWithImages(ExamAttempt attempt) =>
        attempt.Questions.Where(q => q.Answer.ImageCount > 0).Select(q => q.Id).ToList();

    /// <summary>Kiểm tra dạng câu trả lời theo loại câu (INVALID_OPTION / INVALID_ANSWER_SHAPE / INVALID_NUMBER_FORMAT).</summary>
    private static (Error? Error, string? Text, decimal? Number) ValidateShape(ExamQuestion question, SaveAnswerItem item, string field)
    {
        var codes = (item.SelectedOptions ?? []).Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        var text = string.IsNullOrWhiteSpace(item.AnswerText) ? null : item.AnswerText.Trim();

        if (question.QuestionType == QuestionType.Essay)
        {
            return codes.Count > 0
                ? (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu tự luận không có lựa chọn.") with { Field = $"{field}.selectedOptions" }, null, null)
                : (null, text, null);
        }

        if (question.QuestionType == QuestionType.FillIn)
        {
            if (codes.Count > 0)
            {
                return (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu điền không có lựa chọn.") with { Field = $"{field}.selectedOptions" }, null, null);
            }

            if (text is not null && question.AnswerDataType == AnswerDataType.Number)
            {
                return NumericAnswerParser.TryParse(text, out var number)
                    ? (null, text, number)
                    : (Error.Business(ErrorCodes.InvalidNumberFormat, "Số không hợp lệ. Ví dụ hợp lệ: 3,5 hoặc 3.5") with { Field = $"{field}.answerText" }, null, null);
            }

            return (null, text, null);
        }

        if (question.QuestionType == QuestionType.TrueFalse)
        {
            var statements = question.Options.OrderBy(o => o.DisplayOrder).Select(o => o.OptionCode).ToList();
            if (TrueFalseGrader.IsClassic(statements))
            {
                // Kiểu cũ TRUE / FALSE: chọn đúng một, không nhận chữ (chọn cả hai không được nửa số điểm)
                if (text is not null)
                {
                    return (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu Đúng/Sai chỉ chọn Đúng hoặc Sai.") with { Field = $"{field}.answerText" }, null, null);
                }

                if (codes.Count > 1)
                {
                    return (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu này chỉ được chọn một lựa chọn.") with { Field = $"{field}.selectedOptions" }, null, null);
                }
            }
            else if (text is not null)
            {
                // Nhiều mệnh đề: {"A": true, "B": false}, khóa là mã mệnh đề của câu, mỗi mệnh đề một lần; lưu dạng chuẩn
                var known = statements.ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!TrueFalseGrader.TryParseJson(text, out var pairs)
                    || pairs.Any(p => !known.Contains(p.Key))
                    || pairs.Select(p => p.Key.ToUpperInvariant()).Distinct().Count() != pairs.Count)
                {
                    return (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu trả lời Đúng/Sai không hợp lệ.") with { Field = $"{field}.answerText" }, null, null);
                }

                var choices = TrueFalseGrader.ReadChoices(new StudentAnswer([], text, null), statements);
                text = System.Text.Json.JsonSerializer.Serialize(
                    statements.Where(choices.ContainsKey).ToDictionary(c => c, c => choices[c], StringComparer.Ordinal));
            }
        }
        else if (text is not null)
        {
            return (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu trắc nghiệm không nhận câu trả lời dạng chữ.") with { Field = $"{field}.answerText" }, null, null);
        }

        if (question.QuestionType is QuestionType.SingleChoice && codes.Count > 1)
        {
            return (Error.Business(ErrorCodes.InvalidAnswerShape, "Câu này chỉ được chọn một lựa chọn.") with { Field = $"{field}.selectedOptions" }, null, null);
        }

        var valid = question.Options.Select(o => o.OptionCode).ToHashSet(StringComparer.Ordinal);
        return codes.TrueForAll(valid.Contains)
            ? (null, text, null)
            : (Error.Business(ErrorCodes.InvalidOption, "Lựa chọn không thuộc câu hỏi.") with { Field = $"{field}.selectedOptions" }, null, null);
    }

    private async Task<IReadOnlyList<ReviewQuestionDto>> BuildReviewAsync(
        ExamAttempt attempt, ExamVersion version, bool hintsAllowed, CancellationToken ct)
    {
        var snapshot = await db.ExamQuestions.AsNoTracking()
            .Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .Where(q => q.ExamVersionId == attempt.ExamVersionId)
            .ToDictionaryAsync(q => q.Id, ct);
        var difficulties = await QuestionDifficulties.LoadAsync(db, snapshot.Values, ct);
        var images = await imageLinks.LoadAsync(db, QuestionsWithImages(attempt), ct);
        // Cùng điều kiện với nhận xét: người gọi đã kiểm chính sách xem lại và không còn câu chờ chấm (D-95)
        var gradedImages = await imageLinks.LoadGradedAsync(
            db, attempt.Questions.Where(q => q.Answer.ManualScore is not null).Select(q => q.Id).ToList(), ct);

        return attempt.Questions.OrderBy(q => q.QuestionOrder).Select(q =>
        {
            var eq = snapshot[q.ExamQuestionId];
            var player = ExamVersionService.ToPlayerQuestion(eq, q.Id, q.QuestionOrder, q.OptionOrder, version.EssayGradingMode);
            return new ReviewQuestionDto(
                q.Id,
                q.QuestionOrder,
                eq.Content,
                eq.ContentFormat,
                eq.QuestionType,
                eq.AnswerDataType,
                player.Score,
                player.Options,
                q.Answer.SelectedOptions.Select(o => o.OptionCode).Order(StringComparer.Ordinal).ToList(),
                q.Answer.AnswerText,
                eq.Options.Where(o => o.IsCorrect).OrderBy(o => o.DisplayOrder).Select(o => o.OptionCode).ToList(),
                eq.AcceptedAnswers.OrderBy(a => a.DisplayOrder).Select(a => a.AnswerText).ToList(),
                eq.CorrectAnswerNumber,
                q.Answer.IsCorrect ?? false,
                q.Answer.Score ?? 0,
                eq.IsVoided,
                eq.Explanation,
                q.Answer.ManualComment,
                // Xem lại sau khi nộp: hiện hết gợi ý, không tính giới hạn (D-58, D-63)
                hintsAllowed ? eq.TheoryBasis : null,
                q.TimeSpentSeconds,
                QuestionTimeLimits.SlowThresholdSeconds(eq.QuestionType, QuestionDifficulties.Of(difficulties, eq)),
                images[q.Id].ToList(),
                gradedImages[q.Id].ToList());
        }).ToList();
    }
}
