using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Shared.Paging;
using FluentValidation;

namespace ELearning.Application.PracticeRoom;

/// <summary>Một mục của Phòng luyện nhìn từ trang quản lý (D-49).</summary>
public sealed record PracticeSectionDto(
    Guid Id, string Name, string? Description, bool IsActive, int SortOrder, int ExamCount, string RowVersion, Guid? ParentId = null);

/// <summary>
/// Một đề trong trang quản lý Phòng luyện (đề trong mục, hoặc đề để chọn thêm). Chỉ metadata, không có câu hỏi / đáp án.
/// Added: đã có trong mục đang xem; Position: vị trí trong mục (từ 1); OtherSections: tên các mục khác đang chứa đề.
/// </summary>
public sealed record PracticeRoomExamDto(
    Guid ExamId,
    string Code,
    string Name,
    ExamKind Kind,
    ExamStatus Status,
    AccessMode AccessMode,
    int AssignmentCount,
    string? CategoryName,
    DateTime? StartAt,
    DateTime? EndAt,
    bool Added,
    int? Position,
    IReadOnlyList<string> OtherSections,
    string? Slug = null);

/// <summary>ParentId: tạo mục con của một mục gốc; bỏ trống = mục gốc.</summary>
public sealed record CreatePracticeSectionRequest(string Name, string? Description, bool IsActive = true, Guid? ParentId = null);

public sealed record UpdatePracticeSectionRequest(string Name, string? Description, bool IsActive, string RowVersion);


/// <summary>Thứ tự mới của các mục cùng cấp: mọi mục gốc (ParentId null) hoặc mọi mục con của một mục gốc.</summary>
public sealed record ReorderPracticeSectionsRequest(IReadOnlyList<Guid> SectionIds, Guid? ParentId = null);

public sealed record PracticeSectionExamIdsRequest(IReadOnlyList<Guid> ExamIds);

/// <summary>Vị trí mới (từ 1) của một đề trong mục.</summary>
public sealed record MovePracticeSectionExamRequest(int Position);

/// <summary>Changed: số đề vừa thêm / bỏ; ExamCount: số đề còn trong mục.</summary>
public sealed record PracticeSectionChangeDto(int Changed, int ExamCount);

public sealed record PracticeSectionExamQuery : PageRequest
{
    public string? Keyword { get; init; }
}

public sealed record PracticeRoomCandidateQuery : PageRequest
{
    public string? Keyword { get; init; }

    public ExamKind? Kind { get; init; }

    /// <summary>PUBLISHED hoặc CLOSED; đề nháp không bao giờ nằm trong danh sách chọn.</summary>
    public ExamStatus? Status { get; init; }

    /// <summary>Chuyên đề của đề, gồm cả chuyên đề con (D-32).</summary>
    public Guid? CategoryId { get; init; }

    /// <summary>Ẩn đề đã có trong mục này.</summary>
    public bool HideAdded { get; init; }

    /// <summary>Chỉ đề chưa nằm trong mục nào.</summary>
    public bool Unplaced { get; init; }
}

internal sealed class CreatePracticeSectionRequestValidator : AbstractValidator<CreatePracticeSectionRequest>
{
    public CreatePracticeSectionRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().WithErrorCode("NAME_REQUIRED").WithMessage("Vui lòng nhập tên mục.")
            .MaximumLength(PracticeSection.MaxNameLength);
        RuleFor(r => r.Description).MaximumLength(PracticeSection.MaxDescriptionLength);
    }
}

internal sealed class UpdatePracticeSectionRequestValidator : AbstractValidator<UpdatePracticeSectionRequest>
{
    public UpdatePracticeSectionRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().WithErrorCode("NAME_REQUIRED").WithMessage("Vui lòng nhập tên mục.")
            .MaximumLength(PracticeSection.MaxNameLength);
        RuleFor(r => r.Description).MaximumLength(PracticeSection.MaxDescriptionLength);
        RuleFor(r => r.RowVersion).NotEmpty().WithErrorCode("ROWVERSION_REQUIRED").WithMessage("Thiếu rowVersion.");
    }
}

internal sealed class PracticeSectionExamIdsRequestValidator : AbstractValidator<PracticeSectionExamIdsRequest>
{
    public const int MaxItems = 100;

    public PracticeSectionExamIdsRequestValidator()
    {
        RuleFor(r => r.ExamIds).NotEmpty().WithErrorCode("EXAMS_REQUIRED").WithMessage("Chưa chọn đề nào.")
            .Must(ids => ids is null || ids.Count <= MaxItems).WithErrorCode("TOO_MANY_EXAMS")
            .WithMessage($"Mỗi lần tối đa {MaxItems} đề.");
    }
}
