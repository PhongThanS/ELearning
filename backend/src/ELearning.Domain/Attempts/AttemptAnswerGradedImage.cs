using ELearning.Domain.Common;

namespace ELearning.Domain.Attempts;

/// <summary>
/// Ảnh bài làm đã được giáo viên chữa (D-95). Bảng riêng với <see cref="AttemptAnswerImage"/>: ảnh gốc của học sinh không bao giờ bị sửa,
/// và ảnh chữa không lẫn vào những nơi đếm hay trả ảnh bài làm. Nạp ảnh chữa mới thì ảnh cũ chỉ bị ẩn (D-16).
/// </summary>
public sealed class AttemptAnswerGradedImage : Entity
{
    /// <summary>Tổng dung lượng ảnh chữa của một bài trong một lần ghi.</summary>
    public const int MaxTotalBytes = 30 * 1024 * 1024;

    private AttemptAnswerGradedImage()
    {
    }

    public AttemptAnswerGradedImage(
        Guid attemptAnswerId, int pageNumber, string storageKey, string contentType, int sizeBytes, Guid createdBy, DateTime now)
    {
        if (storageKey is not { Length: AttemptAnswerImage.StorageKeyLength })
        {
            throw new ArgumentException("Khóa lưu trữ không hợp lệ.", nameof(storageKey));
        }

        if (!IsValidPage(pageNumber)
            || !AttemptAnswerImage.AllowedContentTypes.Contains(contentType)
            || sizeBytes is < 1 or > AttemptAnswerImage.MaxBytes)
        {
            throw new DomainException(DomainErrorCodes.InvalidAttempt, "Ảnh đã chữa không hợp lệ.");
        }

        AttemptAnswerId = attemptAnswerId;
        PageNumber = pageNumber;
        StorageKey = storageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        CreatedBy = createdBy;
        CreatedAt = now;
    }

    public Guid AttemptAnswerId { get; private set; }

    /// <summary>Trang của ảnh gốc mà ảnh này chữa, từ 1; các trang không cần liên tục.</summary>
    public int PageNumber { get; private set; }

    /// <summary>Tên file ngẫu nhiên trong thư mục <c>answers/</c>, chung kho với ảnh bài làm.</summary>
    public string StorageKey { get; private set; } = null!;

    public string ContentType { get; private set; } = null!;

    public int SizeBytes { get; private set; }

    /// <summary>Người nạp ảnh; null khi tài khoản đó đã bị xóa (D-41).</summary>
    public Guid? CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>null: đang dùng; khác null: đã có ảnh chữa mới thay thế.</summary>
    public DateTime? ReplacedAt { get; private set; }

    public static bool IsValidPage(int page) => page is >= 1 and <= AttemptAnswerImage.MaxPerAnswer;

    public void Replace(DateTime now) => ReplacedAt ??= now;
}
