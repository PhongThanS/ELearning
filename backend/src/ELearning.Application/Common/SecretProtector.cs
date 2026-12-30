using System.Security.Cryptography;
using System.Text;
using ELearning.Application.Common.Options;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Common;

/// <summary>
/// Mã hóa bí mật của dịch vụ ngoài trước khi lưu vào SystemSettings (D-110): AES-256-GCM, khóa dẫn xuất từ khóa JWT nên bản sao
/// database không đủ để đọc. Đổi khóa JWT thì bí mật đã lưu không đọc được nữa và phải nhập lại.
/// </summary>
public sealed class SecretProtector(IOptions<JwtOptions> jwtOptions)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key = HKDF.DeriveKey(
        HashAlgorithmName.SHA256,
        Encoding.UTF8.GetBytes(jwtOptions.Value.SigningKey),
        32,
        info: "ELearning integration secrets v1"u8.ToArray());

    /// <param name="purpose">Gắn bí mật với nơi dùng: bản mã chép sang khóa cài đặt khác thì không giải được.</param>
    public string Protect(string secret, string purpose)
    {
        var plain = Encoding.UTF8.GetBytes(secret);
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize), Encoding.UTF8.GetBytes(purpose));
        return Convert.ToBase64String(output);
    }

    /// <summary>Null nếu bản mã hỏng hoặc khóa JWT đã đổi.</summary>
    public string? Unprotect(string? value, string purpose)
    {
        try
        {
            var input = Convert.FromBase64String(value ?? "");
            if (input.Length <= NonceSize + TagSize)
            {
                return null;
            }

            var plain = new byte[input.Length - NonceSize - TagSize];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(
                input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain, Encoding.UTF8.GetBytes(purpose));
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
