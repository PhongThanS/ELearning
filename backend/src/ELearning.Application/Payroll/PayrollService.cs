using System.Text.Json;
using ELearning.Application.Admin;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Domain.Payroll;
using ELearning.Domain.Settings;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Payroll;

public interface IPayrollService
{
    Task<Result<TimesheetMonthDto>> GetMonthAsync(int year, int month, CancellationToken ct);

    Task<Result<SaveTimesheetCellsResult>> SaveCellsAsync(int year, int month, SaveTimesheetCellsRequest request, CancellationToken ct);

    Task<Result<TimesheetAdjustmentDto>> UpdateAdjustmentAsync(
        int year, int month, Guid teacherId, UpdateTimesheetAdjustmentRequest request, CancellationToken ct);

    Task<Result<int>> ClearMonthAsync(int year, int month, CancellationToken ct);

    Task<Result<PayrollSummaryDto>> GetSummaryAsync(int year, int month, CancellationToken ct);

    Task<Result<ExportFile>> ExportAsync(int year, int month, CancellationToken ct);

    Task<Result<PayrollTeacherDto>> UpdateRateAsync(Guid teacherId, UpdatePayRateRequest request, CancellationToken ct);

    Task<PayrollDefaultsDto> GetDefaultsAsync(CancellationToken ct);

    Task<Result<PayrollDefaultsDto>> UpdateDefaultsAsync(UpdatePayrollDefaultsRequest request, CancellationToken ct);

    /// <summary>Phiếu lương của chính người đang đăng nhập (chỉ giáo viên / trợ giảng).</summary>
    Task<Result<MyPayslipDto>> GetMyPayslipAsync(Guid userId, int year, int month, CancellationToken ct);

    /// <summary>Trợ giảng tự chấm công dòng của chính mình; người không phải trợ giảng → 403.</summary>
    Task<Result<SaveTimesheetCellsResult>> SaveMyCellsAsync(Guid userId, int year, int month, SaveMyTimesheetCellsRequest request, CancellationToken ct);

    /// <summary>Trợ giảng ghi chú tháng của chính mình (không đổi dạy thay / thưởng).</summary>
    Task<Result<TimesheetAdjustmentDto>> UpdateMyNoteAsync(Guid userId, int year, int month, UpdateMyTimesheetNoteRequest request, CancellationToken ct);

    Task<IReadOnlyList<StaffDto>> ListStaffAsync(CancellationToken ct);
}

