namespace ELearning.Domain.Enums;

/// <summary>Trạng thái email báo bài nộp gửi cho một giáo viên (D-80).</summary>
public enum SubmissionEmailStatus
{
    Pending = 1,
    Sending = 2,
    Sent = 3,

    /// <summary>Đã hết lượt thử, hoặc máy chủ dừng giữa lúc gửi nên không rõ kết quả.</summary>
    Failed = 4,

    /// <summary>Không gửi: không có người nhận, lượt thi bị hủy, chế độ chỉ ghi log…; lý do ở ErrorCode.</summary>
    Skipped = 5,
}
