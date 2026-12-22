using ELearning.Application.Submissions;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ELearning.Infrastructure.Email;

/// <summary>Gửi email qua SMTP bằng MailKit (D-80). Mỗi thư một kết nối: lượng gửi nhỏ, không phải giữ kết nối sống.</summary>
internal sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    /// <summary>Giới hạn cả lần gửi, ngắn hơn thời gian coi dòng gửi là bị kẹt.</summary>
    private static readonly TimeSpan SendTimeout = TimeSpan.FromMinutes(3);

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        if (!options.Value.TryGetSmtp(out var smtp, out _))
        {
            throw new EmailSendException("SMTP_NOT_CONFIGURED", isTransient: true);
        }

        if (!MailboxAddress.TryParse(message.ToAddress, out var to))
        {
            throw new EmailSendException("INVALID_ADDRESS", isTransient: false);
        }

        to.Name = message.ToName;
        using var mime = ToMime(message, new MailboxAddress(smtp.FromName, smtp.From), to);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SendTimeout);
        using var client = new SmtpClient { Timeout = 30_000 };
        try
        {
            await client.ConnectAsync(
                smtp.Host,
                smtp.Port,
                smtp.Security switch
                {
                    SmtpSecurity.Ssl => SecureSocketOptions.SslOnConnect,
                    SmtpSecurity.None => SecureSocketOptions.None,
                    // Bắt buộc mã hóa: máy chủ không có STARTTLS thì báo lỗi thay vì gửi mật khẩu dạng rõ
                    _ => SecureSocketOptions.StartTls,
                },
                timeout.Token);
            if (smtp.Username is not null)
            {
                await client.AuthenticateAsync(smtp.Username, smtp.Password, timeout.Token);
            }

            await client.SendAsync(mime, timeout.Token);
        }
        catch (Exception ex) when (Classify(ex) is { } failure)
        {
            throw new EmailSendException(failure.Code, failure.IsTransient, ex);
        }

        try
        {
            await client.DisconnectAsync(quit: true, timeout.Token);
        }
        catch (Exception ex) when (Classify(ex) is not null)
        {
            // Thư đã được máy chủ nhận; lỗi lúc ngắt kết nối không phải lỗi gửi
        }
    }

    private static (string Code, bool IsTransient)? Classify(Exception ex) => ex switch
    {
        SmtpCommandException { ErrorCode: SmtpErrorCode.RecipientNotAccepted } e => ("RECIPIENT_REJECTED", (int)e.StatusCode < 500),
        SmtpCommandException { ErrorCode: SmtpErrorCode.SenderNotAccepted } => ("SENDER_REJECTED", true),
        SmtpCommandException e => ("MESSAGE_REJECTED", (int)e.StatusCode < 500),
        AuthenticationException => ("SMTP_AUTH_FAILED", true),
        SslHandshakeException => ("SMTP_TLS_FAILED", true),
        OperationCanceledException or TimeoutException => ("SMTP_TIMEOUT", true),
        IOException or System.Net.Sockets.SocketException or ProtocolException or ServiceNotConnectedException
            or NotSupportedException => ("SMTP_UNAVAILABLE", true),
        _ => null,
    };

    private static MimeMessage ToMime(EmailMessage message, MailboxAddress from, MailboxAddress to)
    {
        var body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody };
        foreach (var file in message.Attachments)
        {
            body.Attachments.Add(file.FileName, file.Content, ContentType.Parse(file.ContentType));
        }

        var mime = new MimeMessage { Subject = message.Subject, Body = body.ToMessageBody(), MessageId = message.MessageId };
        mime.From.Add(from);
        mime.To.Add(to);
        return mime;
    }
}
