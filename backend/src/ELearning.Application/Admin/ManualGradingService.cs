using ELearning.Application.AnswerImages;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Grading;
using ELearning.Application.Media;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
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

    /// <summary>Chỉ lấy bài của một học sinh (mọi lượt).</summary>
    public Guid? UserId { get; init; }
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
    string? TheoryBasis = null,
    IReadOnlyList<AnswerImageDto>? Images = null);

/// <summary>
/// Trang Chấm tự luận (D-90). Đơn vị đếm là bài = một học sinh ở một đề, dù nộp mấy lượt: bài đã chấm khi mọi câu tự luận có trả lời
/// ở mọi lượt đã có điểm. Học sinh bỏ trống hết tự luận không được tính.
/// </summary>
public sealed record EssayGradingExamQuery : PageRequest
{
    /// <summary>Tìm theo mã hoặc tên đề.</summary>
    public string? Keyword { get; init; }
}

public sealed record EssayGradingExamDto(
    Guid ExamId, string Code, string Name, DateTime? EndAt, int SubmissionCount, int EssayQuestionCount, int GradedCount);

/// <param name="SeesAllClasses">false: chỉ gồm học sinh các lớp người xem chủ nhiệm.</param>
public sealed record EssayGradingOverviewDto(
    int ExamCount, int SubmissionCount, int PendingCount, int GradedCount, bool SeesAllClasses, PagedResult<EssayGradingExamDto> Exams);

public sealed record EssayGradingStudentQuery : PageRequest
{
    /// <summary>PENDING (mặc định): còn câu chưa chấm; GRADED: đã chấm xong; ALL: tất cả.</summary>
    public string? Status { get; init; }

    /// <summary>Tìm theo họ tên hoặc tên đăng nhập.</summary>
    public string? Keyword { get; init; }
}

/// <summary>Các số chỉ tính lượt và câu cần chấm; SubmittedAt là lần nộp gần nhất trong các lượt đó.</summary>
public sealed record EssayGradingStudentDto(
    Guid UserId, string UserName, string FullName, DateTime? SubmittedAt, int AttemptCount, int QuestionCount, int GradedQuestionCount);

/// <summary>Bốn số tổng không đổi theo bộ lọc của danh sách học sinh.</summary>
public sealed record EssayGradingStudentsDto(
    Guid ExamId,
    string Code,
    string Name,
    DateTime? EndAt,
    int EssayQuestionCount,
    int SubmissionCount,
    int PendingCount,
    int GradedCount,
    PagedResult<EssayGradingStudentDto> Students);

public sealed record ManualGradeRequest(decimal Score, string? Comment);

public sealed record ManualGradeResultDto(Guid AttemptId, decimal TotalScore, decimal MaxScore, decimal Percentage, bool? Passed, int PendingManualCount);

public interface IManualGradingService
{
    Task<Result<PagedResult<ManualGradingItemDto>>> ListAsync(Guid examId, ManualGradingQuery query, CancellationToken ct);

    Task<Result<ManualGradeResultDto>> GradeAsync(Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct);

    /// <summary>Các đề đang có bài tự luận đã nộp, đề còn bài chưa chấm xếp trước.</summary>
    Task<EssayGradingOverviewDto> OverviewAsync(EssayGradingExamQuery query, CancellationToken ct);

    /// <summary>Các học sinh có bài tự luận ở một đề, trong phạm vi người xem.</summary>
    Task<Result<EssayGradingStudentsDto>> ListStudentsAsync(Guid examId, EssayGradingStudentQuery query, CancellationToken ct);

    /// <summary>Số bài còn câu tự luận chưa chấm (số đỏ trên menu), bằng PendingCount của tổng quan.</summary>
    Task<int> PendingCountAsync(CancellationToken ct);
}

