using System.Globalization;
using ELearning.Domain.Common;
using ELearning.Domain.Enums;

namespace ELearning.Domain.Payroll;

/// <summary>
/// Đơn giá lương của một giáo viên / trợ giảng (D-57): 1 ca chính (THCS, THPT, dạy thay) và 1 ca tăng cường.
/// Chưa có dòng nào thì dùng đơn giá mặc định của hệ thống.
/// </summary>
public sealed class TeacherPayRate
{
    public const int MaxTitleLength = 100;
    public const int MaxNoteLength = 500;
    public const decimal MaxRate = 100_000_000m;

    private TeacherPayRate()
    {
    }

    public TeacherPayRate(Guid teacherId)
    {
        TeacherId = teacherId;
    }

    public Guid TeacherId { get; private set; }

    /// <summary>Lương 1 ca chính (VNĐ), dùng cho ca THCS, ca THPT và dạy thay.</summary>
    public decimal MainRate { get; private set; }

    /// <summary>Lương 1 ca tăng cường (VNĐ).</summary>
    public decimal TcRate { get; private set; }

    /// <summary>Lương cứng (VNĐ / tháng), cộng thẳng vào thực lĩnh mỗi tháng, không phụ thuộc số ca.</summary>
    public decimal BaseSalary { get; private set; }

    /// <summary>Chức danh hiển thị trên bảng lương (VD "Giáo viên", "Trợ giảng").</summary>
    public string? Title { get; private set; }

    public string? Note { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public void Update(decimal mainRate, decimal tcRate, decimal baseSalary, string? title, string? note, Guid updatedBy, DateTime now)
    {
        MainRate = decimal.Round(mainRate, 0);
        TcRate = decimal.Round(tcRate, 0);
        BaseSalary = decimal.Round(baseSalary, 0);
        Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }
}

/// <summary>
/// Một ô chấm công: số ca của một giáo viên trong một ngày ở một bảng (THCS / THPT / Tăng cường).
/// Giá trị là số ca (VD "1", "1.5"), <c>X</c> = nghỉ phép, hoặc <c>TC</c> = 1 ca tăng cường ghi ngay ở bảng THCS / THPT.
/// </summary>
public sealed class TimesheetEntry : Entity
{
    public const string Leave = "X";
    public const string InlineTc = "TC";
    public const decimal MaxShiftsPerDay = 10m;

    private TimesheetEntry()
    {
    }

    public TimesheetEntry(Guid teacherId, DateOnly workDate, TimesheetSheet sheet, string value, Guid updatedBy, DateTime now)
    {
        TeacherId = teacherId;
        WorkDate = workDate;
        Sheet = sheet;
        SetValue(value, updatedBy, now);
    }

    public Guid TeacherId { get; private set; }

    public DateOnly WorkDate { get; private set; }

    public TimesheetSheet Sheet { get; private set; }

    /// <summary>Giá trị đã chuẩn hóa: số ca dạng "1.5", "X" hoặc "TC".</summary>
    public string Value { get; private set; } = null!;

    public Guid UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public void SetValue(string value, Guid updatedBy, DateTime now)
    {
        Value = Normalize(value, Sheet) ?? throw new DomainException(DomainErrorCodes.InvalidTimesheet, $"Giá trị chấm công \"{value}\" không hợp lệ.");
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }

    /// <summary>Số ca tính lương của ô (X, TC → null).</summary>
    public decimal? Shifts => decimal.TryParse(Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>
    /// Chuẩn hóa giá trị người dùng gõ: "1,5" / "1.5" → "1.5"; "x" → "X"; "tc" → "TC" (chỉ ở bảng THCS / THPT).
    /// Trả null nếu không hợp lệ (âm, quá <see cref="MaxShiftsPerDay"/>, quá 2 chữ số thập phân, chữ lạ).
    /// </summary>
    public static string? Normalize(string? raw, TimesheetSheet sheet)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (string.Equals(text, Leave, StringComparison.OrdinalIgnoreCase))
        {
            return Leave;
        }

        if (string.Equals(text, InlineTc, StringComparison.OrdinalIgnoreCase))
        {
            return sheet == TimesheetSheet.Tc ? null : InlineTc;
        }

        if (!decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var shifts)
            || shifts < 0 || shifts > MaxShiftsPerDay || decimal.Round(shifts, 2) != shifts)
        {
            return null;
        }

