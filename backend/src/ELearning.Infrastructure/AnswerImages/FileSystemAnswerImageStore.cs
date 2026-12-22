using ELearning.Application.AnswerImages;
using ELearning.Application.Common.Options;
using ELearning.Domain.Attempts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ELearning.Infrastructure.AnswerImages;

/// <summary>
/// Ảnh bài làm nằm ở Media:RootPath/answers/&lt;tên ngẫu nhiên&gt; (D-80), chung volume với ảnh đề nhưng khác thư mục.
/// Để phẳng một cấp thư mục vì deploy/scripts/media-sync.sh chỉ chép file ở độ sâu 2.
/// </summary>
internal sealed class FileSystemAnswerImageStore(IOptions<MediaOptions> options, ILogger<FileSystemAnswerImageStore> logger) : IAnswerImageStore
{
    public const string Folder = "answers";

    private string Root => Path.GetFullPath(options.Value.RootPath);

    public async Task SaveAsync(string storageKey, ReadOnlyMemory<byte> content, CancellationToken ct)
    {
        var path = PathFor(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Ghi ra file tạm rồi đổi tên: không bao giờ có ảnh ghi dở mang tên thật
        var temp = Path.Combine(Root, $".upload-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temp, content, ct);
            File.Move(temp, path, overwrite: false);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    public Stream? OpenRead(string storageKey)
    {
        var path = PathFor(storageKey);
        return File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 81920, useAsync: true)
            : null;
    }

    public void Delete(string storageKey)
    {
        try
        {
            var path = PathFor(storageKey);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Không xóa được file ảnh bài làm {StorageKey}", storageKey);
        }
    }

    private string PathFor(string storageKey)
    {
        if (storageKey.Length != AttemptAnswerImage.StorageKeyLength || !storageKey.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("Khóa lưu trữ không hợp lệ.", nameof(storageKey));
        }

        return Path.Combine(Root, Folder, storageKey);
    }
}
