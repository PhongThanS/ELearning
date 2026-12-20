using ELearning.Domain.Common;

namespace ELearning.Domain.Attendance;

/// <summary>Liên hệ phụ huynh của học sinh (D-31): một dòng mỗi học sinh, giáo viên cập nhật từ trang điểm danh.</summary>
public sealed class StudentContact
{
    public const int MaxParentNameLength = 200;
    public const int MaxPhoneLength = 20;

    private StudentContact()
    {
    }

    public StudentContact(Guid userId)
    {
        UserId = userId;
    }

    public Guid UserId { get; private set; }

    public string? ParentName { get; private set; }

    /// <summary>Số điện thoại phụ huynh (dùng cho nút gọi / Zalo).</summary>
    public string? ParentPhone { get; private set; }

    /// <summary>Số điện thoại của chính học sinh (D-43).</summary>
    public string? StudentPhone { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public void Update(string? parentName, string? parentPhone, string? studentPhone, Guid updatedBy, DateTime now)
    {
        ParentName = AttendanceSession.Clean(parentName, MaxParentNameLength);
        ParentPhone = CleanPhone(parentPhone);
        StudentPhone = CleanPhone(studentPhone);
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    private static string? CleanPhone(string? value)
    {
        var phone = AttendanceSession.Clean(value, MaxPhoneLength);
        if (phone is not null && !IsValidPhone(phone))
        {
            throw new DomainException(DomainErrorCodes.InvalidAttendance, "Số điện thoại chỉ gồm chữ số, dấu +, khoảng trắng, dấu chấm, gạch ngang.");
        }

        return phone;
    }

    public static bool IsValidPhone(string phone) =>
        phone.Length <= MaxPhoneLength && phone.Count(char.IsAsciiDigit) >= 8
        && phone.All(c => char.IsAsciiDigit(c) || c is '+' or ' ' or '.' or '-');
}

/// <summary>
/// Học sinh được trợ giảng đánh dấu "Cần chú ý" trong một lớp (D-73). Danh sách hiện ở trang Tổng quan cho tới khi bỏ đánh dấu.
/// Một dòng mỗi (lớp, học sinh); bỏ đánh dấu thì xóa dòng (cờ là trạng thái làm việc, không phải dữ liệu lịch sử; có audit).
/// </summary>
public sealed class AttentionFlag
{
    private AttentionFlag()
    {
    }

    public AttentionFlag(Guid classroomId, Guid studentId, Guid flaggedBy, DateTime flaggedAt)
    {
        ClassroomId = classroomId;
        StudentId = studentId;
        FlaggedBy = flaggedBy;
        FlaggedAt = flaggedAt;
    }

    public Guid ClassroomId { get; private set; }

    public Guid StudentId { get; private set; }

    public Guid FlaggedBy { get; private set; }

    public DateTime FlaggedAt { get; private set; }
}
