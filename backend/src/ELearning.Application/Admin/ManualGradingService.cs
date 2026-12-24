using System.Globalization;
using ELearning.Application.AnswerImages;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.EssayPackages;
using ELearning.Application.Grading;
using ELearning.Application.Media;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Grading;
using ELearning.Domain.Results;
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
    IReadOnlyList<AnswerImageDto>? Images = null,
    IReadOnlyList<AnswerImageDto>? GradedImages = null);

/// <summary>
/// Trang Chấm tự luận (D-90, D-92). Đơn vị đếm là bài = một học sinh ở một đề, dù nộp mấy lượt: bài đã chấm khi mọi câu tự luận có trả lời
/// ở mọi lượt đã có điểm. Học sinh bỏ trống hết tự luận không được tính.
/// </summary>
public sealed record EssayGradingExamQuery : PageRequest
{
    /// <summary>Tìm theo mã hoặc tên đề.</summary>
    public string? Keyword { get; init; }
}

public sealed record EssayGradingExamDto(
    Guid ExamId, string Code, string Name, DateTime? EndAt, int SubmissionCount, int EssayQuestionCount, int GradedCount);

/// <param name="SeesAllClasses">Luôn true từ D-92; giữ lại cho trình duyệt còn bản giao diện cũ.</param>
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

/// <param name="Autosave">
/// Màn chấm tự lưu (D-96): điểm và nhận xét không đổi thì không ghi gì; giờ chấm khác <paramref name="ExpectedGradedAt"/> thì trả GRADE_CHANGED.
/// </param>
/// <param name="ExpectedGradedAt">Giờ chấm đang thấy trên màn hình; trống nghĩa là chưa chấm. Chỉ xét khi tự lưu.</param>
public sealed record ManualGradeRequest(decimal Score, string? Comment, bool Autosave = false, DateTimeOffset? ExpectedGradedAt = null);

/// <param name="Page">Trang của ảnh gốc, từ 1.</param>
public sealed record GradedImageUpload(int Page, Stream Content);

/// <summary>Điểm, nhận xét và ảnh đã chữa của một bài nạp từ file (D-95).</summary>
/// <param name="Score">Nhận dấu "," hoặc "."; đọc không theo culture của máy chủ.</param>
/// <param name="ExpectedGradedAt">Giờ chấm thấy lúc xem trước; trống nghĩa là lúc đó chưa chấm.</param>
public sealed record ManualGradeWithImagesRequest(
    string? Score, string? Comment, string? ExpectedGradedAt, IReadOnlyList<GradedImageUpload> Images);

/// <param name="ManualGradedAt">Giờ chấm của câu vừa ghi, đúng như danh sách câu trả về; lần tự lưu sau gửi lại làm <c>ExpectedGradedAt</c>.</param>
public sealed record ManualGradeResultDto(
    Guid AttemptId, decimal TotalScore, decimal MaxScore, decimal Percentage, bool? Passed, int PendingManualCount, DateTime? ManualGradedAt);

public interface IManualGradingService
{
    Task<Result<PagedResult<ManualGradingItemDto>>> ListAsync(Guid examId, ManualGradingQuery query, CancellationToken ct);

    Task<Result<ManualGradeResultDto>> GradeAsync(Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct);

    /// <summary>
    /// Ghi điểm, nhận xét và ảnh đã chữa trong một transaction (D-95). Bài đã được chấm lại sau lúc xem trước thì trả GRADE_CHANGED, không ghi gì.
    /// Có ảnh thì thay cả bộ ảnh chữa đang dùng; không có ảnh hoặc nhận xét thì giữ cái đang có.
    /// </summary>
    Task<Result<ManualGradeResultDto>> GradeWithImagesAsync(
        Guid attemptId, Guid attemptQuestionId, ManualGradeWithImagesRequest request, CancellationToken ct);

    /// <summary>Các đề đang có bài tự luận đã nộp, đề còn bài chưa chấm xếp trước.</summary>
    Task<EssayGradingOverviewDto> OverviewAsync(EssayGradingExamQuery query, CancellationToken ct);

    /// <summary>Các học sinh có bài tự luận ở một đề.</summary>
    Task<Result<EssayGradingStudentsDto>> ListStudentsAsync(Guid examId, EssayGradingStudentQuery query, CancellationToken ct);

