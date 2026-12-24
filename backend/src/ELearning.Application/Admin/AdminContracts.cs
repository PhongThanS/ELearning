using ELearning.Application.AnswerImages;
using ELearning.Domain.Enums;
using ELearning.Shared.Paging;
using FluentValidation;

namespace ELearning.Application.Admin;

public sealed record AdminAttemptListQuery : PageRequest
{
    public AttemptStatus? Status { get; init; }

    public Guid? UserId { get; init; }

    public string? Keyword { get; init; }
}

public sealed record AdminAttemptListItemDto(
    Guid AttemptId,
    Guid UserId,
    string UserName,
    string FullName,
    int AttemptNumber,
    int VersionNumber,
    AttemptStatus Status,
    SubmitReason? SubmitReason,
    DateTime StartedAt,
    DateTime ExpiredAt,
    DateTime? SubmittedAt,
    int TimeExtensionMinutes,
    decimal? TotalScore,
    decimal? MaxScore,
    decimal? Percentage,
    bool? Passed,
    int EventCount,
    int PendingManualCount = 0,
    SubmissionEmailStatus? EmailStatus = null,
    string? EmailErrorCode = null);

public sealed record AdminOptionDto(string OptionCode, string Content, bool IsCorrect);

/// <summary><c>Order</c>: thứ tự trong lượt thi (có thể đã xáo); <c>QuestionOrder</c>: thứ tự gốc của câu trong phiên bản đề.</summary>
public sealed record AdminAnswerDto(
    Guid AttemptQuestionId,
    int Order,
    string Content,
    QuestionType Type,
    AnswerDataType? AnswerDataType,
    decimal MaxScore,
    IReadOnlyList<string> SelectedOptions,
    string? AnswerText,
    bool IsAnswered,
    bool IsMarkedForReview,
    DateTime? AnsweredAt,
    int SaveCount,
    IReadOnlyList<string> CorrectOptions,
    IReadOnlyList<string> AcceptedAnswers,
    decimal? CorrectAnswerNumber,
    bool? IsCorrect,
    decimal? Score,
    bool IsVoided,
    IReadOnlyList<AdminOptionDto>? Options = null,
    string? Explanation = null,
    string? TheoryBasis = null,
    int? TimeSpentSeconds = null,
    int? SlowThresholdSeconds = null,
    int QuestionOrder = 0,
    IReadOnlyList<AnswerImageDto>? Images = null,
    decimal? ManualScore = null,
    string? ManualComment = null,
    IReadOnlyList<AnswerImageDto>? GradedImages = null);

public sealed record AdminEventDto(AttemptEventType Type, DateTime? ClientTime, DateTime ServerTime, string? IpAddress, string? Detail);

public sealed record AdminAttemptDetailDto(
    Guid AttemptId,
    Guid ExamId,
    string ExamCode,
    string ExamName,
    Guid ExamVersionId,
    int VersionNumber,
    Guid UserId,
    string UserName,
    string FullName,
    int AttemptNumber,
    AttemptStatus Status,
    SubmitReason? SubmitReason,
    DateTime StartedAt,
    DateTime ExpiredAt,
    DateTime? SubmittedAt,
    int TimeExtensionMinutes,
    DateTime? CancelledAt,
    string? CancelReason,
    string? StartedIp,
    string? StartedUserAgent,
    string? SubmittedIp,
    decimal? TotalScore,
    decimal? MaxScore,
    decimal? Percentage,
    int? CorrectCount,
    bool? Passed,
    int? GradingRevision,
    IReadOnlyList<AdminAnswerDto> Answers,
    IReadOnlyList<AdminEventDto> Events,
    IReadOnlyDictionary<string, string>? Media = null);

public sealed record ExtendAttemptRequest(int Minutes, string Reason);

public sealed record AdminReasonRequest(string Reason);

public sealed record AdminResultQuery : PageRequest
{
    /// <summary>true: chỉ điểm chính thức của mỗi học viên theo RetakeScoringPolicy (D-08).</summary>
    public bool Official { get; init; }

    public string? Keyword { get; init; }
}

