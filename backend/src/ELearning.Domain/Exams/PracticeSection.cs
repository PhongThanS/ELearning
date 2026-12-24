using ELearning.Domain.Common;

namespace ELearning.Domain.Exams;

/// <summary>
/// Một mục của Phòng luyện (D-49), ví dụ "Toán 12", "HSA". Quản trị chọn đề cho từng mục và sắp thứ tự.
/// Mục chỉ quyết định đề HIỆN ở đâu; quyền thấy / làm đề vẫn theo đề (AccessMode, gán đề — D-10).
/// Một đề có thể nằm ở nhiều mục.
/// </summary>
public sealed class PracticeSection : Entity, IHasRowVersion
{
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 500;
    public const int MaxSections = 100;
    public const int MaxExams = 500;

    private readonly List<PracticeSectionExam> _exams = [];

    private PracticeSection()
    {
    }

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    /// <summary>Mục cha (chỉ hai cấp): null = mục gốc; có giá trị = mục con của mục gốc đó, VD "Đề GK1" trong "Toán 10".</summary>
    public Guid? ParentId { get; private set; }

    /// <summary>Thứ tự của mục trên trang Phòng luyện (nhỏ đứng trước).</summary>
    public int SortOrder { get; private set; }

    /// <summary>Mục đang ẩn thì học viên không thấy mục và đề trong mục.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Tăng mỗi lần danh sách đề đổi, để RowVersion luôn đổi và hai người sửa cùng lúc bị báo xung đột.</summary>
    public int Revision { get; private set; }

    /// <summary>Trống ở các mục có sẵn do migration tạo.</summary>
    public Guid? CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<PracticeSectionExam> Exams => _exams;

    public static PracticeSection Create(string name, string? description, bool isActive, int sortOrder, Guid? parentId, Guid createdBy, DateTime now)
    {
        var section = new PracticeSection { SortOrder = sortOrder, ParentId = parentId, CreatedBy = createdBy, CreatedAt = now };
        section.Apply(name, description, isActive);
        return section;
    }

    public void Update(string name, string? description, bool isActive, Guid by, DateTime now)
    {
        Apply(name, description, isActive);
        Touch(by, now);
    }

    public void ChangeSortOrder(int sortOrder, Guid by, DateTime now)
    {
        if (SortOrder != sortOrder)
        {
            SortOrder = sortOrder;
            Touch(by, now);
        }
    }

    /// <summary>Thêm đề lên đầu mục (D-87), theo thứ tự truyền vào; đề đã có trong mục thì bỏ qua. Trả về id các đề vừa thêm.</summary>
    public IReadOnlyList<Guid> AddExams(IEnumerable<Guid> examIds, Guid by, DateTime now)
    {
        var present = _exams.Select(e => e.ExamId).ToHashSet();
        var added = examIds.Where(present.Add).ToList();
        if (added.Count == 0)
        {
            return added;
        }

        if (_exams.Count + added.Count > MaxExams)
        {
            throw new DomainException(DomainErrorCodes.InvalidPracticeSection, $"Mỗi mục chứa tối đa {MaxExams} đề.");
        }

        var ordered = Ordered();
        var links = added.Select(id => new PracticeSectionExam(Id, id, by, now)).ToList();
        _exams.AddRange(links);
        ordered.InsertRange(0, links);
        Renumber(ordered);
        Touch(by, now);
        return added;
    }

    /// <summary>Bỏ đề khỏi mục (đề không bị xóa). Trả về id các đề vừa bỏ.</summary>
    public IReadOnlyList<Guid> RemoveExams(IEnumerable<Guid> examIds, Guid by, DateTime now)
    {
        var targets = examIds.ToHashSet();
        var removed = _exams.Where(e => targets.Contains(e.ExamId)).Select(e => e.ExamId).ToList();
        if (removed.Count > 0)
        {
            _exams.RemoveAll(e => targets.Contains(e.ExamId));
            Renumber(Ordered());
            Touch(by, now);
        }

        return removed;
    }

    /// <summary>
    /// Chuyển một đề tới vị trí <paramref name="position"/> (tính từ 1; ngoài khoảng thì đưa về đầu / cuối).
    /// Đề không có trong mục → false.
    /// </summary>
    public bool MoveExam(Guid examId, int position, Guid by, DateTime now)
    {
        var ordered = Ordered();
        var link = ordered.Find(e => e.ExamId == examId);
        if (link is null)
        {
            return false;
        }

        var from = ordered.IndexOf(link);
        var to = Math.Clamp(position, 1, ordered.Count) - 1;
        if (from != to)
        {
            ordered.RemoveAt(from);
            ordered.Insert(to, link);
            Renumber(ordered);
            Touch(by, now);
        }

        return true;
    }

    private List<PracticeSectionExam> Ordered() => [.. _exams.OrderBy(e => e.SortOrder).ThenBy(e => e.ExamId)];

    private static void Renumber(List<PracticeSectionExam> ordered)
    {
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SetSortOrder(i);
        }
    }

    private void Apply(string name, string? description, bool isActive)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength)
        {
            throw new DomainException(DomainErrorCodes.InvalidPracticeSection, $"Tên mục từ 1 đến {MaxNameLength} ký tự.");
        }

        var note = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (note?.Length > MaxDescriptionLength)
        {
            throw new DomainException(DomainErrorCodes.InvalidPracticeSection, $"Mô tả tối đa {MaxDescriptionLength} ký tự.");
        }

        Name = trimmed;
        Description = note;
        IsActive = isActive;
    }

    private void Touch(Guid by, DateTime now)
    {
        Revision++;
        UpdatedBy = by;
        UpdatedAt = now;
    }
}

/// <summary>Một đề trong một mục của Phòng luyện.</summary>
public sealed class PracticeSectionExam
{
    private PracticeSectionExam()
    {
    }

    internal PracticeSectionExam(Guid sectionId, Guid examId, Guid addedBy, DateTime addedAt)
    {
        SectionId = sectionId;
        ExamId = examId;
        AddedBy = addedBy;
        AddedAt = addedAt;
    }

    public Guid SectionId { get; private set; }

    public Guid ExamId { get; private set; }

    public int SortOrder { get; private set; }

    public Guid? AddedBy { get; private set; }

    public DateTime AddedAt { get; private set; }

    internal void SetSortOrder(int sortOrder) => SortOrder = sortOrder;
}