/// <summary>
/// Chấm tay câu tự luận của phiên bản MANUAL (D-80, docs/02-nghiep-vu.md mục 2.3). Chấm xong một câu thì chấm lại cả lượt thi từ
/// snapshot (D-01) để tổng điểm, số câu đúng và trạng thái đạt luôn nhất quán; điểm chấm tay nằm ở AttemptAnswer.
/// Phiên bản NONE giữ như D-70: không có trong danh sách chấm và không chấm được. Mọi API giới hạn theo <see cref="GradingScope"/> (D-90).
/// </summary>
internal sealed class ManualGradingService(
    IAppDbContext db,
    IAttemptLock attemptLock,
    IGradingService grading,
    IAuditService audit,
    ICurrentUser currentUser,
    IUserAccessService userAccess,
    TimeProvider time,
    MediaLinks mediaLinks,
    AnswerImageLinks imageLinks) : IManualGradingService
{
    private const int MaxCommentLength = 2000;

    public async Task<Result<PagedResult<ManualGradingItemDto>>> ListAsync(Guid examId, ManualGradingQuery query, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var teacherId = await userAccess.GetGradingTeacherAsync(currentUser, ct);
        var items =
            from x in Essays(teacherId)
            join u in db.Users.AsNoTracking() on x.Attempt.UserId equals u.Id
            where x.Attempt.ExamId == examId && x.Answer.IsAnswered
            select new { aq = x.Question, answer = x.Answer, a = x.Attempt, eq = x.Snapshot, u };

        if (query.ExamQuestionId is { } examQuestionId)
        {
            items = items.Where(x => x.eq.Id == examQuestionId);
        }

        if (query.UserId is { } studentId)
        {
            items = items.Where(x => x.a.UserId == studentId);
        }

        items = query.Status?.ToUpperInvariant() switch
        {
            "GRADED" => items.Where(x => x.answer.ManualScore != null),
            "ALL" => items,
            _ => items.Where(x => x.answer.ManualScore == null),
        };

        var total = await items.CountAsync(ct);
        var page = await items
            .OrderBy(x => x.a.SubmittedAt).ThenBy(x => x.a.Id).ThenBy(x => x.aq.QuestionOrder)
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
                x.answer.AnswerText,
                x.answer.ManualScore,
                x.answer.ManualComment,
                x.answer.ManualGradedAt,
                null,
                x.eq.TheoryBasis))
            .ToListAsync(ct);
        var images = await imageLinks.LoadAsync(db, page.ConvertAll(i => i.AttemptQuestionId), ct);
        var withMedia = page.ConvertAll(i => i with
        {
            Media = mediaLinks.For(i.Content, i.Explanation, i.TheoryBasis),
            Images = images[i.AttemptQuestionId].ToList(),
        });
        return new PagedResult<ManualGradingItemDto>(withMedia, query.Page, query.PageSize, total);
    }

    private sealed class EssayRow
    {
        public required AttemptQuestion Question { get; init; }
        public required AttemptAnswer Answer { get; init; }
        public required ExamAttempt Attempt { get; init; }
        public required ExamQuestion Snapshot { get; init; }
    }

    /// <summary>
    /// Câu tự luận chưa hủy trong các lượt đã nộp của phiên bản MANUAL, thuộc phạm vi chấm của <paramref name="teacherId"/>.
    /// Câu có trả lời (<c>IsAnswered</c>) là câu cần chấm; câu bỏ trống được 0 điểm, không chờ chấm.
    /// Nối thẳng bảng câu trả lời (mỗi câu luôn có một dòng) thay cho <c>Question.Answer</c>: điều hướng nằm trong hàm gộp
    /// thì EF sinh truy vấn con cho từng lượt thi, chậm gấp nhiều lần.
    /// </summary>
    private IQueryable<EssayRow> Essays(Guid? teacherId) =>
        from a in db.ExamAttempts.AsNoTracking().InGradingScope(db, teacherId)
        join aq in db.AttemptQuestions.AsNoTracking() on a.Id equals aq.AttemptId
        join answer in db.AttemptAnswers.AsNoTracking() on aq.Id equals answer.AttemptQuestionId
        join v in db.ExamVersions.AsNoTracking() on a.ExamVersionId equals v.Id
        join eq in db.ExamQuestions.AsNoTracking() on aq.ExamQuestionId equals eq.Id
        where (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted)
            && v.EssayGradingMode == EssayGradingMode.Manual
            && eq.QuestionType == QuestionType.Essay
            && !eq.IsVoided
        select new EssayRow { Question = aq, Answer = answer, Attempt = a, Snapshot = eq };

    private sealed class EssaySubmission
    {
        public Guid ExamId { get; init; }
        public Guid UserId { get; init; }
        public DateTime? SubmittedAt { get; init; }
        public int AttemptCount { get; init; }

        /// <summary>Số câu tự luận trong bài, kể cả câu bỏ trống (nhiều lượt thì lấy lượt nhiều câu nhất).</summary>
        public int EssayCount { get; init; }

        /// <summary>Số câu cần chấm của mọi lượt.</summary>
        public int AnsweredCount { get; init; }

        public int PendingCount { get; init; }
    }

    /// <summary>Mỗi dòng là một bài (một học sinh ở một đề), gộp mọi lượt có câu cần chấm.</summary>
    private static IQueryable<EssaySubmission> Submissions(IQueryable<EssayRow> essays) =>
        essays
            .GroupBy(x => new { x.Attempt.ExamId, x.Attempt.UserId, x.Attempt.Id, x.Attempt.SubmittedAt })
            .Select(g => new
            {
                g.Key.ExamId,
                g.Key.UserId,
                g.Key.SubmittedAt,
                Essays = g.Count(),
                Answered = g.Count(x => x.Answer.IsAnswered),
                Pending = g.Count(x => x.Answer.IsAnswered && x.Answer.ManualScore == null),
            })
            .Where(a => a.Answered > 0)
            .GroupBy(a => new { a.ExamId, a.UserId })
            .Select(g => new EssaySubmission
            {
                ExamId = g.Key.ExamId,
                UserId = g.Key.UserId,
                SubmittedAt = g.Max(a => a.SubmittedAt),
                AttemptCount = g.Count(),
                EssayCount = g.Max(a => a.Essays),
                AnsweredCount = g.Sum(a => a.Answered),
                PendingCount = g.Sum(a => a.Pending),
            });

    public async Task<int> PendingCountAsync(CancellationToken ct)
    {
        // Menu hỏi số này liên tục: bài chờ chấm là bài còn ít nhất một câu cần chấm chưa có điểm, không cần gộp cả bài
        var teacherId = await userAccess.GetGradingTeacherAsync(currentUser, ct);
        return await Essays(teacherId)
            .Where(x => x.Answer.IsAnswered && x.Answer.ManualScore == null)
            .Select(x => new { x.Attempt.ExamId, x.Attempt.UserId })
            .Distinct()
            .CountAsync(ct);
    }

    public async Task<EssayGradingOverviewDto> OverviewAsync(EssayGradingExamQuery query, CancellationToken ct)
    {
        var teacherId = await userAccess.GetGradingTeacherAsync(currentUser, ct);
        var perExam = Submissions(Essays(teacherId))
            .GroupBy(s => s.ExamId)
            .Select(g => new
            {
                ExamId = g.Key,
                Submissions = g.Count(),
                Graded = g.Count(s => s.PendingCount == 0),
                EssayCount = g.Max(s => s.EssayCount),
            });
        var totals = await perExam.GroupBy(_ => 1)
            .Select(g => new { Exams = g.Count(), Submissions = g.Sum(x => x.Submissions), Graded = g.Sum(x => x.Graded) })
            .SingleOrDefaultAsync(ct);

        var exams = db.Exams.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            exams = exams.Where(e => EF.Functions.ILike(e.Code, kw) || EF.Functions.ILike(e.Name, kw));
        }

        var rows = perExam.Join(exams, s => s.ExamId, e => e.Id, (s, e) => new { s, e });
        var total = await rows.CountAsync(ct);
        var page = await rows
            .OrderByDescending(x => x.s.Graded < x.s.Submissions)
            .ThenBy(x => EF.Functions.Collate(x.e.Name, VietnameseText.Collation))
            .ThenBy(x => x.e.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(x => new EssayGradingExamDto(x.e.Id, x.e.Code, x.e.Name, x.e.EndAt, x.s.Submissions, x.s.EssayCount, x.s.Graded))
            .ToListAsync(ct);
        var (submissions, graded) = (totals?.Submissions ?? 0, totals?.Graded ?? 0);
        return new EssayGradingOverviewDto(
            totals?.Exams ?? 0, submissions, submissions - graded, graded, SeesAllClasses: teacherId is null,
            new PagedResult<EssayGradingExamDto>(page, query.Page, query.PageSize, total));
    }

    public async Task<Result<EssayGradingStudentsDto>> ListStudentsAsync(Guid examId, EssayGradingStudentQuery query, CancellationToken ct)
    {
        var teacherId = await userAccess.GetGradingTeacherAsync(currentUser, ct);
        var exam = await db.Exams.AsNoTracking().Where(e => e.Id == examId)
            .Select(e => new { e.Code, e.Name, e.EndAt }).SingleOrDefaultAsync(ct);
        var submissions = Submissions(Essays(teacherId).Where(x => x.Attempt.ExamId == examId));
        var totals = await submissions.GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Graded = g.Count(s => s.PendingCount == 0), EssayCount = g.Max(s => s.EssayCount) })
            .SingleOrDefaultAsync(ct);

        // Người bị giới hạn theo lớp không phân biệt được đề không tồn tại với đề không có bài của lớp mình
        if (exam is null || (totals is null && teacherId is not null))
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        submissions = query.Status?.ToUpperInvariant() switch
        {
            "GRADED" => submissions.Where(s => s.PendingCount == 0),
            "ALL" => submissions,
            _ => submissions.Where(s => s.PendingCount > 0),
        };
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            users = users.Where(u => EF.Functions.ILike(u.FullName, kw) || EF.Functions.ILike(u.UserName, kw));
        }

        var rows = submissions.Join(users, s => s.UserId, u => u.Id, (s, u) => new { s, u });
        var total = await rows.CountAsync(ct);
        var page = await rows
            .OrderByDescending(x => x.s.PendingCount > 0).ThenBy(x => x.s.SubmittedAt).ThenBy(x => x.u.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(x => new EssayGradingStudentDto(
                x.u.Id, x.u.UserName, x.u.FullName, x.s.SubmittedAt, x.s.AttemptCount, x.s.AnsweredCount, x.s.AnsweredCount - x.s.PendingCount))
            .ToListAsync(ct);
        var (count, graded) = (totals?.Count ?? 0, totals?.Graded ?? 0);
        return new EssayGradingStudentsDto(
            examId, exam.Code, exam.Name, exam.EndAt, totals?.EssayCount ?? 0, count, count - graded, graded,
            new PagedResult<EssayGradingStudentDto>(page, query.Page, query.PageSize, total));
    }

    public async Task<Result<ManualGradeResultDto>> GradeAsync(
        Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct)
    {
        var teacherId = await userAccess.GetGradingTeacherAsync(currentUser, ct);
        return await db.InTransactionAsync<Result<ManualGradeResultDto>>(
            async () =>
            {
                // Khóa lượt thi như lưu đáp án / nộp bài / chấm lại (D-21)
                await attemptLock.LockAsync(attemptId, ct);
                var attempt = await db.ExamAttempts
                    .InGradingScope(db, teacherId)
                    .Include(a => a.Questions).ThenInclude(q => q.Answer).ThenInclude(a => a.SelectedOptions)
                    .SingleOrDefaultAsync(a => a.Id == attemptId, ct);
                var question = attempt?.Questions.FirstOrDefault(q => q.Id == attemptQuestionId);
                if (attempt is null || question is null)
                {
                    return Error.NotFound(ErrorCodes.AttemptNotFound, "Không tìm thấy câu trả lời.");
                }

                if (request.Comment is { Length: > MaxCommentLength })
                {
                    return Error.Validation("COMMENT_TOO_LONG", $"Nhận xét tối đa {MaxCommentLength} ký tự.", "comment");
                }

                if (!attempt.IsFinished)
                {
                    return Error.Business(ErrorCodes.ResultNotAvailable, "Chỉ chấm tay lượt thi đã nộp và không bị hủy.");
                }

                var snapshot = await db.ExamQuestions.AsNoTracking().SingleAsync(q => q.Id == question.ExamQuestionId, ct);
                if (snapshot.QuestionType != QuestionType.Essay)
                {
                    return Error.Business(ErrorCodes.NotEssayQuestion, "Chỉ chấm tay câu tự luận.");
                }

                var mode = await db.ExamVersions.Where(v => v.Id == attempt.ExamVersionId).Select(v => v.EssayGradingMode).SingleAsync(ct);
                if (mode != EssayGradingMode.Manual)
                {
                    return Error.Business(ErrorCodes.EssayNotGraded, "Câu tự luận của đề này không tính điểm nên không cần chấm (D-70).");
                }

                if (snapshot.IsVoided)
                {
                    return Error.Business(ErrorCodes.EssayNotGraded, "Câu đã hủy, mọi học viên được trọn điểm nên không cần chấm.");
                }

                if (!question.Answer.IsAnswered)
                {
                    return Error.Business(ErrorCodes.AnswerEmpty, "Học viên bỏ trống câu này (0 điểm), không cần chấm.");
                }

                var result = await db.ExamResults.SingleAsync(r => r.AttemptId == attemptId, ct);
                var old = new { question.Answer.ManualScore, question.Answer.ManualComment, result.TotalScore };
                var now = time.GetUtcNow().UtcDateTime;
                question.Answer.GradeManually(request.Score, snapshot.Score, request.Comment, currentUser.RequiredUserId, now);

                var score = await grading.GradeAsync(attempt, ct);
                result.ApplyManualGrading(score, now);
                audit.Write(
                    AuditActions.AnswerManuallyGraded,
                    "AttemptAnswer",
                    question.Answer.Id,
                    old,
                    new { question.Answer.ManualScore, question.Answer.ManualComment, result.TotalScore, AttemptId = attemptId });
                await db.SaveChangesAsync(ct);
                return new ManualGradeResultDto(
                    attempt.Id, result.TotalScore, result.MaxScore, result.Percentage, result.Passed, result.PendingManualCount);
            },
            ct);
    }
}
