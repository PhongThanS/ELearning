using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.AnswerImages;

/// <summary>Một ảnh bài làm trả cho chủ lượt thi hoặc người có quyền xem lượt thi (D-80).</summary>
/// <param name="Url">URL đã ký, hết hạn sau 1–2 giờ.</param>
public sealed record AnswerImageDto(Guid Id, string Url, int SizeBytes, int Order);

/// <summary>
/// Ký URL xem ảnh bài làm (D-80), cùng cách với <see cref="Media.MediaLinks"/> (thẻ &lt;img&gt; không gửi được access token) nhưng
/// khóa dẫn xuất riêng và hạn ngắn hơn: chữ ký của ảnh đề không mở được ảnh bài làm và ngược lại.
/// </summary>
public sealed class AnswerImageLinks
{
    public const string RoutePrefix = "/api/attempt-images/";

    /// <summary>Hạn tính theo khối giờ để URL không đổi ở mỗi lần tải (trình duyệt dùng lại cache): còn hiệu lực 1–2 giờ.</summary>
    private const long BlockSeconds = 3600;

    private readonly byte[] _key;
    private readonly TimeProvider _time;

    public AnswerImageLinks(IOptions<JwtOptions> jwtOptions, TimeProvider time)
    {
        _key = HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(jwtOptions.Value.SigningKey),
            32,
            info: "ELearning attempt image links v1"u8.ToArray());
        _time = time;
    }

    public string Url(Guid id)
    {
        var expires = ((_time.GetUtcNow().ToUnixTimeSeconds() / BlockSeconds) + 2) * BlockSeconds;
        return string.Create(CultureInfo.InvariantCulture, $"{RoutePrefix}{id:D}?exp={expires}&sig={Sign(id, expires)}");
    }

    public bool Verify(Guid id, long expires, string? signature)
    {
        var now = _time.GetUtcNow().ToUnixTimeSeconds();
        if (string.IsNullOrEmpty(signature) || expires <= now || expires > now + (2 * BlockSeconds))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(id, expires)), Encoding.ASCII.GetBytes(signature));
    }

    /// <summary>
    /// Ảnh (kèm URL đã ký) theo câu của lượt thi, đúng thứ tự trang. Người gọi phải kiểm tra quyền xem các câu này trước.
    /// </summary>
    public async Task<ILookup<Guid, AnswerImageDto>> LoadAsync(
        IAppDbContext db, IReadOnlyCollection<Guid> attemptQuestionIds, CancellationToken ct)
    {
        var rows = attemptQuestionIds.Count == 0
            ? []
            : await db.AttemptAnswerImages.AsNoTracking()
                .Join(
                    db.AttemptAnswers.Where(a => attemptQuestionIds.Contains(a.AttemptQuestionId)),
                    i => i.AttemptAnswerId,
                    a => a.Id,
                    (i, a) => new { a.AttemptQuestionId, i.Id, i.SizeBytes, i.DisplayOrder })
                .OrderBy(i => i.DisplayOrder)
                .ToListAsync(ct);
        return rows.ToLookup(r => r.AttemptQuestionId, r => new AnswerImageDto(r.Id, Url(r.Id), r.SizeBytes, r.DisplayOrder));
    }

    /// <summary>
    /// Ảnh đã chữa đang dùng (D-95) theo câu của lượt thi, <c>Order</c> là số trang. Với học viên, chỉ gọi khi đã được xem nhận xét chấm tay.
    /// </summary>
    public async Task<ILookup<Guid, AnswerImageDto>> LoadGradedAsync(
        IAppDbContext db, IReadOnlyCollection<Guid> attemptQuestionIds, CancellationToken ct)
    {
        var rows = attemptQuestionIds.Count == 0
            ? []
            : await db.AttemptAnswerGradedImages.AsNoTracking()
                .Where(i => i.ReplacedAt == null)
                .Join(
                    db.AttemptAnswers.Where(a => attemptQuestionIds.Contains(a.AttemptQuestionId)),
                    i => i.AttemptAnswerId,
                    a => a.Id,
                    (i, a) => new { a.AttemptQuestionId, i.Id, i.SizeBytes, i.PageNumber })
                .OrderBy(i => i.PageNumber)
                .ToListAsync(ct);
        return rows.ToLookup(r => r.AttemptQuestionId, r => new AnswerImageDto(r.Id, Url(r.Id), r.SizeBytes, r.PageNumber));
    }

    private string Sign(Guid id, long expires)
    {
        var payload = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{id:D}|{expires}"));
        return Convert.ToBase64String(HMACSHA256.HashData(_key, payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
