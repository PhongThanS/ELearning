using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Payroll;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>
/// Chấm công và bảng lương giáo viên theo tháng (D-57, docs/05-api.md mục 6.8d). Quản trị cần <c>Payroll.Manage</c>;
/// và phiên mở khóa bằng mật khẩu cấp 2 (D-67); giáo viên / trợ giảng chỉ xem phiếu lương của mình qua <c>/me</c>.
/// </summary>
[Route("api/payroll")]
public sealed class PayrollController(IPayrollService payroll, IPayrollLockService locks, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Đã đặt mật khẩu cấp 2 chưa (D-67).</summary>
    [HttpGet("lock")]
    [Authorize(Policies.SecondPassword)]
    [ProducesResponseType<ApiResponse<PayrollLockStatusDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> LockStatus(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await locks.GetStatusAsync(ct), TraceId));

    [HttpPost("lock/setup")]
    [Authorize(Policies.SecondPassword)]
    [ProducesResponseType<ApiResponse<PayrollUnlockDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetupLock(SetupPayrollPasswordRequest request, CancellationToken ct) =>
        ToResponse(await locks.SetupAsync(request, ct));

    [HttpPost("lock/unlock")]
    [Authorize(Policies.SecondPassword)]
    [ProducesResponseType<ApiResponse<PayrollUnlockDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Unlock(UnlockPayrollRequest request, CancellationToken ct) =>
        ToResponse(await locks.UnlockAsync(request, ct));

    [HttpPut("lock/password")]
    [Authorize(Policies.SecondPassword)]
    [ProducesResponseType<ApiResponse<PayrollUnlockDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ChangeLockPassword(ChangePayrollPasswordRequest request, CancellationToken ct) =>
        ToResponse(await locks.ChangeAsync(request, ct));

    /// <summary>Các quản trị khác đã đặt mật khẩu cấp 2 (để đặt lại cho người quên).</summary>
    [HttpGet("lock/users")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<IReadOnlyList<PayrollLockUserDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> LockUsers(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await locks.ListOtherUsersAsync(ct), TraceId));

    [HttpDelete("lock/users/{userId:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> ResetLock(Guid userId, CancellationToken ct)
    {
        var result = await locks.ResetAsync(userId, ct);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpGet("months/{year:int}/{month:int}")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<TimesheetMonthDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetMonth(int year, int month, CancellationToken ct) =>
        ToResponse(await payroll.GetMonthAsync(year, month, ct));

    [HttpPut("months/{year:int}/{month:int}/cells")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<SaveTimesheetCellsResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SaveCells(int year, int month, SaveTimesheetCellsRequest request, CancellationToken ct) =>
        ToResponse(await payroll.SaveCellsAsync(year, month, request, ct));

    [HttpPut("months/{year:int}/{month:int}/teachers/{teacherId:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<TimesheetAdjustmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateAdjustment(
        int year, int month, Guid teacherId, UpdateTimesheetAdjustmentRequest request, CancellationToken ct) =>
        ToResponse(await payroll.UpdateAdjustmentAsync(year, month, teacherId, request, ct));

    /// <summary>Xóa toàn bộ chấm công, dạy thay, thưởng của tháng (giữ đơn giá).</summary>
    [HttpDelete("months/{year:int}/{month:int}")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ClearMonth(int year, int month, CancellationToken ct) =>
        ToResponse(await payroll.ClearMonthAsync(year, month, ct));

    [HttpGet("months/{year:int}/{month:int}/summary")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<PayrollSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Summary(int year, int month, CancellationToken ct) =>
        ToResponse(await payroll.GetSummaryAsync(year, month, ct));

    [HttpGet("months/{year:int}/{month:int}/export")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    public async Task<ActionResult> Export(int year, int month, CancellationToken ct)
    {
        var result = await payroll.ExportAsync(year, month, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }

    [HttpPut("rates/{teacherId:guid}")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<PayrollTeacherDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateRate(Guid teacherId, UpdatePayRateRequest request, CancellationToken ct) =>
        ToResponse(await payroll.UpdateRateAsync(teacherId, request, ct));

    [HttpPut("defaults")]
    [HasPermission(Permissions.PayrollManage)]
    [RequirePayrollUnlock]
    [ProducesResponseType<ApiResponse<PayrollDefaultsDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateDefaults(UpdatePayrollDefaultsRequest request, CancellationToken ct) =>
        ToResponse(await payroll.UpdateDefaultsAsync(request, ct));

    /// <summary>Phiếu lương của chính mình (giáo viên / trợ giảng); người khác → 403.</summary>
    [HttpGet("me/{year:int}/{month:int}")]
    [Authorize]
    [ProducesResponseType<ApiResponse<MyPayslipDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Mine(int year, int month, CancellationToken ct) =>
        ToResponse(await payroll.GetMyPayslipAsync(currentUser.RequiredUserId, year, month, ct));

    /// <summary>Trợ giảng tự chấm công dòng của mình (ô của người khác không gửi được); người khác → 403.</summary>
    [HttpPut("me/{year:int}/{month:int}/cells")]
    [Authorize]
    [ProducesResponseType<ApiResponse<SaveTimesheetCellsResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SaveMyCells(int year, int month, SaveMyTimesheetCellsRequest request, CancellationToken ct) =>
        ToResponse(await payroll.SaveMyCellsAsync(currentUser.RequiredUserId, year, month, request, ct));

    /// <summary>Trợ giảng ghi chú tháng của mình (VD "7/12 làm thay ca Dung lớp 10T3"); người khác → 403.</summary>
    [HttpPut("me/{year:int}/{month:int}/note")]
    [Authorize]
    [ProducesResponseType<ApiResponse<TimesheetAdjustmentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateMyNote(int year, int month, UpdateMyTimesheetNoteRequest request, CancellationToken ct) =>
        ToResponse(await payroll.UpdateMyNoteAsync(currentUser.RequiredUserId, year, month, request, ct));
}

/// <summary>Thời khóa biểu giảng dạy (D-57). Xếp lịch cần <c>Timetable.Manage</c>; ai đăng nhập cũng xem được lịch của mình.</summary>
[Route("api/timetable")]
public sealed class TimetableController(ITimetableService timetable, IPayrollService payroll, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Thời khóa biểu của tuần chứa ngày <c>week</c> (mặc định tuần hiện tại).</summary>
    [HttpGet]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<TimetableDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get([FromQuery] DateOnly? week, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await timetable.GetAsync(week ?? timetable.CurrentWeek(), ct), TraceId));

    [HttpGet("staff")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<StaffDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Staff(CancellationToken ct) => Ok(ApiResponse.Ok(await payroll.ListStaffAsync(ct), TraceId));

    [HttpPost("slots")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<TimetableSlotDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Create(SaveTimetableSlotRequest request, CancellationToken ct) =>
        ToResponse(await timetable.CreateAsync(request, ct), StatusCodes.Status201Created);

    [HttpPut("slots/{id:guid}")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<TimetableSlotDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Update(Guid id, SaveTimetableSlotRequest request, CancellationToken ct) =>
        ToResponse(await timetable.UpdateAsync(id, request, ct));

    [HttpDelete("slots/{id:guid}")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await timetable.DeleteAsync(id, ct);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Khung giờ; khung bị bỏ thì các lớp xếp vào khung đó từ tuần <c>fromWeek</c> trở đi bị xóa (không truyền = mọi tuần).</summary>
    [HttpPut("shifts")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<TimetableShiftDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SaveShifts(SaveTimetableShiftsRequest request, [FromQuery] DateOnly? fromWeek, CancellationToken ct) =>
        ToResponse(await timetable.SaveShiftsAsync(request, fromWeek, ct));

    /// <summary>Các thứ và phòng; thứ / phòng bị bỏ thì các lớp ở đó từ tuần <c>fromWeek</c> trở đi bị xóa (không truyền = mọi tuần).</summary>
    [HttpPut("layout")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<TimetableLayoutDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SaveLayout(TimetableLayoutDto request, [FromQuery] DateOnly? fromWeek, CancellationToken ct) =>
        ToResponse(await timetable.SaveLayoutAsync(request, fromWeek, ct));

    /// <summary>Xóa hết các lớp đã xếp trong tuần <c>week</c> của một khối (không truyền <c>level</c> = mọi khối).</summary>
    [HttpDelete("slots")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Clear([FromQuery] DateOnly week, [FromQuery] SchoolLevel? level, CancellationToken ct) =>
        ToResponse(await timetable.ClearAsync(week, level, ct));

    /// <summary>Tuần này / tuần sau còn trống thì chép lịch tuần gần nhất (D-88). Trả về số lớp đã chép.</summary>
    [HttpPost("start-week")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> StartWeek([FromQuery] DateOnly week, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await timetable.StartWeekAsync(week, ct), TraceId));

    /// <summary>Sao chép lịch tuần <c>fromWeek</c> sang <c>toWeek</c>; lịch sẵn có của khối đó ở tuần đích bị thay.</summary>
    [HttpPost("copy-week")]
    [HasPermission(Permissions.TimetableManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CopyWeek(CopyTimetableWeekRequest request, CancellationToken ct) =>
        ToResponse(await timetable.CopyWeekAsync(request, ct));

    /// <summary>Lịch dạy của chính mình (đứng lớp hoặc trợ giảng) trong tuần <c>week</c>.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<ApiResponse<TimetableDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Mine([FromQuery] DateOnly? week, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await timetable.GetMineAsync(currentUser.RequiredUserId, week ?? timetable.CurrentWeek(), ct), TraceId));
}