    /// <summary>Số bài còn câu tự luận chưa chấm (số đỏ trên menu), bằng PendingCount của tổng quan.</summary>
    Task<int> PendingCountAsync(CancellationToken ct);
}

/// <summary>
/// Chấm tay câu tự luận của phiên bản MANUAL (D-80, docs/02-nghiep-vu.md mục 2.3). Chấm xong một câu thì chấm lại cả lượt thi từ
/// snapshot (D-01) để tổng điểm, số câu đúng và trạng thái đạt luôn nhất quán; điểm chấm tay nằm ở AttemptAnswer.
/// Phiên bản NONE giữ như D-70: không có trong danh sách chấm và không chấm được. Ai có <c>Attempt.Grade</c> đều chấm được bài của mọi học sinh, không theo lớp (D-92).
/// </summary>
internal sealed class ManualGradingService(
    IAppDbContext db,
    IAttemptLock attemptLock,
    IGradingService grading,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    MediaLinks mediaLinks,
    AnswerImageLinks imageLinks,
    IAnswerImageStore imageStore) : IManualGradingService
{
    private const int MaxCommentLength = 2000;

    private static readonly Error AnswerNotFound = Error.NotFound(ErrorCodes.AttemptNotFound, "Không tìm thấy câu trả lời.");

    /// <summary>Phần chỉ có khi nạp từ file: giờ chấm đã thấy lúc xem trước và ảnh (file đã ghi ra đĩa).</summary>
    private sealed record ImportedGrade(DateTime? ExpectedGradedAt, IReadOnlyList<(int Page, AnswerImageFile File)> Images);

    public async Task<Result<PagedResult<ManualGradingItemDto>>> ListAsync(Guid examId, ManualGradingQuery query, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var items =
            from x in GradableEssays.Query(db)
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
        var ids = page.ConvertAll(i => i.AttemptQuestionId);
        var images = await imageLinks.LoadAsync(db, ids, ct);
        var gradedImages = await imageLinks.LoadGradedAsync(db, ids, ct);
        var withMedia = page.ConvertAll(i => i with
        {
            Media = mediaLinks.For(i.Content, i.Explanation, i.TheoryBasis),
            Images = images[i.AttemptQuestionId].ToList(),
            GradedImages = gradedImages[i.AttemptQuestionId].ToList(),
        });
        return new PagedResult<ManualGradingItemDto>(withMedia, query.Page, query.PageSize, total);
    }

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
    private static IQueryable<EssaySubmission> Submissions(IQueryable<GradableEssay> essays) =>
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
        return await GradableEssays.Query(db)
            .Where(x => x.Answer.IsAnswered && x.Answer.ManualScore == null)
            .Select(x => new { x.Attempt.ExamId, x.Attempt.UserId })
            .Distinct()
            .CountAsync(ct);
    }

    public async Task<EssayGradingOverviewDto> OverviewAsync(EssayGradingExamQuery query, CancellationToken ct)
    {
        var perExam = Submissions(GradableEssays.Query(db))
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
            totals?.Exams ?? 0, submissions, submissions - graded, graded, SeesAllClasses: true,
            new PagedResult<EssayGradingExamDto>(page, query.Page, query.PageSize, total));
    }

    public async Task<Result<EssayGradingStudentsDto>> ListStudentsAsync(Guid examId, EssayGradingStudentQuery query, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().Where(e => e.Id == examId)
            .Select(e => new { e.Code, e.Name, e.EndAt }).SingleOrDefaultAsync(ct);
        if (exam is null)
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var submissions = Submissions(GradableEssays.Query(db).Where(x => x.Attempt.ExamId == examId));
        var totals = await submissions.GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Graded = g.Count(s => s.PendingCount == 0), EssayCount = g.Max(s => s.EssayCount) })
            .SingleOrDefaultAsync(ct);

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

    public Task<Result<ManualGradeResultDto>> GradeAsync(
        Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct) =>
        GradeAsync(attemptId, attemptQuestionId, request, import: null, ct);

    public async Task<Result<ManualGradeResultDto>> GradeWithImagesAsync(
        Guid attemptId, Guid attemptQuestionId, ManualGradeWithImagesRequest request, CancellationToken ct)
    {
        // Kiểm tra trước khi đọc / ghi file; mọi điều kiện được kiểm tra lại khi đã khóa lượt thi
        if (!await db.AttemptQuestions.AnyAsync(q => q.Id == attemptQuestionId && q.AttemptId == attemptId, ct))
        {
            return AnswerNotFound;
        }

        if (!NumericAnswerParser.TryParse(request.Score, out var score))
        {
            return Error.Validation(ErrorCodes.InvalidNumberFormat, "Điểm không hợp lệ. Ví dụ hợp lệ: 1,25 hoặc 1.25", "score");
        }

        DateTime? expectedGradedAt = null;
        if (!string.IsNullOrWhiteSpace(request.ExpectedGradedAt))
        {
            if (!DateTimeOffset.TryParse(
                request.ExpectedGradedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                return Error.Validation(ErrorCodes.ValidationFailed, "Giờ chấm lúc xem trước không hợp lệ.", "expectedGradedAt");
            }

            expectedGradedAt = parsed.UtcDateTime;
        }

        var files = await ReadImagesAsync(request.Images, ct);
        if (files.IsFailure)
        {
            return Result<ManualGradeResultDto>.Failure(files.Errors);
        }

        // Ghi file trước, lưu DB sau, không lưu được thì xóa file (docs/10-bay-ky-thuat.md mục 19d)
        var saved = false;
        try
        {
            foreach (var (_, file) in files.Value)
            {
                await imageStore.SaveAsync(file.StorageKey, file.Content, ct);
            }

            var result = await GradeAsync(
                attemptId, attemptQuestionId, new ManualGradeRequest(score, request.Comment), new ImportedGrade(expectedGradedAt, files.Value), ct);
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            if (!saved)
            {
                foreach (var (_, file) in files.Value)
                {
                    imageStore.Delete(file.StorageKey);
                }
            }
        }
    }

    private static async Task<Result<List<(int Page, AnswerImageFile File)>>> ReadImagesAsync(
        IReadOnlyList<GradedImageUpload> images, CancellationToken ct)
    {
        if (images.Count > AttemptAnswerImage.MaxPerAnswer)
        {
            return Error.Validation(ErrorCodes.TooManyAnswerImages, $"Mỗi bài tối đa {AttemptAnswerImage.MaxPerAnswer} ảnh đã chữa.", "images");
        }

        if (images.Any(i => !AttemptAnswerGradedImage.IsValidPage(i.Page)) || images.DistinctBy(i => i.Page).Count() != images.Count)
        {
            return Error.Validation(
                ErrorCodes.ValidationFailed, $"Số trang phải từ 1 đến {AttemptAnswerImage.MaxPerAnswer} và không trùng nhau.", "pages");
        }

        var files = new List<(int Page, AnswerImageFile File)>(images.Count);
        long total = 0;
        foreach (var image in images)
        {
            var file = await AnswerImageFile.ReadAsync(image.Content, "images", ct);
            if (file.IsFailure)
            {
                return Result<List<(int Page, AnswerImageFile File)>>.Failure(file.Errors);
            }

            total += file.Value.Content.Length;
            if (total > AttemptAnswerGradedImage.MaxTotalBytes)
            {
                return Error.Validation(
                    ErrorCodes.MediaTooLarge, $"Tổng ảnh đã chữa của một bài tối đa {AttemptAnswerGradedImage.MaxTotalBytes / 1024 / 1024} MB.", "images");
            }

            files.Add((image.Page, file.Value));
        }

        return files;
    }

    /// <summary>Thay cả bộ ảnh chữa đang dùng; ảnh cũ chỉ bị ẩn (D-16).</summary>
    private async Task ReplaceGradedImagesAsync(
        Guid answerId, IReadOnlyList<(int Page, AnswerImageFile File)> images, DateTime now, CancellationToken ct)
    {
        var current = await db.AttemptAnswerGradedImages.Where(i => i.AttemptAnswerId == answerId && i.ReplacedAt == null).ToListAsync(ct);
        if (current.Count > 0)
        {
            current.ForEach(i => i.Replace(now));
            // Ghi ngay: chỉ mục duy nhất theo trang được kiểm ở từng dòng, ảnh cũ phải nhường chỗ trước khi thêm ảnh mới
            await db.SaveChangesAsync(ct);
        }

        foreach (var (page, file) in images)
        {
            db.AttemptAnswerGradedImages.Add(new AttemptAnswerGradedImage(
                answerId, page, file.StorageKey, file.ContentType, file.Content.Length, currentUser.RequiredUserId, now));
        }
    }

    private async Task<Result<ManualGradeResultDto>> GradeAsync(
        Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, ImportedGrade? import, CancellationToken ct)
    {
        return await db.InTransactionAsync<Result<ManualGradeResultDto>>(
            async () =>
            {
                // Khối này có thể chạy lại khi mất kết nối: bỏ mọi thay đổi của lần trước
                db.ChangeTracker.Clear();
                // Khóa lượt thi như lưu đáp án / nộp bài / chấm lại (D-21)
                await attemptLock.LockAsync(attemptId, ct);
                var attempt = await db.ExamAttempts
                    .Include(a => a.Questions).ThenInclude(q => q.Answer).ThenInclude(a => a.SelectedOptions)
                    .SingleOrDefaultAsync(a => a.Id == attemptId, ct);
                var question = attempt?.Questions.FirstOrDefault(q => q.Id == attemptQuestionId);
                if (attempt is null || question is null)
                {
                    return AnswerNotFound;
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

                if (import is not null && question.Answer.ManualGradedAt != import.ExpectedGradedAt)
                {
                    return Error.Conflict(ErrorCodes.GradeChanged, "Bài này vừa được chấm sau lúc xem trước. Hãy nạp lại file để xem điểm hiện tại.");
                }

                var result = await db.ExamResults.SingleAsync(r => r.AttemptId == attemptId, ct);
                if (request.Autosave)
                {
                    // Trùng với điểm đang có (gồm gửi lại sau khi mất phản hồi): xong, không thêm dòng audit. Xét trước giờ chấm
                    if (question.Answer.HasManualGrade(request.Score, request.Comment))
                    {
                        return ToDto(attempt.Id, result, question.Answer);
                    }

                    if (question.Answer.ManualGradedAt != request.ExpectedGradedAt?.UtcDateTime)
                    {
                        return Error.Conflict(ErrorCodes.GradeChanged, "Câu này vừa có điểm mới từ nơi khác nên chưa lưu điểm của bạn.");
                    }
                }

                var old = new { question.Answer.ManualScore, question.Answer.ManualComment, result.TotalScore };
                var now = time.GetUtcNow().UtcDateTime;
                // PostgreSQL chỉ giữ tới micro giây: bỏ phần lẻ để giờ trả về khớp giờ đọc lại từ CSDL
                now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
                // Nạp từ file mà thiếu nhận xét thì giữ nhận xét đang có, như ảnh đã chữa; chấm tay để trống là xóa nhận xét
                var comment = import is not null && string.IsNullOrWhiteSpace(request.Comment) ? question.Answer.ManualComment : request.Comment;
                // Tự lưu mà chỉ sửa nhận xét thì tổng điểm không đổi: khỏi nạp đáp án và ghi lại mọi câu của lượt thi
                var regrade = !request.Autosave || question.Answer.ManualScore != request.Score;
                question.Answer.GradeManually(request.Score, snapshot.Score, comment, currentUser.RequiredUserId, now);

                if (import is { Images.Count: > 0 })
                {
                    await ReplaceGradedImagesAsync(question.Answer.Id, import.Images, now, ct);
                }

                if (regrade)
                {
                    result.ApplyManualGrading(await grading.GradeAsync(attempt, ct), now);
                }

                audit.Write(
                    AuditActions.AnswerManuallyGraded,
                    "AttemptAnswer",
                    question.Answer.Id,
                    old,
                    import is null
                        ? new { question.Answer.ManualScore, question.Answer.ManualComment, result.TotalScore, AttemptId = attemptId }
                        : new
                        {
                            question.Answer.ManualScore,
                            question.Answer.ManualComment,
                            result.TotalScore,
                            AttemptId = attemptId,
                            Source = "IMPORT",
                            ImageCount = import.Images.Count,
                        });
                await db.SaveChangesAsync(ct);
                return ToDto(attempt.Id, result, question.Answer);
            },
            ct);
    }

    private static ManualGradeResultDto ToDto(Guid attemptId, ExamResult result, AttemptAnswer answer) =>
        new(attemptId, result.TotalScore, result.MaxScore, result.Percentage, result.Passed, result.PendingManualCount, answer.ManualGradedAt);
}
