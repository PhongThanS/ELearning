using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ELearning.Application.LiveRooms;

/// <summary>Chữ ký Meeting SDK: JWT HS256 theo https://developers.zoom.us/docs/meeting-sdk/auth/ (D-109).</summary>
internal static class ZoomSignature
{
    /// <summary>Luôn ký với vai trò người tham dự (0). Mở phòng với vai trò chủ phòng cần mã ZAK nên làm trong ứng dụng Zoom.</summary>
    private const int AttendeeRole = 0;

    /// <summary>Lùi giờ phát hành để đồng hồ máy chủ nhanh hơn Zoom vài giây không làm hỏng chữ ký.</summary>
    private const int ClockSkewSeconds = 30;

    public static string Create(ZoomCredentials credentials, int validHours, string meetingNumber, DateTimeOffset now)
    {
        var issuedAt = now.ToUnixTimeSeconds() - ClockSkewSeconds;
        var expiresAt = issuedAt + (validHours * 3600L);
        var header = Encode(new { alg = "HS256", typ = "JWT" });
        var payload = Encode(new { appKey = credentials.ClientId, mn = meetingNumber, role = AttendeeRole, iat = issuedAt, exp = expiresAt, tokenExp = expiresAt });
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(credentials.ClientSecret), Encoding.ASCII.GetBytes($"{header}.{payload}"));
        return $"{header}.{payload}.{Base64Url.EncodeToString(signature)}";
    }

    private static string Encode(object value) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(value));
}
