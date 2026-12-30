using System.Text.RegularExpressions;
using ELearning.Domain.Common;

namespace ELearning.Domain.Classes;

/// <summary>Phòng Zoom cố định của một lớp (D-109). Mỗi lớp tối đa một phòng.</summary>
public sealed partial class ClassroomZoomRoom
{
    public const int MaxMeetingNumberLength = 11;
    public const int MaxPasscodeLength = 32;
    public const int MaxLinkTokenLength = 200;

    private ClassroomZoomRoom()
    {
    }

    public ClassroomZoomRoom(Guid classroomId)
    {
        ClassroomId = classroomId;
    }

    public Guid ClassroomId { get; private set; }

    /// <summary>Số phòng họp, 9–11 chữ số.</summary>
    public string MeetingNumber { get; private set; } = null!;

    /// <summary>Mật mã phòng người dùng nhìn thấy trên Zoom; chỉ dùng khi link không kèm <c>pwd</c> hoặc chỉ nhập số phòng.</summary>
    public string? Passcode { get; private set; }

    /// <summary>Tham số <c>pwd</c> của link mời, để mở bằng ứng dụng Zoom không phải gõ mật mã.</summary>
    public string? LinkToken { get; private set; }

    public Guid UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    /// <summary>
    /// Mật mã đưa cho Zoom Meeting SDK. Ưu tiên <c>pwd</c> của link: SDK nhận giá trị này như mật mã (đã thử 30/12/2026), và nó luôn khớp
    /// với số phòng, còn mật mã gõ tay hay bị nhập sai hoặc trình duyệt tự điền.
    /// </summary>
    public string? JoinPasscode => LinkToken ?? Passcode;

    /// <summary>Link mở bằng ứng dụng Zoom. Luôn dựng lại từ số phòng nên không bao giờ trỏ ra ngoài zoom.us.</summary>
    public string JoinUrl => LinkToken is null ? $"https://zoom.us/j/{MeetingNumber}" : $"https://zoom.us/j/{MeetingNumber}?pwd={LinkToken}";

    /// <param name="linkOrNumber">Link mời của Zoom, hoặc số phòng (có thể có khoảng trắng / gạch ngang).</param>
    public void Update(string linkOrNumber, string? passcode, Guid updatedBy, DateTime now)
    {
        var (number, token) = Parse(linkOrNumber)
            ?? throw new DomainException(DomainErrorCodes.InvalidZoomRoom, "Link Zoom không đúng. Dùng link mời dạng https://zoom.us/j/… hoặc số phòng 9–11 chữ số.");
        var code = string.IsNullOrWhiteSpace(passcode) ? null : passcode.Trim();
        if (code?.Length > MaxPasscodeLength)
        {
            throw new DomainException(DomainErrorCodes.InvalidZoomRoom, $"Mật mã phòng tối đa {MaxPasscodeLength} ký tự.");
        }

        MeetingNumber = number;
        LinkToken = token;
        Passcode = code;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Đọc số phòng và <c>pwd</c> từ link mời; null nếu không phải link Zoom có số phòng.</summary>
    public static (string MeetingNumber, string? LinkToken)? Parse(string? linkOrNumber)
    {
        var text = linkOrNumber?.Trim() ?? "";
        var digits = Separators().Replace(text, "");
        if (MeetingNumberPattern().IsMatch(digits))
        {
            return (digits, null);
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !IsZoomHost(uri.Host))
        {
            return null;
        }

        var path = JoinPath().Match(uri.AbsolutePath);
        if (!path.Success)
        {
            return null;
        }

        var token = LinkTokenParameter().Match(uri.Query);
        return (path.Groups[1].Value, token.Success && token.Groups[1].Length <= MaxLinkTokenLength ? token.Groups[1].Value : null);
    }

    private static bool IsZoomHost(string host) =>
        host is "zoom.us" or "zoom.com"
        || host.EndsWith(".zoom.us", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".zoom.com", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"[\s-]")]
    private static partial Regex Separators();

    [GeneratedRegex("^[0-9]{9,11}$")]
    private static partial Regex MeetingNumberPattern();

    [GeneratedRegex("^/(?:j|s|w|wc/join)/([0-9]{9,11})/?$")]
    private static partial Regex JoinPath();

    [GeneratedRegex(@"[?&]pwd=([A-Za-z0-9._\-]+)(?:&|$)")]
    private static partial Regex LinkTokenParameter();
}