/// <summary>
/// Chấm công và tính lương giáo viên theo tháng (D-57, docs/02-nghiep-vu.md mục 5.4). Công thức giữ đúng bảng chấm công cũ:
/// Lương THCS = ca THCS × đơn giá ca chính; Lương THPT = (ca THPT + dạy thay) × đơn giá ca chính;
/// Lương TC = (ca bảng Tăng cường + số ô "TC") × đơn giá TC; Thực lĩnh = lương cứng + ba khoản + thưởng.
/// </summary>
internal sealed class PayrollService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    IPayrollExporter exporter,
    TimeProvider time) : IPayrollService
{
    public const string DefaultsSettingKey = "Payroll.DefaultRates";
    public const decimal FallbackMainRate = 300_000m;
    public const decimal FallbackTcRate = 350_000m;

    private static readonly string[] StaffRoleCodes = [Role.TeacherCode, Role.TeachingAssistantCode];

    private static readonly Error TeacherNotFound = Error.NotFound(ErrorCodes.UserNotFound, "Không tìm thấy giáo viên / trợ giảng.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result<TimesheetMonthDto>> GetMonthAsync(int year, int month, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        var (from, to) = Period(year, month);
        var defaults = await GetDefaultsAsync(ct);
        var teachers = await LoadTeachersAsync(year, month, defaults, ct);
        var cells = await db.TimesheetEntries.AsNoTracking()
            .Where(e => e.WorkDate >= from && e.WorkDate <= to)
            .OrderBy(e => e.WorkDate)
            .Select(e => new TimesheetCellDto(e.TeacherId, e.WorkDate, e.Sheet, e.Value))
            .ToListAsync(ct);
        var adjustments = await db.TimesheetMonths.AsNoTracking()
            .Where(m => m.Year == year && m.Month == month)
            .Select(m => new TimesheetAdjustmentDto(m.TeacherId, m.SubstituteShifts, m.Bonus, m.Note))
            .ToListAsync(ct);

        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => from.AddDays(i)).ToList();
        return new TimesheetMonthDto(year, month, days, teachers, cells, adjustments, defaults);
    }

    public async Task<Result<SaveTimesheetCellsResult>> SaveCellsAsync(
        int year, int month, SaveTimesheetCellsRequest request, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        var inputs = request.Cells ?? [];
        if (inputs.Count == 0)
        {
            return new SaveTimesheetCellsResult(0, []);
        }

        if (inputs.Count > SaveTimesheetCellsRequest.MaxCells)
        {
            return Error.Validation("TOO_MANY_CELLS", $"Mỗi lần lưu tối đa {SaveTimesheetCellsRequest.MaxCells} ô.", "cells");
        }

        var (from, to) = Period(year, month);
        var staff = await StaffIdsAsync(ct);
        var errors = new List<Error>();
        var normalized = new List<(TimesheetCellInput Input, string? Value)>();
        foreach (var (cell, i) in inputs.Select((c, i) => (c, i)))
        {
            if (cell.Date < from || cell.Date > to)
            {
                errors.Add(Error.Validation("DATE_OUT_OF_PERIOD", $"Ngày {cell.Date:dd/MM/yyyy} không thuộc tháng {month}/{year}.", $"cells[{i}].date"));
                continue;
            }

            if (!Enum.IsDefined(cell.Sheet))
            {
                errors.Add(Error.Validation("SHEET_INVALID", "Bảng chấm công không hợp lệ.", $"cells[{i}].sheet"));
                continue;
            }

            if (!staff.Contains(cell.TeacherId))
            {
                errors.Add(Error.Validation("TEACHER_INVALID", "Người này không phải giáo viên / trợ giảng.", $"cells[{i}].teacherId"));
                continue;
            }

            var value = TimesheetEntry.Normalize(cell.Value, cell.Sheet);
            if (value is null && !string.IsNullOrWhiteSpace(cell.Value))
            {
                errors.Add(Error.Validation(
                    "VALUE_INVALID",
                    cell.Sheet == TimesheetSheet.Tc
                        ? $"\"{cell.Value}\" không hợp lệ: ghi số ca (0 – 10, VD 1 hoặc 1,5) hoặc x (nghỉ)."
                        : $"\"{cell.Value}\" không hợp lệ: ghi số ca (0 – 10, VD 1 hoặc 1,5), x (nghỉ) hoặc TC (1 ca tăng cường).",
                    $"cells[{i}].value"));
                continue;
            }

            normalized.Add((cell, value));
        }

        if (errors.Count > 0)
        {
            return Result<SaveTimesheetCellsResult>.Failure(errors);
        }

        // Một ô xuất hiện nhiều lần trong cùng lần lưu: lấy lần cuối
        var latest = normalized
            .GroupBy(x => (x.Input.TeacherId, x.Input.Date, x.Input.Sheet))
            .Select(g => g.Last())
            .ToList();
        var teacherIds = latest.Select(x => x.Input.TeacherId).Distinct().ToList();
        var existing = await db.TimesheetEntries
            .Where(e => teacherIds.Contains(e.TeacherId) && e.WorkDate >= from && e.WorkDate <= to)
            .ToListAsync(ct);
        var byKey = existing.ToDictionary(e => (e.TeacherId, e.WorkDate, e.Sheet));
        var userId = currentUser.RequiredUserId;
        var now = Now;
        var saved = new List<TimesheetCellDto>();
        foreach (var (input, value) in latest)
        {
            var key = (input.TeacherId, input.Date, input.Sheet);
            byKey.TryGetValue(key, out var entry);
            if (value is null)
            {
                if (entry is not null)
                {
                    db.TimesheetEntries.Remove(entry);
                }

                saved.Add(new TimesheetCellDto(input.TeacherId, input.Date, input.Sheet, string.Empty));
                continue;
            }

            if (entry is null)
            {
                db.TimesheetEntries.Add(new TimesheetEntry(input.TeacherId, input.Date, input.Sheet, value, userId, now));
            }
            else if (entry.Value != value)
            {
                entry.SetValue(value, userId, now);
            }

            saved.Add(new TimesheetCellDto(input.TeacherId, input.Date, input.Sheet, value));
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Hai người cùng ghi một ô mới cùng lúc: UQ_TimesheetEntries_Teacher_Date_Sheet → tải lại rồi lưu lại
            return Error.Conflict(ErrorCodes.ConcurrencyConflict, "Ô chấm công vừa được người khác cập nhật. Hãy tải lại trang.");
        }

        return new SaveTimesheetCellsResult(saved.Count, saved);
    }

    public async Task<Result<TimesheetAdjustmentDto>> UpdateAdjustmentAsync(
        int year, int month, Guid teacherId, UpdateTimesheetAdjustmentRequest request, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        if (!(await StaffIdsAsync(ct)).Contains(teacherId))
        {
            return TeacherNotFound;
        }

        if (request.SubstituteShifts < 0 || request.SubstituteShifts > TimesheetMonth.MaxSubstituteShifts)
        {
            return Error.Validation("SUBSTITUTE_INVALID", $"Số ca dạy thay từ 0 đến {TimesheetMonth.MaxSubstituteShifts}.", "substituteShifts");
        }

        if (Math.Abs(request.Bonus) > TimesheetMonth.MaxBonus)
        {
            return Error.Validation("BONUS_INVALID", "Số tiền thưởng không hợp lệ.", "bonus");
        }

        if (request.Note?.Length > TimesheetMonth.MaxNoteLength)
        {
            return Error.Validation("NOTE_TOO_LONG", $"Ghi chú tối đa {TimesheetMonth.MaxNoteLength} ký tự.", "note");
        }

        var row = await db.TimesheetMonths.SingleOrDefaultAsync(m => m.TeacherId == teacherId && m.Year == year && m.Month == month, ct);
        if (row is null)
        {
            row = new TimesheetMonth(teacherId, year, month);
            db.TimesheetMonths.Add(row);
        }

        row.Update(request.SubstituteShifts, request.Bonus, request.Note, currentUser.RequiredUserId, Now);
        await db.SaveChangesAsync(ct);
        return new TimesheetAdjustmentDto(row.TeacherId, row.SubstituteShifts, row.Bonus, row.Note);
    }

    public async Task<Result<int>> ClearMonthAsync(int year, int month, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        var (from, to) = Period(year, month);
        var deleted = await db.TimesheetEntries.Where(e => e.WorkDate >= from && e.WorkDate <= to).ExecuteDeleteAsync(ct);
        deleted += await db.TimesheetMonths.Where(m => m.Year == year && m.Month == month).ExecuteDeleteAsync(ct);
        audit.Write(AuditActions.TimesheetMonthCleared, "TimesheetMonth", newValue: new { year, month, deleted });
        await db.SaveChangesAsync(ct);
        return deleted;
    }

    public async Task<Result<PayrollSummaryDto>> GetSummaryAsync(int year, int month, CancellationToken ct)
    {
        var sheet = await GetMonthAsync(year, month, ct);
        return sheet.IsFailure ? Result<PayrollSummaryDto>.Failure(sheet.Errors) : BuildSummary(sheet.Value);
    }

    public async Task<Result<ExportFile>> ExportAsync(int year, int month, CancellationToken ct)
    {
        var sheet = await GetMonthAsync(year, month, ct);
        if (sheet.IsFailure)
        {
            return Result<ExportFile>.Failure(sheet.Errors);
        }

        var content = exporter.Export(BuildSummary(sheet.Value), sheet.Value);
        return new ExportFile(
            $"bang-luong-giao-vien-{year}-{month:00}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            content);
    }

    public async Task<Result<PayrollTeacherDto>> UpdateRateAsync(Guid teacherId, UpdatePayRateRequest request, CancellationToken ct)
    {
        if (ValidateRates(request.MainRate, request.TcRate) is { } invalid)
        {
            return invalid;
        }

        if (request.BaseSalary < 0 || request.BaseSalary > TeacherPayRate.MaxRate)
        {
            return Error.Validation("BASE_SALARY_INVALID", "Lương cứng phải từ 0 đến 100.000.000 đ.", "baseSalary");
        }

        if (request.Title?.Length > TeacherPayRate.MaxTitleLength || request.Note?.Length > TeacherPayRate.MaxNoteLength)
        {
            return Error.Validation("TEXT_TOO_LONG", "Chức danh tối đa 100 ký tự, ghi chú tối đa 500 ký tự.", "note");
        }

        var user = await db.Users.AsNoTracking().Where(u => u.Id == teacherId).Select(u => new { u.Id, u.UserName, u.FullName, u.IsActive })
            .SingleOrDefaultAsync(ct);
        if (user is null || !(await StaffIdsAsync(ct)).Contains(teacherId))
        {
            return TeacherNotFound;
        }

        var rate = await db.TeacherPayRates.SingleOrDefaultAsync(r => r.TeacherId == teacherId, ct);
        var old = rate is null ? null : new { rate.MainRate, rate.TcRate, rate.BaseSalary };
        if (rate is null)
        {
            rate = new TeacherPayRate(teacherId);
            db.TeacherPayRates.Add(rate);
        }

        rate.Update(request.MainRate, request.TcRate, request.BaseSalary, request.Title, request.Note, currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.PayRateUpdated, "TeacherPayRate", teacherId, old, new { rate.MainRate, rate.TcRate, rate.BaseSalary });
        await db.SaveChangesAsync(ct);
        var roles = await RolesOfAsync([teacherId], ct);
        return new PayrollTeacherDto(
            user.Id, user.UserName, user.FullName, roles.GetValueOrDefault(user.Id, []), user.IsActive,
            rate.MainRate, rate.TcRate, rate.Title, rate.Note, true, rate.BaseSalary);
    }

    public async Task<PayrollDefaultsDto> GetDefaultsAsync(CancellationToken ct)
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == DefaultsSettingKey).Select(s => s.Value).SingleOrDefaultAsync(ct);
        if (raw is not null)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<PayrollDefaultsDto>(raw, JsonSerializerOptions.Web);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
            catch (JsonException)
            {
                // Giá trị hỏng: dùng mặc định
            }
        }

        return new PayrollDefaultsDto(FallbackMainRate, FallbackTcRate);
    }

    public async Task<Result<PayrollDefaultsDto>> UpdateDefaultsAsync(UpdatePayrollDefaultsRequest request, CancellationToken ct)
    {
        if (ValidateRates(request.MainRate, request.TcRate) is { } invalid)
        {
            return invalid;
        }

        var defaults = new PayrollDefaultsDto(decimal.Round(request.MainRate, 0), decimal.Round(request.TcRate, 0));
        var json = JsonSerializer.Serialize(defaults, JsonSerializerOptions.Web);
        var setting = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == DefaultsSettingKey, ct);
        var userId = currentUser.RequiredUserId;
        var now = Now;
        if (setting is null)
        {
            db.SystemSettings.Add(new SystemSetting(DefaultsSettingKey, json, "Đơn giá lương mặc định của giáo viên (D-57)", now, userId));
        }
        else
        {
            setting.UpdateValue(json, now, userId);
        }

        if (request.ApplyToAll)
        {
            // Ghi đè đơn giá riêng của mọi giáo viên / trợ giảng; giữ lương cứng, chức danh và ghi chú
            var staff = await StaffIdsAsync(ct);
            var rates = await db.TeacherPayRates.Where(r => staff.Contains(r.TeacherId)).ToDictionaryAsync(r => r.TeacherId, ct);
            foreach (var teacherId in staff)
            {
                if (!rates.TryGetValue(teacherId, out var rate))
                {
                    rate = new TeacherPayRate(teacherId);
                    db.TeacherPayRates.Add(rate);
                }

                rate.Update(defaults.MainRate, defaults.TcRate, rate.BaseSalary, rate.Title, rate.Note, userId, now);
            }
        }

        audit.Write(AuditActions.PayRateUpdated, "PayrollDefaults", newValue: new { defaults.MainRate, defaults.TcRate, request.ApplyToAll });
        await db.SaveChangesAsync(ct);
        return defaults;
    }

    public async Task<Result<MyPayslipDto>> GetMyPayslipAsync(Guid userId, int year, int month, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        if (!(await StaffIdsAsync(ct)).Contains(userId))
        {
            return Error.Forbidden("Chỉ giáo viên / trợ giảng mới có bảng lương.");
        }

        var sheet = (await GetMonthAsync(year, month, ct)).Value;
        var teacher = sheet.Teachers.Single(t => t.Id == userId);
        var cells = sheet.Cells.Where(c => c.TeacherId == userId).ToList();
        var payslip = Compute(teacher, cells, sheet.Adjustments.SingleOrDefault(a => a.TeacherId == userId));
        var days = cells.GroupBy(c => c.Date).OrderBy(g => g.Key)
            .Select(g => new PayslipDayDto(
                g.Key,
                g.SingleOrDefault(c => c.Sheet == TimesheetSheet.Thcs)?.Value,
                g.SingleOrDefault(c => c.Sheet == TimesheetSheet.Thpt)?.Value,
                g.SingleOrDefault(c => c.Sheet == TimesheetSheet.Tc)?.Value))
            .ToList();
        return new MyPayslipDto(year, month, payslip, days, teacher.Roles.Contains(Role.TeachingAssistantCode));
    }

    public async Task<Result<SaveTimesheetCellsResult>> SaveMyCellsAsync(
        Guid userId, int year, int month, SaveMyTimesheetCellsRequest request, CancellationToken ct)
    {
        if (!await IsAssistantAsync(userId, ct))
        {
            return Error.Forbidden("Chỉ trợ giảng mới tự chấm công được.");
        }

        // teacherId luôn là chính người đăng nhập: không sửa được dòng của người khác
        var cells = (request.Cells ?? []).Select(c => new TimesheetCellInput(userId, c.Date, c.Sheet, c.Value)).ToList();
        return await SaveCellsAsync(year, month, new SaveTimesheetCellsRequest(cells), ct);
    }

    public async Task<Result<TimesheetAdjustmentDto>> UpdateMyNoteAsync(
        Guid userId, int year, int month, UpdateMyTimesheetNoteRequest request, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        if (!await IsAssistantAsync(userId, ct))
        {
            return Error.Forbidden("Chỉ trợ giảng mới tự ghi chú chấm công được.");
        }

        if (request.Note?.Length > TimesheetMonth.MaxNoteLength)
        {
            return Error.Validation("NOTE_TOO_LONG", $"Ghi chú tối đa {TimesheetMonth.MaxNoteLength} ký tự.", "note");
        }

        var row = await db.TimesheetMonths.SingleOrDefaultAsync(m => m.TeacherId == userId && m.Year == year && m.Month == month, ct);
        if (row is null)
        {
            row = new TimesheetMonth(userId, year, month);
            db.TimesheetMonths.Add(row);
        }

        // Giữ nguyên dạy thay và thưởng do quản trị nhập
        row.Update(row.SubstituteShifts, row.Bonus, request.Note, userId, Now);
        await db.SaveChangesAsync(ct);
        return new TimesheetAdjustmentDto(row.TeacherId, row.SubstituteShifts, row.Bonus, row.Note);
    }

    public async Task<IReadOnlyList<StaffDto>> ListStaffAsync(CancellationToken ct)
    {
        var staff = await db.Users.AsNoTracking()
            .Where(u => u.IsActive && u.AnonymizedAt == null && StaffQuery().Contains(u.Id))
            .OrderBy(u => EF.Functions.Collate(u.FullName, VietnameseText.Collation))
            .Select(u => new { u.Id, u.UserName, u.FullName })
            .Take(500)
            .ToListAsync(ct);
        var roles = await RolesOfAsync(staff.Select(s => s.Id).ToList(), ct);
        return staff.Select(s => new StaffDto(s.Id, s.UserName, s.FullName, roles.GetValueOrDefault(s.Id, []))).ToList();
    }

    /// <summary>Lương một người trong tháng từ các ô chấm công, số liệu tháng và đơn giá (D-57).</summary>
    internal static PayslipDto Compute(PayrollTeacherDto teacher, IReadOnlyCollection<TimesheetCellDto> cells, TimesheetAdjustmentDto? adjustment)
    {
        decimal Sum(TimesheetSheet sheet) => cells.Where(c => c.Sheet == sheet)
            .Sum(c => decimal.TryParse(c.Value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0m);

        var thcs = Sum(TimesheetSheet.Thcs);
        var thpt = Sum(TimesheetSheet.Thpt);
        var inlineTc = cells.Count(c => c.Sheet != TimesheetSheet.Tc && c.Value == TimesheetEntry.InlineTc);
        var tc = Sum(TimesheetSheet.Tc) + inlineTc;
        var leaveDays = cells.Where(c => c.Value == TimesheetEntry.Leave).Select(c => c.Date).Distinct().Count();
        var substitute = adjustment?.SubstituteShifts ?? 0m;
        var bonus = adjustment?.Bonus ?? 0m;

        var thcsAmount = decimal.Round(thcs * teacher.MainRate, 0);
        var thptAmount = decimal.Round((thpt + substitute) * teacher.MainRate, 0);
        var tcAmount = decimal.Round(tc * teacher.TcRate, 0);
        return new PayslipDto(
            teacher.Id, teacher.UserName, teacher.FullName, teacher.Title,
            thcs, thpt, substitute, tc, leaveDays,
            teacher.MainRate, teacher.TcRate,
            thcsAmount, thptAmount, tcAmount, bonus,
            teacher.BaseSalary + thcsAmount + thptAmount + tcAmount + bonus,
            adjustment?.Note,
            teacher.BaseSalary);
    }

    private static PayrollSummaryDto BuildSummary(TimesheetMonthDto sheet)
    {
        var cellsByTeacher = sheet.Cells.ToLookup(c => c.TeacherId);
        var adjustments = sheet.Adjustments.ToDictionary(a => a.TeacherId);
        var rows = sheet.Teachers
            .Select(t => Compute(t, cellsByTeacher[t.Id].ToList(), adjustments.GetValueOrDefault(t.Id)))
            .ToList();
        return new PayrollSummaryDto(
            sheet.Year,
            sheet.Month,
            rows,
            rows.Sum(r => r.ThcsShifts + r.ThptShifts),
            rows.Sum(r => r.TcShifts),
            rows.Sum(r => r.SubstituteShifts),
            rows.Sum(r => r.Total));
    }

    /// <summary>
    /// Giáo viên của bảng tháng: mọi tài khoản đang hoạt động có vai trò Giáo viên / Trợ giảng, cộng người đã có chấm công
    /// trong tháng (VD đã khóa tài khoản) để không mất số liệu.
    /// </summary>
    private async Task<IReadOnlyList<PayrollTeacherDto>> LoadTeachersAsync(int year, int month, PayrollDefaultsDto defaults, CancellationToken ct)
    {
        var (from, to) = Period(year, month);
        var withData = db.TimesheetEntries.Where(e => e.WorkDate >= from && e.WorkDate <= to).Select(e => e.TeacherId)
            .Union(db.TimesheetMonths.Where(m => m.Year == year && m.Month == month).Select(m => m.TeacherId));
        var users = await db.Users.AsNoTracking()
            .Where(u => (u.IsActive && u.AnonymizedAt == null && StaffQuery().Contains(u.Id)) || withData.Contains(u.Id))
            .OrderBy(u => EF.Functions.Collate(u.FullName, VietnameseText.Collation))
            .Select(u => new { u.Id, u.UserName, u.FullName, u.IsActive })
            .Take(500)
            .ToListAsync(ct);
        var ids = users.Select(u => u.Id).ToList();
        var rates = await db.TeacherPayRates.AsNoTracking().Where(r => ids.Contains(r.TeacherId)).ToDictionaryAsync(r => r.TeacherId, ct);
        var roles = await RolesOfAsync(ids, ct);
        return users.Select(u =>
        {
            rates.TryGetValue(u.Id, out var rate);
            return new PayrollTeacherDto(
                u.Id, u.UserName, u.FullName, roles.GetValueOrDefault(u.Id, []), u.IsActive,
                rate?.MainRate ?? defaults.MainRate, rate?.TcRate ?? defaults.TcRate, rate?.Title, rate?.Note, rate is not null,
                rate?.BaseSalary ?? 0m);
        }).ToList();
    }

    private IQueryable<Guid> StaffQuery() =>
        db.UserRoles.Where(ur => db.Roles.Any(r => r.Id == ur.RoleId && StaffRoleCodes.Contains(r.Code))).Select(ur => ur.UserId);

    private async Task<HashSet<Guid>> StaffIdsAsync(CancellationToken ct) => [.. await StaffQuery().Distinct().ToListAsync(ct)];

    private Task<bool> IsAssistantAsync(Guid userId, CancellationToken ct) =>
        db.UserRoles.AnyAsync(
            ur => ur.UserId == userId && db.Roles.Any(r => r.Id == ur.RoleId && r.Code == Role.TeachingAssistantCode),
            ct);

    private async Task<Dictionary<Guid, IReadOnlyList<string>>> RolesOfAsync(List<Guid> userIds, CancellationToken ct)
    {
        var pairs = await db.UserRoles.AsNoTracking()
            .Where(ur => userIds.Contains(ur.UserId))
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Code })
            .ToListAsync(ct);
        return pairs.GroupBy(p => p.UserId).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(p => p.Code).Order().ToList());
    }

    private static (DateOnly From, DateOnly To) Period(int year, int month)
    {
        var from = new DateOnly(year, month, 1);
        return (from, from.AddMonths(1).AddDays(-1));
    }

    private static Error? ValidatePeriod(int year, int month) =>
        year is < 2000 or > 2100 || month is < 1 or > 12
            ? Error.Validation("PERIOD_INVALID", "Tháng không hợp lệ.", "month")
            : null;

    private static Error? ValidateRates(decimal mainRate, decimal tcRate) =>
        mainRate < 0 || tcRate < 0 || mainRate > TeacherPayRate.MaxRate || tcRate > TeacherPayRate.MaxRate
            ? Error.Validation("RATE_INVALID", "Đơn giá phải từ 0 đến 100.000.000 đ.", "mainRate")
            : null;
}
