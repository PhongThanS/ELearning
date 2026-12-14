using System.Text.RegularExpressions;
using ELearning.Domain.Common;
using ELearning.Domain.Questions;

namespace ELearning.Domain.Videos;

/// <summary>
/// Video bài giảng / tài liệu học tập (chỉ lưu link nhúng như YouTube, Vimeo, hoặc URL trực tiếp).
/// Mỗi bài có thể kèm một tài liệu PDF trên Google Drive (<see cref="DocumentUrl"/>): có cả hai thì xem song song
/// video và tài liệu. Phân loại theo Chuyên đề (Category); giới hạn người xem theo một hoặc nhiều Lớp học
/// (<see cref="Classrooms"/>; không gắn lớp nào = bài giảng chung, mọi học viên xem được).
/// </summary>
public sealed class VideoLesson : Entity, IHasRowVersion
{
    public const int MaxTitleLength = 250;
    public const int MaxUrlLength = 1000;
    public const int MaxDescriptionLength = 4000;
    public const int MaxClassrooms = 200;
    public const int MaxPracticeExams = 20;

    private static readonly Regex YoutubeRegex = new(
        @"(?:youtu\.be\/|youtube\.com\/(?:embed\/|v\/|watch\?v=|watch\?.*[&?]v=|shorts\/|live\/))([\w-]{11})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly List<VideoLessonClassroom> _classrooms = [];

    private readonly List<VideoLessonPracticeExam> _practiceExams = [];

    private VideoLesson()
    {
    }

    public VideoLesson(
        string title,
        string videoUrl,
        string? documentUrl,
        string? description,
        Guid? categoryId,
        IEnumerable<Guid> classroomIds,
        int? durationMinutes,
        int displayOrder,
        Guid createdBy,
        DateTime createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoUrl);

        Title = title.Trim();
        VideoUrl = videoUrl.Trim();
        DocumentUrl = string.IsNullOrWhiteSpace(documentUrl) ? null : documentUrl.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        CategoryId = categoryId;
        SetClassrooms(classroomIds);
        DurationMinutes = durationMinutes;
        DisplayOrder = displayOrder;
        IsActive = true;
        CreatedBy = createdBy;
        CreatedAt = createdAt;

        ApplyYoutubeExtraction();
    }

    public string Title { get; private set; } = null!;

    public string VideoUrl { get; private set; } = null!;

    /// <summary>Tài liệu đi kèm (PDF trên Google Drive / Google Docs), xem song song với video.</summary>
    public string? DocumentUrl { get; private set; }

    /// <summary>ID video YouTube (11 ký tự) để sinh iframe nhúng trực tiếp trên web.</summary>
    public string? YoutubeVideoId { get; private set; }

    /// <summary>Ảnh thumbnail xem trước video (tự động lấy từ YouTube nếu có).</summary>
    public string? ThumbnailUrl { get; private set; }

    public string? Description { get; private set; }

    public Guid? CategoryId { get; private set; }

    public QuestionCategory? Category { get; private set; }

    /// <summary>
    /// Các đề luyện đi kèm bài giảng (D-38, D-66): học viên bấm "Luyện đề" ở video, chọn đề rồi được tự thêm vào đề đó.
    /// Chỉ nhận đề loại PRACTICE (kiểm tra ở VideoService); rỗng = video không có đề luyện.
    /// </summary>
    public IReadOnlyCollection<VideoLessonPracticeExam> PracticeExams => _practiceExams;

    /// <summary>Bài tập về nhà (D-39): link PDF trên Google Drive / Docs, học viên bấm "Bài tập về nhà" để mở.</summary>
    public string? HomeworkUrl { get; private set; }

    /// <summary>Các lớp được xem bài giảng; rỗng = bài giảng chung.</summary>
    public IReadOnlyCollection<VideoLessonClassroom> Classrooms => _classrooms;

    public int? DurationMinutes { get; private set; }

    public int DisplayOrder { get; private set; }

    public bool IsActive { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Thay toàn bộ danh sách đề luyện, giữ thứ tự truyền vào (bỏ trùng).</summary>
    public void SetPracticeExams(IEnumerable<Guid> examIds)
    {
        var target = examIds.Distinct().ToList();
        _practiceExams.RemoveAll(p => !target.Contains(p.ExamId));
        for (var order = 0; order < target.Count; order++)
        {
            var existing = _practiceExams.Find(p => p.ExamId == target[order]);
            if (existing is null)
            {
                _practiceExams.Add(new VideoLessonPracticeExam(Id, target[order], order));
            }
            else
            {
                existing.MoveTo(order);
            }
        }
    }

    public void SetHomework(string? homeworkUrl) =>
        HomeworkUrl = string.IsNullOrWhiteSpace(homeworkUrl) ? null : homeworkUrl.Trim();

    public void Update(
        string title,
        string videoUrl,
        string? documentUrl,
        string? description,
        Guid? categoryId,
        IEnumerable<Guid> classroomIds,
        int? durationMinutes,
        int displayOrder,
        bool isActive,
        Guid updatedBy,
        DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoUrl);

        Title = title.Trim();
        VideoUrl = videoUrl.Trim();
        DocumentUrl = string.IsNullOrWhiteSpace(documentUrl) ? null : documentUrl.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        CategoryId = categoryId;
        SetClassrooms(classroomIds);
        DurationMinutes = durationMinutes;
        DisplayOrder = displayOrder;
        IsActive = isActive;
        UpdatedBy = updatedBy;
        UpdatedAt = now;

        ApplyYoutubeExtraction();
    }

    /// <summary>Thay toàn bộ danh sách lớp được xem (bỏ trùng); trả về true nếu có thay đổi.</summary>
    public bool SetClassrooms(IEnumerable<Guid> classroomIds)
    {
        var target = classroomIds.Distinct().ToHashSet();
        var removed = _classrooms.RemoveAll(c => !target.Contains(c.ClassroomId));
        var added = 0;
        foreach (var classroomId in target.Where(id => _classrooms.TrueForAll(c => c.ClassroomId != id)))
        {
            _classrooms.Add(new VideoLessonClassroom(Id, classroomId));
            added++;
        }

        return removed + added > 0;
    }

    public void SetActive(bool isActive, Guid updatedBy, DateTime now)
    {
        IsActive = isActive;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Mã video YouTube (11 ký tự) từ link watch / youtu.be / embed / shorts / live, hoặc chính mã đó; null nếu không phải YouTube.</summary>
    public static string? TryExtractYoutubeId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var trimmed = url.Trim();
        var match = YoutubeRegex.Match(trimmed);
        if (match.Success)
        {
            return match.Groups[1].Value;
        }

        return IsYoutubeVideoId(trimmed) ? trimmed : null;
    }

    public static bool IsYoutubeVideoId(string value) => value.Length == 11 && Regex.IsMatch(value, @"^[\w-]{11}$");

    public static string YoutubeThumbnail(string videoId) => $"https://img.youtube.com/vi/{videoId}/hqdefault.jpg";

    private void ApplyYoutubeExtraction()
    {
        YoutubeVideoId = TryExtractYoutubeId(VideoUrl);
        ThumbnailUrl = YoutubeVideoId is null ? null : YoutubeThumbnail(YoutubeVideoId);
        if (YoutubeVideoId is not null && VideoUrl == YoutubeVideoId)
        {
            VideoUrl = $"https://www.youtube.com/watch?v={YoutubeVideoId}";
        }
    }
}
