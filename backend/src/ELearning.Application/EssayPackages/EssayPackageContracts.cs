using ELearning.Application.AnswerImages;
using ELearning.Shared.Results;

namespace ELearning.Application.EssayPackages;

/// <summary>Giới hạn của gói tải về và file nạp lên (D-95). Một phần luôn nạp lại được trong một lần.</summary>
public static class EssayPackageLimits
{
    /// <summary>Dung lượng ảnh tối đa mỗi phần; con số chọn cho dễ đưa vào dự án Claude, đổi được.</summary>
    public const long MaxImageBytesPerPart = 25L * 1024 * 1024;

    /// <summary>Để cham-diem.md đã điền nhận xét vẫn dưới <see cref="MaxGradingBytes"/>.</summary>
    public const int MaxItemsPerPart = 200;
    public const int MaxAnswerCharsPerPart = 250_000;

    public const int MaxGradingBytes = 1024 * 1024;
    public const int MaxGradingFiles = 50;
    public const int MaxImportItems = 500;
    public const int MaxImportImages = 1000;
    public const int MaxCommentLength = 2000;
}

public sealed record EssayPackageQuery
{
    /// <summary>PENDING (mặc định): bài chưa chấm; ALL: tất cả.</summary>
    public string? Status { get; init; }

    /// <summary>Phần cần tải, từ 1.</summary>
    public int Part { get; init; } = 1;
}

/// <param name="ItemCount">Số bài = số câu tự luận có trả lời của mọi lượt (không phải số học sinh).</param>
/// <param name="QuestionsWithoutAnswerCount">Số câu có bài trong gói mà đề chưa có đáp án / hướng dẫn chấm.</param>
/// <param name="Guide">Nội dung HUONG-DAN.md, cho nút sao chép hướng dẫn.</param>
public sealed record EssayPackageSummaryDto(
    int ItemCount, int ImageCount, long ImageBytes, int PartCount, int QuestionsWithoutAnswerCount, string Guide);

/// <summary>File zip nằm ở file tạm, tự xóa khi đóng <paramref name="Content"/>.</summary>
public sealed record EssayPackageFile(string FileName, Stream Content);

public sealed record EssayImportFile(string? Name, string? Content);

public sealed record EssayImportPreviewRequest(IReadOnlyList<EssayImportFile>? Files, IReadOnlyList<string>? ImageNames);

public enum EssayImportStatus
{
    Ready = 1,
    AlreadyGraded = 2,
    Empty = 3,
    Error = 4,
}

/// <summary>Bài làm trong hệ thống ứng với một mã bài.</summary>
/// <param name="MaxScore">Điểm của câu trong hệ thống, không đọc <c>@max</c> trong file.</param>
/// <param name="CurrentGradedAt">Gửi lại làm <c>expectedGradedAt</c> khi ghi điểm.</param>
/// <param name="Images">Ảnh gốc của học sinh (URL đã ký).</param>
public sealed record EssayImportItemDto(
    Guid AttemptId,
    Guid AttemptQuestionId,
    string UserName,
    string FullName,
    int AttemptNumber,
    string QuestionCode,
    decimal MaxScore,
    decimal? CurrentScore,
    DateTime? CurrentGradedAt,
    string? AnswerText,
    IReadOnlyList<AnswerImageDto> Images);

/// <param name="Name">Đúng tên client gửi trong <c>imageNames</c>.</param>
public sealed record EssayImportImageDto(string Name, int Page);

/// <summary>Một bài trong file điểm.</summary>
/// <param name="Code">Mã bài đã chuẩn hóa; mã sai dạng thì giữ như trong file. Không trùng giữa các dòng.</param>
/// <param name="Item">null khi không xác định được bài.</param>
/// <param name="Score">Điểm đọc được; null khi trống, sai dạng hoặc có hai giá trị khác nhau.</param>
/// <param name="Errors">Lý do ERROR, kèm số dòng; rỗng ở các tình trạng khác.</param>
/// <param name="Warnings">Không ngăn việc ghi điểm.</param>
public sealed record EssayImportRowDto(
    string Code,
    EssayImportStatus Status,
    string FileName,
    int Line,
    EssayImportItemDto? Item,
    decimal? Score,
    string? Comment,
    IReadOnlyList<EssayImportImageDto> GradedImages,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

/// <param name="UnmatchedImages">Ảnh không khớp bài nào trong file điểm.</param>
/// <param name="IgnoredFiles">File .md không phải file điểm (de-bai.md, HUONG-DAN.md...).</param>
public sealed record EssayImportPreviewDto(
    IReadOnlyList<EssayImportRowDto> Rows, IReadOnlyList<string> UnmatchedImages, IReadOnlyList<string> IgnoredFiles);

/// <summary>Tải bài tự luận về để chữa bên ngoài (D-95).</summary>
public interface IEssayPackageService
{
    Task<Result<EssayPackageSummaryDto>> SummaryAsync(Guid examId, EssayPackageQuery query, CancellationToken ct);

    Task<Result<EssayPackageFile>> CreateAsync(Guid examId, EssayPackageQuery query, CancellationToken ct);
}

/// <summary>Đọc lại file điểm đã điền và ghép với bài của đề; không ghi gì vào CSDL (D-95).</summary>
public interface IEssayImportService
{
    Task<Result<EssayImportPreviewDto>> PreviewAsync(Guid examId, EssayImportPreviewRequest request, CancellationToken ct);
}
