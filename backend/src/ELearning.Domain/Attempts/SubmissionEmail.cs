using ELearning.Domain.Common;
using ELearning.Domain.Enums;

namespace ELearning.Domain.Attempts;

/// <summary>
/// Một email báo bài nộp cho một giáo viên (D-80). Mỗi (lượt thi, người nhận) một dòng, nên quét lại nhiều lần hay chạy nhiều
/// tiến trình cũng không gửi trùng. Người nhận null: lượt thi không tìm được giáo viên chủ nhiệm.
/// </summary>
public sealed class SubmissionEmail : Entity
{
    public const string NoRecipientCode = "NO_RECIPIENT";
    public const string LogOnlyCode = "LOG_ONLY";
    public const string AttemptCancelledCode = "ATTEMPT_CANCELLED";
    public const string RecipientInactiveCode = "RECIPIENT_INACTIVE";
    public const string RecipientReplacedCode = "RECIPIENT_REPLACED";
    public const string InterruptedCode = "INTERRUPTED";

    /// <summary>Lỗi tạm thời: thử lại sau 1, 5, 15 rồi 60 phút (docs/02-nghiep-vu.md mục 2.4).</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(60)];

    private SubmissionEmail()
    {
    }

    public Guid AttemptId { get; private set; }

    public Guid? RecipientUserId { get; private set; }

    public SubmissionEmailStatus Status { get; private set; }

    /// <summary>Số lần đã thử gửi, tính từ lần xếp hàng gần nhất.</summary>
    public int Tries { get; private set; }

    /// <summary>PENDING: thời điểm sớm nhất được gửi. SENDING: quá thời điểm này coi như tiến trình gửi đã chết.</summary>
    public DateTime? NextTryAt { get; private set; }

    public string? ErrorCode { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? SentAt { get; private set; }

    public static SubmissionEmail For(Guid attemptId, Guid recipientUserId, DateTime now) => new()
    {
        AttemptId = attemptId,
        RecipientUserId = recipientUserId,
        Status = SubmissionEmailStatus.Pending,
        NextTryAt = now,
        CreatedAt = now,
    };

    public static SubmissionEmail WithoutRecipient(Guid attemptId, DateTime now) => new()
    {
        AttemptId = attemptId,
        Status = SubmissionEmailStatus.Skipped,
        ErrorCode = NoRecipientCode,
        CreatedAt = now,
    };

    public void MarkSent(DateTime now)
    {
        Status = SubmissionEmailStatus.Sent;
        SentAt = now;
        NextTryAt = null;
        ErrorCode = null;
    }

    /// <summary>Gửi lỗi: hẹn lần sau theo <see cref="RetryDelays"/>; hết lượt hoặc lỗi không thể thử lại thì FAILED.</summary>
    public void MarkFailed(string errorCode, bool canRetry, DateTime now)
    {
        ErrorCode = errorCode;
        var retry = canRetry && Tries <= RetryDelays.Count;
        Status = retry ? SubmissionEmailStatus.Pending : SubmissionEmailStatus.Failed;
        NextTryAt = retry ? now + RetryDelays[Math.Max(0, Tries - 1)] : null;
    }

    public void MarkSkipped(string errorCode)
    {
        Status = SubmissionEmailStatus.Skipped;
        ErrorCode = errorCode;
        NextTryAt = null;
    }

    public bool CanResend => Status is SubmissionEmailStatus.Failed or SubmissionEmailStatus.Skipped;

    /// <summary>"Gửi lại": chỉ dòng FAILED / SKIPPED; người đã nhận (SENT) không nhận lần hai.</summary>
    public void Requeue(DateTime now)
    {
        if (!CanResend)
        {
            throw new DomainException(DomainErrorCodes.InvalidStateTransition, "Chỉ gửi lại được email lỗi hoặc chưa gửi.");
        }

        Status = SubmissionEmailStatus.Pending;
        Tries = 0;
        NextTryAt = now;
        ErrorCode = null;
    }
}
