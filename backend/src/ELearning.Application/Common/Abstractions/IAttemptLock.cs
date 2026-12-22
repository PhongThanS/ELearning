namespace ELearning.Application.Common.Abstractions;

/// <summary>
/// Thao tác cần SQL riêng của SQL Server (D-21, D-23). Hiện thực ở Infrastructure.
/// </summary>
public interface IAttemptLock
{
    /// <summary>
    /// Khóa dòng ExamAttempts bằng UPDLOCK, ROWLOCK trong transaction hiện tại, để lưu đáp án và nộp bài
    /// không chạy chen nhau (docs/10-bay-ky-thuat.md mục 6). Phải gọi bên trong transaction.
    /// </summary>
    Task LockAsync(Guid attemptId, CancellationToken ct);

    /// <summary>
    /// Khóa đáp án của một phiên bản đề tới hết transaction (docs/10-bay-ky-thuat.md mục 6). Chấm điểm giữ khóa chung khi đọc
    /// đáp án; sửa đáp án / hủy câu giữ khóa riêng nên phải chờ mọi lượt đang chấm theo đáp án cũ ghi xong kết quả.
    /// Thứ tự: khóa lượt thi trước, khóa đáp án sau; bên giữ khóa riêng không được khóa lượt thi.
    /// </summary>
    Task LockAnswerKeyAsync(Guid versionId, bool exclusive, CancellationToken ct);

    /// <summary>Lỗi vi phạm unique index (2601/2627), ví dụ khi hai request start chạy song song.</summary>
    bool IsUniqueViolation(Exception exception);
}
