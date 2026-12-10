using ELearning.Domain.Enums;

namespace ELearning.Application.Payroll;

/// <summary>Giáo viên / trợ giảng trong bảng chấm công, kèm đơn giá đang áp dụng (D-57).</summary>
public sealed record PayrollTeacherDto(
    Guid Id,
    string UserName,
    string FullName,
    IReadOnlyList<string> Roles,
    bool IsActive,
    decimal MainRate,
    decimal TcRate,
    string? Title,
    string? Note,
    bool HasCustomRate,
    decimal BaseSalary);

/// <summary>Đơn giá mặc định cho người chưa có đơn giá riêng.</summary>
public sealed record PayrollDefaultsDto(decimal MainRate, decimal TcRate);

public sealed record TimesheetCellDto(Guid TeacherId, DateOnly Date, TimesheetSheet Sheet, string Value);

/// <summary>Số liệu tháng của một giáo viên: dạy thay, thưởng, ghi chú.</summary>
public sealed record TimesheetAdjustmentDto(Guid TeacherId, decimal SubstituteShifts, decimal Bonus, string? Note);

/// <summary>Bảng chấm công một tháng: danh sách ngày, giáo viên, mọi ô đã ghi và số liệu tháng.</summary>
public sealed record TimesheetMonthDto(
    int Year,
    int Month,
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<PayrollTeacherDto> Teachers,
    IReadOnlyList<TimesheetCellDto> Cells,
    IReadOnlyList<TimesheetAdjustmentDto> Adjustments,
    PayrollDefaultsDto Defaults);

/// <summary>Một ô cần lưu; <c>Value</c> trống = xóa ô.</summary>
public sealed record TimesheetCellInput(Guid TeacherId, DateOnly Date, TimesheetSheet Sheet, string? Value);

public sealed record SaveTimesheetCellsRequest(IReadOnlyList<TimesheetCellInput> Cells)
{
    public const int MaxCells = 2000;
}

/// <summary>Kết quả lưu: các ô sau khi chuẩn hóa (VD "1,5" → "1.5", "x" → "X").</summary>
public sealed record SaveTimesheetCellsResult(int Saved, IReadOnlyList<TimesheetCellDto> Cells);

public sealed record UpdateTimesheetAdjustmentRequest(decimal SubstituteShifts, decimal Bonus, string? Note);

/// <summary>Bảng lương một người trong tháng (công thức theo D-57).</summary>
public sealed record PayslipDto(
    Guid TeacherId,
    string UserName,
    string FullName,
    string? Title,
    decimal ThcsShifts,
    decimal ThptShifts,
    decimal SubstituteShifts,
    decimal TcShifts,
    int LeaveDays,
    decimal MainRate,
    decimal TcRate,
    decimal ThcsAmount,
    decimal ThptAmount,
    decimal TcAmount,
    decimal Bonus,
    decimal Total,
    string? Note,
    decimal BaseSalary);

public sealed record PayrollSummaryDto(
    int Year,
    int Month,
    IReadOnlyList<PayslipDto> Rows,
    decimal TotalMainShifts,
    decimal TotalTcShifts,
    decimal TotalSubstituteShifts,
    decimal TotalPayroll);

/// <summary>Một ngày có chấm công trong phiếu lương cá nhân.</summary>
public sealed record PayslipDayDto(DateOnly Date, string? Thcs, string? Thpt, string? Tc);

/// <summary>
/// Phiếu lương cá nhân. <c>CanEdit</c> = người xem là trợ giảng: được tự chấm công dòng của mình và ghi chú tháng
/// (dạy thay, thưởng, đơn giá vẫn do quản trị nhập).
/// </summary>
public sealed record MyPayslipDto(int Year, int Month, PayslipDto Payslip, IReadOnlyList<PayslipDayDto> Days, bool CanEdit);

