using ELearning.Domain.Common;

namespace ELearning.Domain.Attempts;

/// <summary>
/// Ảnh bài làm của câu tự luận (D-80). Khác MediaFile (D-27): riêng tư, không gộp ảnh trùng, xóa được khi đang làm bài
/// và bị xóa cùng tài khoản học viên (D-41). Sau khi nộp thì bất biến.
/// </summary>
public sealed class AttemptAnswerImage : Entity
{
    public const int MaxPerAnswer = 10;
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int StorageKeyLength = 32;

    public static readonly IReadOnlyList<string> AllowedContentTypes = ["image/jpeg", "image/png"];

    private AttemptAnswerImage()
    {
    }

    public AttemptAnswerImage(Guid attemptAnswerId, int displayOrder, string storageKey, string contentType, int sizeBytes, DateTime now)
    {
        if (storageKey is not { Length: StorageKeyLength })
        {
            throw new ArgumentException("Khóa lưu trữ không hợp lệ.", nameof(storageKey));
        }

        if (!AllowedContentTypes.Contains(contentType) || sizeBytes is < 1 or > MaxBytes)
        {
            throw new DomainException(DomainErrorCodes.InvalidAttempt, "Ảnh bài làm không hợp lệ.");
        }

        AttemptAnswerId = attemptAnswerId;
        DisplayOrder = displayOrder;
        StorageKey = storageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        CreatedAt = now;
    }

    public Guid AttemptAnswerId { get; private set; }

    /// <summary>Thứ tự trang trong câu, từ 1.</summary>
    public int DisplayOrder { get; private set; }

    /// <summary>Tên file ngẫu nhiên trong thư mục <c>answers/</c> của kho ảnh; không suy ra được từ dữ liệu khác.</summary>
    public string StorageKey { get; private set; } = null!;

    public string ContentType { get; private set; } = null!;

    public int SizeBytes { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public void MoveTo(int displayOrder) => DisplayOrder = displayOrder;
}