public sealed record AdminResultRowDto(
    Guid AttemptId,
    Guid UserId,
    string UserName,
    string FullName,
    string Email,
    int AttemptNumber,
    AttemptStatus Status,
    DateTime StartedAt,
    DateTime SubmittedAt,
    int DurationSeconds,
    decimal TotalScore,
    decimal MaxScore,
    decimal Percentage,
    int CorrectCount,
    int TotalQuestion,
    bool? Passed,
    bool IsOfficial,
    int PendingManualCount = 0);

/// <summary>Bảng học sinh × câu (D-76). <c>SortBy</c>: <c>totalScore</c> (mặc định, cao trước) hoặc <c>userName</c>.</summary>
public sealed record ResultMatrixQuery : PageRequest
{
    /// <summary>Phiên bản đề; trống = phiên bản đang publish.</summary>
    public Guid? VersionId { get; init; }
}

/// <summary>Kết quả một câu của một lượt thi, đọc từ dữ liệu đã chấm trên snapshot.</summary>
public enum ResultCellState
{
    Correct = 1,
    Wrong = 2,
    Blank = 3,

    /// <summary>
    /// Câu tự luận không tính đúng sai: đề không chấm tay (D-70), hoặc đề chấm tay (D-80) mà câu đang chờ chấm / được một phần điểm.
    /// </summary>
    Essay = 4,
}

public sealed record ResultMatrixVersionDto(Guid VersionId, int VersionNumber, int ResultCount);

/// <summary>
/// Một cột (câu gốc của phiên bản) kèm tổng tính trên mọi lượt chính thức, không chỉ trang đang xem.
/// <c>AttemptCount</c>: số lượt có câu này (đề rút ngẫu nhiên có thể ít hơn tổng số lượt); <c>CorrectCount</c> null với câu tự luận
/// của đề không chấm tay; đề chấm tay thì là số bài được trọn điểm.
/// </summary>
public sealed record ResultMatrixQuestionDto(
    Guid ExamQuestionId,
    int Order,
    QuestionType Type,
    bool IsVoided,
    string ContentPreview,
    int AttemptCount,
    int? CorrectCount,
    int? AverageTimeSeconds);

/// <summary><c>Score</c>: điểm chấm tay của câu tự luận (D-80); null khi chờ chấm và với loại câu khác.</summary>
public sealed record ResultMatrixCellDto(ResultCellState State, int? TimeSpentSeconds, decimal? Score = null);

/// <summary>Một lượt chính thức (D-08). <c>Cells</c> cùng thứ tự với <c>Questions</c>; null = lượt này không có câu đó.</summary>
public sealed record ResultMatrixRowDto(
    Guid AttemptId,
    Guid UserId,
    string UserName,
    string FullName,
    int AttemptNumber,
    DateTime SubmittedAt,
    int DurationSeconds,
    decimal TotalScore,
    decimal MaxScore,
    IReadOnlyList<ResultMatrixCellDto?> Cells);

public sealed record ResultMatrixDto(
    Guid VersionId,
    int VersionNumber,
    IReadOnlyList<ResultMatrixVersionDto> Versions,
    IReadOnlyList<ResultMatrixQuestionDto> Questions,
    PagedResult<ResultMatrixRowDto> Rows);

public sealed record ExportFile(string FileName, string ContentType, byte[] Content);

public sealed record CorrectAnswerKeyRequest(
    IReadOnlyList<string>? CorrectOptionCodes,
    IReadOnlyList<string>? AcceptedAnswers,
    decimal? CorrectAnswerNumber,
    decimal? NumericTolerance,
    string Reason);

public sealed record RegradeSummaryDto(Guid CorrectionId, int AffectedAttempts, int ChangedResults);

public sealed record AnswerKeyCorrectionDto(
    Guid Id,
    Guid ExamQuestionId,
    int VersionNumber,
    int QuestionOrder,
    AnswerKeyCorrectionType CorrectionType,
    string OldKeyJson,
    string NewKeyJson,
    string Reason,
    int AffectedAttemptCount,
    Guid CorrectedBy,
    string CorrectedByName,
    DateTime CorrectedAt);

