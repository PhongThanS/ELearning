using System.Security.Cryptography;
using ELearning.Application.Media;
using ELearning.Domain.Attempts;
using ELearning.Shared;
using ELearning.Shared.Results;

namespace ELearning.Application.AnswerImages;

/// <summary>Ảnh client gửi đã qua kiểm tra dung lượng và loại, dùng chung cho ảnh bài làm (D-80) và ảnh đã chữa (D-95).</summary>
internal sealed record AnswerImageFile(string StorageKey, string ContentType, byte[] Content)
{
    public static async Task<Result<AnswerImageFile>> ReadAsync(Stream content, string field, CancellationToken ct)
    {
        var bytes = await ReadAtMostAsync(content, AttemptAnswerImage.MaxBytes + 1, ct);
        if (bytes.Length == 0)
        {
            return Error.Validation(ErrorCodes.MediaFileRequired, "Vui lòng chọn file ảnh.", field);
        }

        if (bytes.Length > AttemptAnswerImage.MaxBytes)
        {
            return Error.Validation(
                ErrorCodes.MediaTooLarge, $"Mỗi ảnh tối đa {AttemptAnswerImage.MaxBytes / 1024 / 1024} MB.", field);
        }

        // Nhận diện theo nội dung file, không tin phần mở rộng hay Content-Type client gửi
        if (MediaTypes.Detect(bytes) is not { } contentType || !AttemptAnswerImage.AllowedContentTypes.Contains(contentType))
        {
            return Error.Validation(ErrorCodes.MediaTypeNotAllowed, "Chỉ nhận ảnh JPG hoặc PNG.", field);
        }

        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(AttemptAnswerImage.StorageKeyLength / 2));
        return new AnswerImageFile(key, contentType, bytes);
    }

    private static async Task<byte[]> ReadAtMostAsync(Stream content, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while (buffer.Length < limit && (read = await content.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, limit - buffer.Length)), ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