        return shifts.ToString("0.##", CultureInfo.InvariantCulture);
    }
}

/// <summary>Số liệu theo tháng của một giáo viên (D-57): số ca dạy thay, thưởng, ghi chú.</summary>
public sealed class TimesheetMonth
{
    public const int MaxNoteLength = 500;
    public const decimal MaxSubstituteShifts = 300m;
    public const decimal MaxBonus = 1_000_000_000m;

    private TimesheetMonth()
    {
    }

    public TimesheetMonth(Guid teacherId, int year, int month)
    {
        TeacherId = teacherId;
        Year = year;
        Month = month;
    }

    public Guid TeacherId { get; private set; }

    public int Year { get; private set; }

    public int Month { get; private set; }

    /// <summary>Số ca dạy thay trong tháng (tính theo đơn giá ca chính).</summary>
    public decimal SubstituteShifts { get; private set; }

    /// <summary>Thưởng (VNĐ); số âm = khấu trừ.</summary>
    public decimal Bonus { get; private set; }

    public string? Note { get; private set; }

    public Guid UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public void Update(decimal substituteShifts, decimal bonus, string? note, Guid updatedBy, DateTime now)
    {
        SubstituteShifts = decimal.Round(substituteShifts, 2);
        Bonus = decimal.Round(bonus, 0);
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }
}

/// <summary>
/// Một ca trong thời khóa biểu tuần (D-57): thứ × ca × phòng, 1 giáo viên đứng lớp + tối đa 2 trợ giảng.
/// </summary>
public sealed class TimetableSlot : Entity
{
    public const int MaxTextLength = 100;
    public const int MaxRoomLength = 50;
    public const int MaxShiftCodeLength = 30;

    private TimetableSlot()
    {
    }

    public TimetableSlot(Guid createdBy, DateTime now)
    {
        CreatedBy = createdBy;
        CreatedAt = now;
    }

    /// <summary>Thứ 2 của tuần chứa lớp này: mỗi tuần một thời khóa biểu riêng.</summary>
    public DateOnly WeekStart { get; private set; }

    /// <summary>1 = Thứ 2 … 6 = Thứ 7, 7 = Chủ nhật.</summary>
    public int DayOfWeek { get; private set; }

    public string ShiftCode { get; private set; } = null!;

    public SchoolLevel Level { get; private set; }

    /// <summary>Ca tăng cường của khối.</summary>
    public bool IsTc { get; private set; }

    public string? Subject { get; private set; }

    public string ClassName { get; private set; } = null!;

    public string? Room { get; private set; }

    public Guid? TeacherId { get; private set; }

    public Guid? Assistant1Id { get; private set; }

    public Guid? Assistant2Id { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    /// <summary>Mọi người được xếp trong ca (giáo viên + trợ giảng).</summary>
    public IEnumerable<Guid> StaffIds =>
        new[] { TeacherId, Assistant1Id, Assistant2Id }.Where(id => id.HasValue).Select(id => id!.Value);

    public void Set(
        DateOnly weekStart, int dayOfWeek, string shiftCode, SchoolLevel level, bool isTc, string? subject, string className, string? room,
        Guid? teacherId, Guid? assistant1Id, Guid? assistant2Id, Guid by, DateTime now)
    {
        WeekStart = weekStart;
        DayOfWeek = dayOfWeek;
        ShiftCode = shiftCode.Trim();
        Level = level;
        IsTc = isTc;
        Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();
        ClassName = className.Trim();
        Room = string.IsNullOrWhiteSpace(room) ? null : room.Trim();
        TeacherId = teacherId;
        Assistant1Id = assistant1Id;
        Assistant2Id = assistant2Id;
        UpdatedBy = by;
        UpdatedAt = now;
    }
}
