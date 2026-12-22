using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Mail;

namespace ELearning.Application.Submissions;

public enum EmailMode
{
    Off,

    /// <summary>Chạy đủ các bước nhưng chỉ ghi log, không mở kết nối mạng.</summary>
    Log,
    Smtp,
}

public enum SmtpSecurity
{
    StartTls,
    Ssl,
    None,
}

/// <summary>
/// Email bài nộp cho giáo viên (D-80). Section "Email"; bí mật đặt bằng biến môi trường (<c>Email__Password</c>), không commit.
/// Cấu hình sai chỉ tắt việc gửi, không được làm ứng dụng ngừng khởi động: mọi giá trị đọc từ <c>.env</c> là chuỗi và
/// không dùng <c>ValidateOnStart</c>.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary><c>OFF</c> (mặc định), <c>LOG</c> hoặc <c>SMTP</c>; trống hoặc giá trị lạ là <c>OFF</c>.</summary>
    public string? Mode { get; init; }

    public string? Host { get; init; }

    public string? Port { get; init; }

    /// <summary><c>STARTTLS</c> (mặc định), <c>SSL</c> hoặc <c>NONE</c>.</summary>
    public string? Security { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    /// <summary>Địa chỉ gửi.</summary>
    public string? From { get; init; }

    public string? FromName { get; init; }

    /// <summary>Test tự gọi dịch vụ gửi nên tắt worker nền.</summary>
    public bool WorkerEnabled { get; init; } = true;

    public int PollSeconds { get; init; } = 15;

    public int BatchSize { get; init; } = 50;

    /// <summary>Chế độ thật sự chạy: SMTP thiếu hoặc sai cấu hình thì như OFF; lý do ở <paramref name="problem"/>.</summary>
    public EmailMode EffectiveMode(out string? problem)
    {
        problem = null;
        switch (Mode?.Trim().ToUpperInvariant())
        {
            case "LOG":
                return EmailMode.Log;
            case "SMTP":
                return TryGetSmtp(out _, out problem) ? EmailMode.Smtp : EmailMode.Off;
            default:
                return EmailMode.Off;
        }
    }

    public EmailMode EffectiveMode() => EffectiveMode(out _);

    /// <summary>Đọc cấu hình SMTP; <paramref name="problem"/> nêu tên biến sai, không bao giờ kèm giá trị.</summary>
    public bool TryGetSmtp([NotNullWhen(true)] out SmtpSettings? settings, out string? problem)
    {
        settings = null;
        problem = null;
        if (string.IsNullOrWhiteSpace(Host))
        {
            problem = "thiếu SMTP_HOST";
        }
        else if (string.IsNullOrWhiteSpace(From) || !MailAddress.TryCreate(From.Trim(), out _))
        {
            problem = "SMTP_FROM trống hoặc không phải địa chỉ email";
        }

        var port = 587;
        if (problem is null && !string.IsNullOrWhiteSpace(Port)
            && (!int.TryParse(Port.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
        {
            problem = "SMTP_PORT không phải số cổng hợp lệ";
        }

        SmtpSecurity? security = Security?.Trim().ToUpperInvariant() switch
        {
            null or "" or "STARTTLS" => SmtpSecurity.StartTls,
            "SSL" => SmtpSecurity.Ssl,
            "NONE" => SmtpSecurity.None,
            _ => null,
        };
        if (problem is null && security is null)
        {
            problem = "SMTP_SECURITY phải là STARTTLS, SSL hoặc NONE";
        }

        if (problem is not null)
        {
            return false;
        }

        settings = new SmtpSettings(
            Host!.Trim(),
            port,
            security!.Value,
            string.IsNullOrWhiteSpace(Username) ? null : Username.Trim(),
            Password ?? string.Empty,
            From!.Trim(),
            string.IsNullOrWhiteSpace(FromName) ? "SClass" : FromName.Trim());
        return true;
    }
}

/// <summary>Cấu hình SMTP đã kiểm tra. Không phải record: tránh in mật khẩu qua ToString.</summary>
public sealed class SmtpSettings(
    string host, int port, SmtpSecurity security, string? username, string password, string from, string fromName)
{
    public string Host { get; } = host;

    public int Port { get; } = port;

    public SmtpSecurity Security { get; } = security;

    public string? Username { get; } = username;

    public string Password { get; } = password;

    public string From { get; } = from;

    public string FromName { get; } = fromName;
}
