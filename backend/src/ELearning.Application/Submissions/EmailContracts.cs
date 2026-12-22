namespace ELearning.Application.Submissions;

public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);

/// <summary>Email đã soạn xong cho một người nhận.</summary>
/// <param name="MessageId">Cố định theo dòng gửi: thử lại sau lỗi mạng mà máy chủ đã nhận thì hộp thư vẫn nhận ra thư trùng.</param>
public sealed record EmailMessage(
    string ToAddress,
    string ToName,
    string Subject,
    string HtmlBody,
    string TextBody,
    IReadOnlyList<EmailAttachment> Attachments,
    string MessageId);

/// <summary>Gửi email không thành công. <see cref="Exception.Message"/> chỉ là mã lỗi, không có địa chỉ hay nội dung thư.</summary>
public sealed class EmailSendException : Exception
{
    public EmailSendException(string errorCode, bool isTransient, Exception? inner = null)
        : base(errorCode, inner)
    {
        ErrorCode = errorCode;
        IsTransient = isTransient;
    }

    public string ErrorCode { get; }

    /// <summary>true: thử lại được (mất kết nối, máy chủ bận, sai đăng nhập đang chờ sửa cấu hình).</summary>
    public bool IsTransient { get; }
}

/// <summary>Gửi một email qua SMTP (Infrastructure). Chỉ được gọi ở chế độ SMTP.</summary>
public interface IEmailSender
{
    /// <exception cref="EmailSendException">Gửi không thành công.</exception>
    Task SendAsync(EmailMessage message, CancellationToken ct);
}
