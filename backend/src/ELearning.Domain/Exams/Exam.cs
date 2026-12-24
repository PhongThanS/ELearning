using ELearning.Domain.Common;
using ELearning.Domain.Enums;

namespace ELearning.Domain.Exams;

/// <summary>Thông tin đề sửa được (kể cả sau publish, có audit — D-03). CategoryId: chuyên đề của đề (D-30), có thể trống.</summary>
public sealed record ExamDetails(
    string Name,
    string? Description,
    string? Instructions,
    DateTime? StartAt,
    DateTime? EndAt,
    int MaxAttempts,
    AccessMode AccessMode,
    RetakeScoringPolicy RetakeScoringPolicy,
    Guid? CategoryId = null,
    ExamKind Kind = ExamKind.Graded);

/// <summary>
/// Đề thi: metadata, lịch thi, số lượt, quyền dự thi (docs/02-nghiep-vu.md mục 4).
/// Trạng thái: DRAFT → PUBLISHED ⇄ CLOSED (D-04).
/// </summary>
public sealed class Exam : Entity, IHasRowVersion
{
    public const int MinAttempts = 1;
    public const int MaxAttemptsLimit = 50;

    private readonly List<ExamVersion> _versions = [];
    private readonly List<ExamAssignment> _assignments = [];

    private Exam()
    {
    }

    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    /// <summary>
    /// Địa chỉ trang đề theo tên (D-91), đặt một lần khi phát hành lần đầu nên đổi tên không làm hỏng link đã gửi.
    /// Null: đề chưa từng phát hành hoặc đề luyện cá nhân. Không cấp quyền xem đề.
    /// </summary>
    public string? Slug { get; private set; }

    /// <summary>Dạng chữ thường của <see cref="Slug"/>, duy nhất, dùng để tra.</summary>
    public string? NormalizedSlug { get; private set; }

    public string? Description { get; private set; }

    public string? Instructions { get; private set; }

    /// <summary>
    /// Chuyên đề của đề (D-30). Có chuyên đề thì mọi câu hỏi trong đề (câu cố định, quy tắc ngẫu nhiên, ma trận) phải
    /// thuộc chuyên đề này; trống thì không giới hạn. Ứng dụng kiểm tra khi thêm câu và khi đổi chuyên đề.
    /// </summary>
    public Guid? CategoryId { get; private set; }

    /// <summary>Đề tính điểm hoặc đề luyện (D-33). Đề luyện: làm lại không giới hạn (bỏ qua MaxAttempts), không tính giờ.</summary>
    public ExamKind Kind { get; private set; }

    public bool IsPractice => Kind == ExamKind.Practice;

    /// <summary>
    /// Khác null: đề luyện cá nhân do hệ thống sinh từ câu làm sai (D-64, D-68). Chỉ học viên này thấy;
    /// không hiện ở danh sách đề của quản trị và không tính vào thống kê.
    /// </summary>
    public Guid? OwnerUserId { get; private set; }

    /// <summary>Câu snapshot (ExamQuestions.Id) đã làm sai mà đề cá nhân được sinh ra từ đó. Không có FK.</summary>
    public Guid? SourceExamQuestionId { get; private set; }

    /// <summary>Lượt thi mà đề gộp "luyện câu sai" được sinh ra từ đó (D-68). Không có FK.</summary>
    public Guid? SourceAttemptId { get; private set; }

    public ExamStatus Status { get; private set; }

    public DateTime? StartAt { get; private set; }

    public DateTime? EndAt { get; private set; }

    public int MaxAttempts { get; private set; }

    public AccessMode AccessMode { get; private set; }

