using ELearning.Domain.Enums;
using ELearning.Shared.Paging;

namespace ELearning.Application.Questions;

public enum QuestionPairStatus
{
    /// <summary>Chưa xử lý: cả hai câu đang bật, không cùng nhóm biến thể, chưa đánh dấu "không trùng" (hoặc dấu đã hết hiệu lực).</summary>
    Open = 1,

    /// <summary>Đã đánh dấu "không trùng" và nội dung hai câu chưa đổi.</summary>
    NotDuplicate = 2,

    /// <summary>Hai câu đang cùng nhóm biến thể.</summary>
    SameGroup = 3,
}

/// <summary>Bộ lọc màn "Rà câu trùng". Các tiêu chí về câu hỏi phải cùng khớp ở một câu; cặp hiện khi ít nhất một câu khớp.</summary>
public sealed record QuestionPairListQuery : PageRequest
{
    public const int DefaultMinSimilarity = 80;

    public QuestionPairStatus Status { get; init; } = QuestionPairStatus.Open;

    public QuestionMatchKind? Kind { get; init; }

    /// <summary>
    /// Chỉ áp cho loại SIMILAR, các loại khác nhận bằng so khớp chính xác nên luôn hiện. Bỏ trống: 80 với cặp chưa xử lý, không
    /// giới hạn với cặp đã xử lý.
    /// </summary>
    public int? MinSimilarity { get; init; }

    /// <summary>Gồm cả chuyên đề con.</summary>
    public Guid? CategoryId { get; init; }

    public QuestionType? QuestionType { get; init; }

    public Guid? QuestionSetId { get; init; }

    /// <summary>Mã hoặc nội dung.</summary>
    public string? Keyword { get; init; }
}

public sealed record PairedQuestionDto(
    Guid Id, string Code, string ContentPreview, QuestionType QuestionType, string? CategoryName, bool IsActive);

public sealed record QuestionPairDto(
    Guid Id, QuestionMatchKind Kind, int Similarity, QuestionImageCheck ImageCheck, PairedQuestionDto Left, PairedQuestionDto Right);

public sealed record ExamReferenceDto(Guid Id, string Name);

/// <summary>Các đề đang dùng câu, không tính đề luyện cá nhân (D-64).</summary>
/// <param name="DraftExams">Tối đa 10 đề có bản nháp chứa câu; tổng số ở <paramref name="DraftExamCount"/>.</param>
public sealed record QuestionUsageDto(IReadOnlyList<ExamReferenceDto> DraftExams, int DraftExamCount, int PublishedExamCount);

public sealed record QuestionPairSideDto(QuestionDetailDto Question, string? CreatedByName, QuestionUsageDto Usage);

public sealed record QuestionPairDetailDto(
    Guid Id, QuestionMatchKind Kind, int Similarity, QuestionImageCheck ImageCheck, QuestionPairSideDto Left, QuestionPairSideDto Right);

/// <summary>Tiến độ dò, chỉ tính câu đang bật; <c>OpenPairs</c> đếm như danh sách mặc định.</summary>
public sealed record QuestionPairProgressDto(int TotalQuestions, int ProcessedQuestions, int OpenPairs);

public sealed record DeactivatePairQuestionRequest(Guid QuestionId, string? LeftRowVersion, string? RightRowVersion);

public sealed record DismissPairRequest(string? LeftRowVersion, string? RightRowVersion);

/// <param name="Merge">Cho phép gộp khi hai câu đang ở hai nhóm khác nhau.</param>
public sealed record GroupVariantsRequest(IReadOnlyList<Guid>? QuestionIds, bool Merge = false);

public sealed record VariantGroupRefDto(Guid GroupId, int Size);

/// <param name="GroupId">Null khi câu không thuộc nhóm nào; khi đó danh sách rỗng.</param>
public sealed record VariantGroupDto(Guid? GroupId, int Size, IReadOnlyList<PairedQuestionDto> Questions);
