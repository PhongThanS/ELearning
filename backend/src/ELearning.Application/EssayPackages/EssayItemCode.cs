using System.Security.Cryptography;

namespace ELearning.Application.EssayPackages;

/// <summary>
/// Mã bài: 8 ký tự Crockford Base32 lấy từ 40 bit đầu của SHA-256 trên AttemptQuestionId. Không lưu, tính lại được khi nạp;
/// chỉ để nhận diện, không cấp quyền.
/// </summary>
public static class EssayItemCode
{
    public const int Length = 8;
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string For(Guid attemptQuestionId)
    {
        var hash = SHA256.HashData(attemptQuestionId.ToByteArray(bigEndian: true));
        ulong bits = 0;
        for (var i = 0; i < 5; i++)
        {
            bits = (bits << 8) | hash[i];
        }

        return string.Create(Length, bits, (span, value) =>
        {
            for (var i = span.Length - 1; i >= 0; i--, value >>= 5)
            {
                span[i] = Alphabet[(int)(value & 31)];
            }
        });
    }

    /// <summary>Đưa về dạng chuẩn: chữ hoa, O thành 0, I và L thành 1. null nếu không phải mã bài.</summary>
    public static string? Normalize(string text)
    {
        if (text.Length != Length)
        {
            return null;
        }

        var code = text.ToUpperInvariant().Replace('O', '0').Replace('I', '1').Replace('L', '1');
        return code.All(Alphabet.Contains) ? code : null;
    }
}