    public RetakeScoringPolicy RetakeScoringPolicy { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public DateTime? ClosedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<ExamVersion> Versions => _versions;

    public IReadOnlyCollection<ExamAssignment> Assignments => _assignments;

    /// <summary>Tạo đề DRAFT kèm version 1 DRAFT.</summary>
    public static Exam Create(string code, ExamDetails details, VersionSettings settings, Guid createdBy, DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var exam = new Exam
        {
            Code = code.Trim(),
            Status = ExamStatus.Draft,
            CreatedBy = createdBy,
            CreatedAt = now,
        };
        exam.ApplyDetails(details);
        // Đề luyện không chấm tay tự luận (D-80)
        var versionSettings = exam.IsPractice ? settings with { EssayGradingMode = EssayGradingMode.None } : settings;
        exam._versions.Add(ExamVersion.CreateDraft(exam.Id, 1, versionSettings, createdBy, now));
        return exam;
    }

    /// <summary>Đề luyện cá nhân (D-64): DRAFT kèm version 1, chủ đề là học viên <paramref name="ownerUserId"/>.</summary>
    public static Exam CreatePersonalPractice(
        string code, string name, VersionSettings settings, Guid ownerUserId, DateTime now,
        Guid? sourceExamQuestionId = null, Guid? sourceAttemptId = null)
    {
        var details = new ExamDetails(
            name, null, null, null, null, 1, AccessMode.Assigned, RetakeScoringPolicy.Highest, Kind: ExamKind.Practice);
        var exam = Create(code, details, settings, ownerUserId, now);
        exam.OwnerUserId = ownerUserId;
        exam.SourceExamQuestionId = sourceExamQuestionId;
        exam.SourceAttemptId = sourceAttemptId;
        return exam;
    }

    /// <summary>Đổi chế độ người được thi (công khai / chỉ người được gán).</summary>
    public void ChangeAccessMode(AccessMode accessMode, Guid updatedBy, DateTime now)
    {
        AccessMode = accessMode;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Cập nhật thông tin đề. Phải nạp <see cref="Versions"/> khi đổi loại đề: bản nháp của đề luyện không chấm tay tự luận (D-80).</summary>
    public void UpdateDetails(ExamDetails details, Guid updatedBy, DateTime now)
    {
        ApplyDetails(details);
        if (IsPractice)
        {
            _versions.Find(v => v.IsDraft)?.DisableEssayGrading();
        }

        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Chỉ đổi được mã khi đề chưa từng publish.</summary>
    public void ChangeCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        EnsureStatus(ExamStatus.Draft, "Chỉ đổi được mã khi đề chưa từng publish.");
        Code = code.Trim();
    }

    public void MarkPublished(Guid updatedBy, DateTime now)
    {
        if (Status == ExamStatus.Draft)
        {
            Status = ExamStatus.Published;
        }

        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Đặt địa chỉ theo tên (D-91); đã có thì không đổi được. Không tính là sửa đề nên giữ nguyên UpdatedAt.</summary>
    public void SetSlug(string slug)
    {
        if (!ExamSlug.IsValid(slug))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Địa chỉ đề không hợp lệ.");
        }

        if (Slug is not null || OwnerUserId is not null || Status == ExamStatus.Draft)
        {
            throw new DomainException(DomainErrorCodes.InvalidStateTransition, "Chỉ đặt địa chỉ một lần cho đề đã phát hành, trừ đề luyện cá nhân.");
        }

        Slug = slug;
        NormalizedSlug = ExamSlug.Normalize(slug);
    }

    public void Close(Guid updatedBy, DateTime now)
    {
        EnsureStatus(ExamStatus.Published, "Chỉ đóng được đề đang mở.");
        Status = ExamStatus.Closed;
        ClosedAt = now;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    public void Reopen(Guid updatedBy, DateTime now)
    {
        EnsureStatus(ExamStatus.Closed, "Chỉ mở lại được đề đã đóng.");
        Status = ExamStatus.Published;
        ClosedAt = null;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Thay toàn bộ danh sách gán; trả về true nếu có thay đổi.</summary>
    public bool SetAssignments(
        IReadOnlyCollection<Guid> groupIds, IReadOnlyCollection<Guid> userIds, Guid by, DateTime now, IReadOnlyCollection<Guid>? classroomIds = null)
    {
        var targetGroups = groupIds.ToHashSet();
        var targetUsers = userIds.ToHashSet();
        var targetClasses = (classroomIds ?? []).ToHashSet();
        var removed = _assignments.RemoveAll(a =>
            (a.GroupId is { } g && !targetGroups.Contains(g))
            || (a.UserId is { } u && !targetUsers.Contains(u))
            || (a.ClassroomId is { } c && !targetClasses.Contains(c)));

        var added = 0;
        foreach (var classroomId in targetClasses.Where(c => _assignments.TrueForAll(a => a.ClassroomId != c)))
        {
            _assignments.Add(ExamAssignment.ForClassroom(Id, classroomId, by, now));
            added++;
        }

        foreach (var groupId in targetGroups.Where(g => _assignments.TrueForAll(a => a.GroupId != g)))
        {
            _assignments.Add(ExamAssignment.ForGroup(Id, groupId, by, now));
            added++;
        }

        foreach (var userId in targetUsers.Where(u => _assignments.TrueForAll(a => a.UserId != u)))
        {
            _assignments.Add(ExamAssignment.ForUser(Id, userId, by, now));
            added++;
        }

        return removed + added > 0;
    }

    /// <summary>Gán một lớp (D-78); false nếu lớp đã được gán (cài đặt của dòng đó giữ nguyên).</summary>
    public bool AssignClassroom(Guid classroomId, Guid by, DateTime now)
    {
        if (_assignments.Exists(a => a.ClassroomId == classroomId))
        {
            return false;
        }

        _assignments.Add(ExamAssignment.ForClassroom(Id, classroomId, by, now));
        return true;
    }

    /// <summary>Gán trực tiếp một người (D-78); false nếu người đó đã được gán.</summary>
    public bool AssignUser(Guid userId, Guid by, DateTime now)
    {
        if (_assignments.Exists(a => a.UserId == userId))
        {
            return false;
        }

        _assignments.Add(ExamAssignment.ForUser(Id, userId, by, now));
        return true;
    }

    public bool Unassign(ExamAssignment assignment) => _assignments.Remove(assignment);

    /// <summary>Giờ đóng riêng phải sau giờ mở và không muộn hơn giờ đóng chung (D-78).</summary>
    public bool AcceptsCloseAt(DateTime closeAt) =>
        (StartAt is not { } start || closeAt > start) && (EndAt is not { } end || closeAt <= end);

    /// <summary>
    /// Giờ đóng của một học viên (D-78); null = không giới hạn. Dòng gán trực tiếp có giờ thì dùng giờ đó, không thì giờ muộn nhất
    /// trong các lớp đang hoạt động được gán (lớp để trống tính bằng giờ chung), không thuộc lớp nào thì giờ chung. Không vượt giờ chung.
    /// Đề công khai chỉ theo giờ chung.
    /// </summary>
    public DateTime? CloseAtFor(DateTime? directCloseAt, IReadOnlyCollection<DateTime?> classCloseAts)
    {
        if (AccessMode == AccessMode.Public)
        {
            return EndAt;
        }

        if (directCloseAt is not null)
        {
            return Cap(directCloseAt);
        }

        return classCloseAts.Count == 0 ? EndAt : Latest(classCloseAts.Select(Cap));
    }

    /// <summary>
    /// Giờ đóng cuối của đề (D-78): muộn nhất trong giờ đóng của mọi dòng gán còn hiệu lực; null = còn dòng không có giờ đóng.
    /// Chỉ dùng để quyết định khi nào mở đáp án theo "sau khi đóng đề".
    /// </summary>
    /// <param name="rowCloseAts">Giờ đóng của từng dòng gán, đã bỏ lớp và nhóm đã tắt.</param>
    public DateTime? LastCloseAt(IReadOnlyCollection<DateTime?> rowCloseAts) =>
        AccessMode == AccessMode.Public || rowCloseAts.Count == 0 ? EndAt : Latest(rowCloseAts.Select(Cap));

    private DateTime? Cap(DateTime? closeAt) =>
        closeAt is null || (EndAt is { } end && end < closeAt) ? EndAt : closeAt;

    private static DateTime? Latest(IEnumerable<DateTime?> times)
    {
        var all = times.ToList();
        return all.Contains(null) ? null : all.Max();
    }

    private void ApplyDetails(ExamDetails details)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(details.Name);
        if (details.MaxAttempts is < MinAttempts or > MaxAttemptsLimit)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Số lượt thi phải từ {MinAttempts} đến {MaxAttemptsLimit}.");
        }

        if (details.StartAt is { } start && details.EndAt is { } end && start >= end)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Thời điểm bắt đầu phải trước thời điểm kết thúc.");
        }

        Name = details.Name.Trim();
        Description = string.IsNullOrWhiteSpace(details.Description) ? null : details.Description.Trim();
        Instructions = string.IsNullOrWhiteSpace(details.Instructions) ? null : details.Instructions.Trim();
        StartAt = details.StartAt;
        EndAt = details.EndAt;
        MaxAttempts = details.MaxAttempts;
        AccessMode = details.AccessMode;
        RetakeScoringPolicy = details.RetakeScoringPolicy;
        CategoryId = details.CategoryId;
        Kind = details.Kind;
    }

    private void EnsureStatus(ExamStatus expected, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(DomainErrorCodes.InvalidStateTransition, message);
        }
    }
}

