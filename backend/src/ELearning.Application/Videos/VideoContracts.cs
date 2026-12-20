using ELearning.Domain.Videos;
using ELearning.Shared.Paging;
using FluentValidation;

namespace ELearning.Application.Videos;

public sealed record VideoLessonDto(
    Guid Id,
    string Title,
    string VideoUrl,
    string? DocumentUrl,
    string? YoutubeVideoId,
    string? ThumbnailUrl,
    string? Description,
    Guid? CategoryId,
    string? CategoryName,
    IReadOnlyList<VideoClassroomDto> Classrooms,
    int? DurationMinutes,
    int DisplayOrder,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    string RowVersion,
    IReadOnlyList<VideoPracticeExamDto>? PracticeExams = null,
    string? HomeworkUrl = null);

/// <summary>Đề luyện gắn với video (D-66).</summary>
public sealed record VideoPracticeExamDto(Guid Id, string Code, string Name);

/// <summary>Lớp được xem bài giảng.</summary>
public sealed record VideoClassroomDto(Guid Id, string Code, string Name);

/// <summary>ClassroomIds rỗng / null = bài giảng chung (mọi học viên xem được).</summary>
public sealed record CreateVideoRequest(
    string Title,
    string VideoUrl,
    string? Description = null,
    Guid? CategoryId = null,
    IReadOnlyList<Guid>? ClassroomIds = null,
    int? DurationMinutes = null,
    int DisplayOrder = 0,
    string? DocumentUrl = null,
    IReadOnlyList<Guid>? PracticeExamIds = null,
    string? HomeworkUrl = null);

public sealed record UpdateVideoRequest(
    string Title,
    string VideoUrl,
    string? Description,
    Guid? CategoryId,
    IReadOnlyList<Guid>? ClassroomIds,
    int? DurationMinutes,
    int DisplayOrder,
    bool IsActive,
    string RowVersion,
    string? DocumentUrl = null,
    IReadOnlyList<Guid>? PracticeExamIds = null,
    string? HomeworkUrl = null);

/// <summary>Học viên bấm "Luyện đề" ở video, chọn đề <c>ExamId</c>. Restart = true: làm lại (hủy các lượt cũ của chính mình).</summary>
public sealed record StartVideoPracticeRequest(Guid ExamId, bool Restart = false);

/// <summary>
/// Kết quả bấm "Luyện đề": <c>Ready</c> = đã sẵn sàng mở đề; <c>AlreadyAttempted</c> &amp;&amp; !Ready = học viên đã làm đề này,
/// giao diện hỏi có muốn làm lại không rồi gọi lại với Restart = true.
/// </summary>
public sealed record VideoPracticeDto(Guid ExamId, string ExamCode, string ExamName, bool AlreadyAttempted, int AttemptCount, bool Ready);

public sealed record VideoListQuery : PageRequest
{
    public Guid? CategoryId { get; init; }
    public Guid? ClassroomId { get; init; }
    public string? Keyword { get; init; }
    public bool? IsActive { get; init; }
    /// <summary>Chỉ bài tạo trong tháng này (yyyy-MM, giờ nghiệp vụ, D-75); sai định dạng thì bỏ qua.</summary>
    public string? Month { get; init; }
}

public sealed class CreateVideoRequestValidator : AbstractValidator<CreateVideoRequest>
{
    public CreateVideoRequestValidator()
    {
        RuleFor(r => r.Title).NotEmpty().WithMessage("Tiêu đề video không được để trống.")
            .MaximumLength(250).WithMessage("Tiêu đề không vượt quá 250 ký tự.");
        RuleFor(r => r.VideoUrl).NotEmpty().WithMessage("Đường dẫn video không được để trống.")
            .MaximumLength(1000).WithMessage("Đường dẫn video không vượt quá 1000 ký tự.");
        RuleFor(r => r.DocumentUrl).MaximumLength(1000).WithMessage("Đường dẫn tài liệu không vượt quá 1000 ký tự.")
            .Must(url => VideoLinks.IsGoogleDocument(url!)).When(r => !string.IsNullOrWhiteSpace(r.DocumentUrl))
            .WithErrorCode("INVALID_DOCUMENT_URL").WithMessage(VideoLinks.DocumentUrlMessage);
        RuleFor(r => r.HomeworkUrl).MaximumLength(1000).WithMessage("Đường dẫn bài tập về nhà không vượt quá 1000 ký tự.")
            .Must(url => VideoLinks.IsGoogleDocument(url!)).When(r => !string.IsNullOrWhiteSpace(r.HomeworkUrl))
            .WithErrorCode("INVALID_HOMEWORK_URL").WithMessage(VideoLinks.HomeworkUrlMessage);
        RuleFor(r => r.Description).MaximumLength(4000).WithMessage("Mô tả không vượt quá 4000 ký tự.");
        RuleFor(r => r.ClassroomIds).Must(ids => ids!.Count <= VideoLesson.MaxClassrooms).When(r => r.ClassroomIds is not null)
            .WithMessage($"Mỗi bài giảng gắn tối đa {VideoLesson.MaxClassrooms} lớp.");
        RuleFor(r => r.PracticeExamIds).Must(ids => ids!.Count <= VideoLesson.MaxPracticeExams).When(r => r.PracticeExamIds is not null)
            .WithErrorCode("TOO_MANY_PRACTICE_EXAMS").WithMessage($"Mỗi bài giảng gắn tối đa {VideoLesson.MaxPracticeExams} đề luyện.");
        RuleFor(r => r.DurationMinutes).GreaterThanOrEqualTo(0).When(r => r.DurationMinutes.HasValue)
            .WithMessage("Thời lượng video phải lớn hơn hoặc bằng 0.");
    }
}