public sealed record DashboardDto(
    int TotalUsers,
    int TotalStudents,
    int TotalExams,
    int OpenExams,
    int AttemptsToday,
    int InProgressAttempts,
    decimal? AveragePercentage30Days,
    decimal? PassRate30Days,
    IReadOnlyList<UpcomingExamDto> UpcomingExams);

public sealed record UpcomingExamDto(Guid ExamId, string Code, string Name, DateTime? StartAt, DateTime? EndAt, int InProgressAttempts);

public sealed record OptionStatDto(string OptionCode, int SelectedCount);

public sealed record QuestionStatDto(
    Guid ExamQuestionId,
    int Order,
    string ContentPreview,
    QuestionType Type,
    int AttemptCount,
    int AnsweredCount,
    int CorrectCount,
    int WrongCount,
    int BlankCount,
    decimal? CorrectRate,
    decimal? AverageScore,
    decimal MaxScore,
    bool IsVoided,
    IReadOnlyList<OptionStatDto> OptionDistribution);

public sealed record AuditLogQuery : PageRequest
{
    public Guid? UserId { get; init; }

    public string? Action { get; init; }

    public string? EntityName { get; init; }

    public Guid? EntityId { get; init; }

    public DateTime? From { get; init; }

    public DateTime? To { get; init; }
}

public sealed record AuditLogDto(
    long Id,
    DateTime CreatedAt,
    Guid? UserId,
    string? UserName,
    string Action,
    string? EntityName,
    Guid? EntityId,
    string? OldValue,
    string? NewValue,
    string? Reason,
    string? IpAddress,
    string? TraceId);

/// <summary>Truy vấn báo cáo nặng bằng Dapper (docs/03-kien-truc.md mục 3.4).</summary>
public interface IReportQuery
{
    Task<DashboardDto> GetDashboardAsync(DateTime todayStartUtc, DateTime todayEndUtc, DateTime nowUtc, CancellationToken ct);

    Task<IReadOnlyList<QuestionStatDto>> GetQuestionStatisticsAsync(Guid versionId, CancellationToken ct);
}

/// <summary>Xuất kết quả ra Excel (ClosedXML).</summary>
public interface IResultExporter
{
    byte[] Export(string examCode, string examName, IReadOnlyList<AdminResultRowDto> rows);
}

internal sealed class ExtendAttemptRequestValidator : AbstractValidator<ExtendAttemptRequest>
{
    public ExtendAttemptRequestValidator()
    {
        RuleFor(r => r.Minutes).InclusiveBetween(1, Domain.Attempts.ExamAttempt.MaxExtensionMinutes)
            .WithErrorCode("MINUTES_INVALID").WithMessage($"Số phút gia hạn phải từ 1 đến {Domain.Attempts.ExamAttempt.MaxExtensionMinutes}.");
        RuleFor(r => r.Reason).NotEmpty().WithErrorCode("REASON_REQUIRED").WithMessage("Vui lòng nhập lý do.").MaximumLength(500);
    }
}

internal sealed class AdminReasonRequestValidator : AbstractValidator<AdminReasonRequest>
{
    public AdminReasonRequestValidator() =>
        RuleFor(r => r.Reason).NotEmpty().WithErrorCode("REASON_REQUIRED").WithMessage("Vui lòng nhập lý do.").MaximumLength(500);
}

internal sealed class CorrectAnswerKeyRequestValidator : AbstractValidator<CorrectAnswerKeyRequest>
{
    public CorrectAnswerKeyRequestValidator()
    {
        RuleFor(r => r.Reason).NotEmpty().WithErrorCode("REASON_REQUIRED").WithMessage("Vui lòng nhập lý do sửa đáp án.")
            .MaximumLength(1000);
        RuleFor(r => r).Must(r => r.CorrectOptionCodes is not null || r.AcceptedAnswers is not null
                || r.CorrectAnswerNumber is not null || r.NumericTolerance is not null)
            .WithErrorCode("ANSWER_KEY_REQUIRED").WithMessage("Chưa nhập đáp án mới.");
        RuleFor(r => r.NumericTolerance).GreaterThanOrEqualTo(0).When(r => r.NumericTolerance is not null)
            .WithErrorCode("TOLERANCE_NEGATIVE").WithMessage("Sai số không được âm.");
    }
}