/// <summary>Gán đề cho một nhóm, một người hoặc một lớp (đúng một trong ba), kèm cài đặt riêng của dòng đó (D-78).</summary>
public sealed class ExamAssignment : Entity, IHasRowVersion
{
    public const int MaxNoteLength = 500;

    private ExamAssignment()
    {
    }

    public Guid ExamId { get; private set; }

    public Guid? GroupId { get; private set; }

    public Guid? UserId { get; private set; }

    /// <summary>Gán cho lớp học (D-28): mọi học viên đang thuộc lớp (lớp đang hoạt động) thấy đề.</summary>
    public Guid? ClassroomId { get; private set; }

    /// <summary>
    /// Chính sách xem lại bài và đáp án riêng của lớp (D-65) hoặc của học viên (D-78); null = theo đề. Không có ở dòng gán nhóm.
    /// </summary>
    public ReviewPolicy? ReviewPolicy { get; private set; }

    /// <summary>Giờ đóng riêng (D-78); null = không đặt riêng. Giờ hiệu lực tính bằng <see cref="Exam.CloseAtFor"/>.</summary>
    public DateTime? CloseAt { get; private set; }

    /// <summary>Ghi chú cho học viên được gán trực tiếp (D-78).</summary>
    public string? Note { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>Đặt giờ đóng, quyền xem lại, ghi chú của dòng gán lớp / học viên; null = bỏ cài đặt riêng.</summary>
    public void Configure(DateTime? closeAt, ReviewPolicy? reviewPolicy, string? note)
    {
        if (GroupId is not null || (note is not null && UserId is null))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Dòng gán này không nhận cài đặt riêng.");
        }

        CloseAt = closeAt;
        ReviewPolicy = reviewPolicy;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    internal static ExamAssignment ForClassroom(Guid examId, Guid classroomId, Guid by, DateTime now) =>
        new() { ExamId = examId, ClassroomId = classroomId, CreatedBy = by, CreatedAt = now };

    internal static ExamAssignment ForGroup(Guid examId, Guid groupId, Guid by, DateTime now) =>
        new() { ExamId = examId, GroupId = groupId, CreatedBy = by, CreatedAt = now };

    internal static ExamAssignment ForUser(Guid examId, Guid userId, Guid by, DateTime now) =>
        new() { ExamId = examId, UserId = userId, CreatedBy = by, CreatedAt = now };
}

/// <summary>Cấp thêm lượt thi cho một học viên.</summary>
public sealed class ExamUserOverride
{
    private ExamUserOverride()
    {
    }

    public ExamUserOverride(Guid examId, Guid userId, int extraAttempts, string? note, Guid updatedBy, DateTime updatedAt)
    {
        ExamId = examId;
        UserId = userId;
        Set(extraAttempts, note, updatedBy, updatedAt);
    }

    public Guid ExamId { get; private set; }

    public Guid UserId { get; private set; }

    public int ExtraAttempts { get; private set; }

    public string? Note { get; private set; }

    public Guid UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public void Set(int extraAttempts, string? note, Guid updatedBy, DateTime updatedAt)
    {
        if (extraAttempts is < 0 or > Exam.MaxAttemptsLimit)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Số lượt cấp thêm phải từ 0 đến {Exam.MaxAttemptsLimit}.");
        }

        ExtraAttempts = extraAttempts;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt;
    }
}