public sealed class UpdateVideoRequestValidator : AbstractValidator<UpdateVideoRequest>
{
    public UpdateVideoRequestValidator()
    {
        RuleFor(r => r.Title).NotEmpty().WithMessage("Tiêu đề video không được để trống.")
            .MaximumLength(250).WithMessage("Tiêu đề không vượt quá 250 ký tự.");
        RuleFor(r => r.VideoUrl).NotEmpty().WithMessage("Đường dẫn video không được để trống.")
            .MaximumLength(1000).WithMessage("Đường dẫn video không vượt quá 1000 ký tự.");
        RuleFor(r => r.DocumentUrl).MaximumLength(1000).WithMessage("Đường dẫn tài liệu không vượt quá 1000 ký tự.")
            .Must(url => VideoLinks.IsGoogleDocument(url!)).When(r => !string.IsNullOrWhiteSpace(r.DocumentUrl))
            .WithErrorCode("INVALID_DOCUMENT_URL").WithMessage(VideoLinks.DocumentUrlMessage);
        RuleFor(r => r.HomeworkUrl).MaximumLength(1000).WithMessage("Đường dẫn bài tập về nhà không vượt quá 1000 ký tự.")
            .Must(url => VideoLinks.IsGoogleDocument(url!)).When(r => !string.IsNullOrWhiteSpace(r.HomeworkUrl))
            .WithErrorCode("INVALID_HOMEWORK_URL").WithMessage(VideoLinks.HomeworkUrlMessage);
        RuleFor(r => r.Description).MaximumLength(4000).WithMessage("Mô tả không vượt quá 4000 ký tự.");
        RuleFor(r => r.ClassroomIds).Must(ids => ids!.Count <= VideoLesson.MaxClassrooms).When(r => r.ClassroomIds is not null)
            .WithMessage($"Mỗi bài giảng gắn tối đa {VideoLesson.MaxClassrooms} lớp.");
        RuleFor(r => r.PracticeExamIds).Must(ids => ids!.Count <= VideoLesson.MaxPracticeExams).When(r => r.PracticeExamIds is not null)
            .WithErrorCode("TOO_MANY_PRACTICE_EXAMS").WithMessage($"Mỗi bài giảng gắn tối đa {VideoLesson.MaxPracticeExams} đề luyện.");
        RuleFor(r => r.DurationMinutes).GreaterThanOrEqualTo(0).When(r => r.DurationMinutes.HasValue)
            .WithMessage("Thời lượng video phải lớn hơn hoặc bằng 0.");
        RuleFor(r => r.RowVersion).NotEmpty().WithMessage("Thiếu rowVersion.");
    }
}

/// <summary>Tài liệu đi kèm bài giảng phải là link Google Drive / Docs (trình duyệt chỉ cho nhúng các trang này, xem CSP frame-src).</summary>
public static class VideoLinks
{
    public const string HomeworkUrlMessage =
        "Link bài tập về nhà phải là file PDF trên Google Drive (https://drive.google.com/file/d/...) hoặc Google Docs, chia sẻ \"Bất kỳ ai có đường liên kết\".";

    public const string DocumentUrlMessage =
        "Link tài liệu phải là link Google Drive (https://drive.google.com/file/d/...) hoặc Google Docs, chia sẻ \"Bất kỳ ai có đường liên kết\".";

    public static bool IsGoogleDocument(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host is "drive.google.com" or "docs.google.com";
}