/// <summary>Một ô trợ giảng tự chấm cho chính mình; <c>Value</c> trống = xóa ô.</summary>
public sealed record MyTimesheetCellInput(DateOnly Date, TimesheetSheet Sheet, string? Value);

public sealed record SaveMyTimesheetCellsRequest(IReadOnlyList<MyTimesheetCellInput> Cells);

/// <summary>Ghi chú tháng của trợ giảng (VD "7/12 làm thay ca Dung lớp 10T3").</summary>
public sealed record UpdateMyTimesheetNoteRequest(string? Note);

/// <summary>Đơn giá riêng; <c>BaseSalary</c> = lương cứng / tháng (không gửi = 0).</summary>
public sealed record UpdatePayRateRequest(decimal MainRate, decimal TcRate, string? Title, string? Note, decimal BaseSalary = 0);

/// <summary>Đặt đơn giá mặc định và (nếu <c>ApplyToAll</c>) ghi đè đơn giá của mọi giáo viên.</summary>
public sealed record UpdatePayrollDefaultsRequest(decimal MainRate, decimal TcRate, bool ApplyToAll);

/// <summary>Nhân sự giảng dạy (giáo viên, trợ giảng) để chọn khi xếp thời khóa biểu.</summary>
public sealed record StaffDto(Guid Id, string UserName, string FullName, IReadOnlyList<string> Roles);

/// <summary>Một ca học trong ngày (cấu hình được), VD CA_SANG "Ca sáng" "08:00 – 11:00".</summary>
public sealed record TimetableShiftDto(string Code, string Label, string? Time);

public sealed record TimetableSlotDto(
    Guid Id,
    DateOnly WeekStart,
    int DayOfWeek,
    string ShiftCode,
    SchoolLevel Level,
    bool IsTc,
    string? Subject,
    string ClassName,
    string? Room,
    Guid? TeacherId,
    string? TeacherName,
    Guid? Assistant1Id,
    string? Assistant1Name,
    Guid? Assistant2Id,
    string? Assistant2Name);

/// <summary>Bố cục thời khóa biểu do người dùng tự tạo: các thứ trong tuần dùng đến và danh sách phòng của từng khối.</summary>
public sealed record TimetableLayoutDto(IReadOnlyList<int> Days, IReadOnlyList<string> ThcsRooms, IReadOnlyList<string> ThptRooms)
{
    public const int MaxRooms = 50;

    public static TimetableLayoutDto Empty { get; } = new([], [], []);

    public IReadOnlyList<string> RoomsOf(SchoolLevel level) => level == SchoolLevel.Thcs ? ThcsRooms : ThptRooms;
}

/// <summary>Thời khóa biểu của một tuần (<c>WeekStart</c> = Thứ 2).</summary>
public sealed record TimetableDto(DateOnly WeekStart, IReadOnlyList<TimetableShiftDto> Shifts, IReadOnlyList<TimetableSlotDto> Slots, TimetableLayoutDto Layout);

/// <summary>Sao chép lịch tuần <c>FromWeek</c> sang <c>ToWeek</c> (thay lịch sẵn có của tuần đích); <c>Level</c> null = mọi khối.</summary>
public sealed record CopyTimetableWeekRequest(DateOnly FromWeek, DateOnly ToWeek, SchoolLevel? Level);

public sealed record SaveTimetableSlotRequest(
    DateOnly WeekStart,
    int DayOfWeek,
    string ShiftCode,
    SchoolLevel Level,
    bool IsTc,
    string? Subject,
    string ClassName,
    string? Room,
    Guid? TeacherId,
    Guid? Assistant1Id,
    Guid? Assistant2Id);

public sealed record SaveTimetableShiftsRequest(IReadOnlyList<TimetableShiftDto> Shifts)
{
    public const int MaxShifts = 10;
}

/// <summary>Xuất bảng lương tháng ra Excel (Infrastructure, ClosedXML).</summary>
public interface IPayrollExporter
{
    byte[] Export(PayrollSummaryDto summary, TimesheetMonthDto month);
}
