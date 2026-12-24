using System.Text.Json;
using System.Text.RegularExpressions;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Domain.Payroll;
using ELearning.Domain.Settings;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Payroll;

public interface ITimetableService
{
    /// <summary>Thời khóa biểu của tuần bắt đầu <paramref name="week"/> (Thứ 2).</summary>
    Task<TimetableDto> GetAsync(DateOnly week, CancellationToken ct);

    /// <summary>Thứ 2 của tuần hiện tại theo múi giờ nghiệp vụ.</summary>
    DateOnly CurrentWeek();

    /// <summary>Các ca có mặt người đang đăng nhập (giáo viên hoặc trợ giảng).</summary>
    Task<TimetableDto> GetMineAsync(Guid userId, DateOnly week, CancellationToken ct);

    Task<Result<TimetableSlotDto>> CreateAsync(SaveTimetableSlotRequest request, CancellationToken ct);

    Task<Result<TimetableSlotDto>> UpdateAsync(Guid id, SaveTimetableSlotRequest request, CancellationToken ct);

    Task<Result> DeleteAsync(Guid id, CancellationToken ct);

    /// <summary>Lưu khung giờ; khung bị bỏ thì xóa các lớp xếp vào khung đó từ tuần <paramref name="fromWeek"/> trở đi (null = mọi tuần).</summary>
    Task<Result<IReadOnlyList<TimetableShiftDto>>> SaveShiftsAsync(SaveTimetableShiftsRequest request, DateOnly? fromWeek, CancellationToken ct);

    /// <summary>Lưu các thứ và phòng; thứ / phòng bị bỏ thì xóa các lớp ở đó từ tuần <paramref name="fromWeek"/> trở đi (null = mọi tuần).</summary>
    Task<Result<TimetableLayoutDto>> SaveLayoutAsync(TimetableLayoutDto request, DateOnly? fromWeek, CancellationToken ct);

    /// <summary>Xóa hết các lớp đã xếp trong một tuần của một khối (null = mọi khối). Trả về số lớp đã xóa.</summary>
    Task<Result<int>> ClearAsync(DateOnly week, SchoolLevel? level, CancellationToken ct);

    /// <summary>
    /// Tuần này hoặc tuần sau còn trống và chưa từng được xếp / xóa thì chép lịch của tuần gần nhất có lịch (D-88).
    /// Trả về số lớp đã chép (0 = không làm gì).
    /// </summary>
    Task<int> StartWeekAsync(DateOnly week, CancellationToken ct);

    /// <summary>Sao chép lịch một tuần sang tuần khác (thay lịch sẵn có của khối đó ở tuần đích). Trả về số lớp đã chép.</summary>
    Task<Result<int>> CopyWeekAsync(CopyTimetableWeekRequest request, CancellationToken ct);
}

/// <summary>
/// Thời khóa biểu giảng dạy theo tuần (D-57): mỗi ca = thứ × ca học × phòng, 1 giáo viên đứng lớp + tối đa 2 trợ giảng.
/// Chặn trùng phòng cùng ca và một người bị xếp hai nơi cùng ca.
/// </summary>
internal sealed partial class TimetableService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    IPayrollService payroll,
    IAttemptLock uniqueErrors,
    TimeProvider time,
    IOptions<AppOptions> appOptions) : ITimetableService
{
    public const string ShiftsSettingKey = "Timetable.Shifts";
    public const string LayoutSettingKey = "Timetable.Layout";

    private static readonly Error SlotNotFound = Error.NotFound(ErrorCodes.NotFound, "Không tìm thấy ca trong thời khóa biểu.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private static readonly Error WeekInvalid = Error.Validation("WEEK_INVALID", "Tuần phải bắt đầu từ Thứ 2.", "weekStart");

    /// <summary>Thứ 2 của tuần chứa <paramref name="date"/>.</summary>
    public static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public DateOnly CurrentWeek()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone);
        return MondayOf(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime));
    }

    public async Task<TimetableDto> GetAsync(DateOnly week, CancellationToken ct)
    {
        week = MondayOf(week);
        return new(week, await LoadShiftsAsync(ct), await LoadSlotsAsync(week, null, ct), await LoadLayoutAsync(ct));
    }

    public async Task<TimetableDto> GetMineAsync(Guid userId, DateOnly week, CancellationToken ct)
    {
        week = MondayOf(week);
        return new(week, await LoadShiftsAsync(ct), await LoadSlotsAsync(week, userId, ct), await LoadLayoutAsync(ct));
    }

    private const int CarryOverWeeks = 8;

    public async Task<int> StartWeekAsync(DateOnly week, CancellationToken ct)
    {
        week = MondayOf(week);
        var current = CurrentWeek();
        if ((week != current && week != current.AddDays(7)) || await db.SystemSettings.AnyAsync(s => s.Key == WeekKey(week), ct))
        {
            return 0;
        }

        if (await db.TimetableSlots.AnyAsync(s => s.WeekStart == week, ct))
        {
            return 0;
        }

        var earliest = week.AddDays(-7 * CarryOverWeeks);
        var from = await db.TimetableSlots.Where(s => s.WeekStart < week && s.WeekStart >= earliest)
            .MaxAsync(s => (DateOnly?)s.WeekStart, ct);
        if (from is null)
        {
            return 0;
        }

        // Bỏ lớp ở thứ / phòng / khung giờ đã bị gỡ khỏi bố cục sau tuần nguồn
        var shifts = (await LoadShiftsAsync(ct)).Select(s => s.Code).ToHashSet();
        var layout = await LoadLayoutAsync(ct);
        var source = (await db.TimetableSlots.AsNoTracking().Where(s => s.WeekStart == from).ToListAsync(ct))
            .Where(s => layout.Days.Contains(s.DayOfWeek) && shifts.Contains(s.ShiftCode)
                && (string.IsNullOrEmpty(s.Room) || layout.RoomsOf(s.Level).Contains(s.Room, StringComparer.OrdinalIgnoreCase)))
            .ToList();
        if (source.Count == 0)
        {
            return 0;
        }

        foreach (var s in source)
        {
            var copy = new TimetableSlot(currentUser.RequiredUserId, Now);
            copy.Set(week, s.DayOfWeek, s.ShiftCode, s.Level, s.IsTc, s.Subject, s.ClassName, s.Room,
                s.TeacherId, s.Assistant1Id, s.Assistant2Id, currentUser.RequiredUserId, Now);
            db.TimetableSlots.Add(copy);
        }

        // Luôn thêm dòng đánh dấu, không kiểm trước: hai người cùng mở tuần thì khóa chính chặn người đến sau
        db.SystemSettings.Add(new SystemSetting(WeekKey(week), "true", WeekMarkDescription, Now, currentUser.RequiredUserId));
        audit.Write(AuditActions.TimetableChanged, "TimetableWeek", null,
            newValue: new { FromWeek = from, ToWeek = week, Copied = source.Count, Automatic = true });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (uniqueErrors.IsUniqueViolation(ex))
        {
            return 0; // Người khác vừa khởi tạo hoặc vừa xóa lịch tuần này
        }

        return source.Count;
    }

    private const string WeekMarkDescription = "Tuần thời khóa biểu đã khởi tạo (D-88)";

    private static string WeekKey(DateOnly week) => $"Timetable.Week.{week:yyyy-MM-dd}";

    /// <summary>
    /// Đánh dấu các tuần vừa bị xóa lớp để không tự chép lại (tuần đã qua không bao giờ tự chép nên bỏ qua).
    /// Nhiều lệnh xóa cùng tuần chạy song song đều phải thành công, nên dùng ON CONFLICT thay vì kiểm rồi mới thêm.
    /// Phải gọi trong transaction của lệnh xóa; các tuần theo thứ tự để không khóa chéo nhau.
    /// </summary>
    private async Task MarkWeeksStartedAsync(IEnumerable<DateOnly> weeks, CancellationToken ct)
    {
        var current = CurrentWeek();
        foreach (var week in weeks.Where(w => w >= current).Distinct().Order())
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "SystemSettings" ("Key", "Value", "Description", "UpdatedAt", "UpdatedBy")
                VALUES ({WeekKey(week)}, 'true', {WeekMarkDescription}, {Now}, {currentUser.RequiredUserId})
                ON CONFLICT ("Key") DO NOTHING
                """, ct);
        }
    }

    /// <summary>Lệnh xóa lớp: đánh dấu tuần và xóa trong một transaction; khối chạy lại được khi kết nối bị ngắt.</summary>
    private Task<T> RemoveInTransactionAsync<T>(Func<Task<T>> action, CancellationToken ct) =>
        db.InTransactionAsync(() =>
        {
            db.ChangeTracker.Clear();
            return action();
        }, ct);

    public async Task<Result<int>> CopyWeekAsync(CopyTimetableWeekRequest request, CancellationToken ct)
    {
        if (MondayOf(request.FromWeek) != request.FromWeek || MondayOf(request.ToWeek) != request.ToWeek)
        {
            return WeekInvalid;
        }

        if (request.FromWeek == request.ToWeek)
        {
            return Error.Validation("WEEK_SAME", "Tuần nguồn và tuần đích phải khác nhau.", "toWeek");
        }

        var level = request.Level;
        var source = await db.TimetableSlots.AsNoTracking()
            .Where(s => s.WeekStart == request.FromWeek && (level == null || s.Level == level)).ToListAsync(ct);
        if (source.Count == 0)
        {
            return Error.Validation("WEEK_EMPTY", "Tuần nguồn chưa có lớp nào để sao chép.", "fromWeek");
        }

        var target = await db.TimetableSlots.Where(s => s.WeekStart == request.ToWeek).ToListAsync(ct);
        var replaced = target.Where(s => level == null || s.Level == level).ToList();
        var kept = target.Except(replaced).ToList();

        // Lớp khác khối còn lại ở tuần đích có thể trùng phòng / người với lịch chép sang
        foreach (var s in source)
        {
            var sameTime = kept.Where(k => k.DayOfWeek == s.DayOfWeek && k.ShiftCode == s.ShiftCode).ToList();
            if ((!string.IsNullOrEmpty(s.Room) && sameTime.Any(k => string.Equals(k.Room, s.Room, StringComparison.OrdinalIgnoreCase)))
                || sameTime.SelectMany(k => k.StaffIds).Intersect(s.StaffIds).Any())
            {
                return Error.Conflict("COPY_CONFLICT", $"Lớp {s.ClassName} trùng phòng hoặc người với lịch khối khác ở tuần đích. Xóa hoặc sửa lịch tuần đích trước.");
            }
        }

        db.TimetableSlots.RemoveRange(replaced);
        foreach (var s in source)
        {
            var copy = new TimetableSlot(currentUser.RequiredUserId, Now);
            copy.Set(request.ToWeek, s.DayOfWeek, s.ShiftCode, s.Level, s.IsTc, s.Subject, s.ClassName, s.Room,
                s.TeacherId, s.Assistant1Id, s.Assistant2Id, currentUser.RequiredUserId, Now);
            db.TimetableSlots.Add(copy);
        }

        audit.Write(AuditActions.TimetableChanged, "TimetableWeek", null,
            newValue: new { request.FromWeek, request.ToWeek, request.Level, Copied = source.Count, Replaced = replaced.Count });
        await db.SaveChangesAsync(ct);
        return source.Count;
    }

    public async Task<Result<TimetableLayoutDto>> SaveLayoutAsync(TimetableLayoutDto request, DateOnly? fromWeek, CancellationToken ct)
    {
        var days = (request.Days ?? []).Distinct().Order().ToList();
        if (days.Any(d => d is < 1 or > 7))
        {
            return Error.Validation("DAY_INVALID", "Thứ trong tuần không hợp lệ.", "days");
        }

        static List<string> Clean(IReadOnlyList<string>? rooms) =>
            (rooms ?? []).Select(r => (r ?? string.Empty).Trim()).Where(r => r.Length > 0)
                .DistinctBy(r => r.ToUpperInvariant()).ToList();
        var thcs = Clean(request.ThcsRooms);
        var thpt = Clean(request.ThptRooms);
        if (thcs.Count > TimetableLayoutDto.MaxRooms || thpt.Count > TimetableLayoutDto.MaxRooms
            || thcs.Concat(thpt).Any(r => r.Length > TimetableSlot.MaxRoomLength))
        {
            return Error.Validation("ROOMS_INVALID", $"Mỗi khối tối đa {TimetableLayoutDto.MaxRooms} phòng, tên phòng tối đa 50 ký tự.", "rooms");
        }

        var layout = new TimetableLayoutDto(days, thcs, thpt);

        return await RemoveInTransactionAsync<Result<TimetableLayoutDto>>(async () =>
        {
            // Thứ / phòng bị bỏ: xóa các lớp đã xếp ở đó (người dùng đã xác nhận trên giao diện)
            var slots = await db.TimetableSlots.Where(s => fromWeek == null || s.WeekStart >= fromWeek).ToListAsync(ct);
            var removed = slots.Where(s => !days.Contains(s.DayOfWeek)
                || (!string.IsNullOrEmpty(s.Room) && !layout.RoomsOf(s.Level).Contains(s.Room, StringComparer.OrdinalIgnoreCase))).ToList();
            db.TimetableSlots.RemoveRange(removed);
            await MarkWeeksStartedAsync(removed.Select(s => s.WeekStart), ct);
            await SaveSettingAsync(LayoutSettingKey, layout, "Các thứ và phòng của thời khóa biểu (D-57)", ct);
            audit.Write(AuditActions.TimetableChanged, "TimetableLayout", null, newValue: new { layout, FromWeek = fromWeek, RemovedSlots = removed.Count });
            await db.SaveChangesAsync(ct);
            return layout;
        }, ct);
    }

    public async Task<Result<int>> ClearAsync(DateOnly week, SchoolLevel? level, CancellationToken ct)
    {
        if (MondayOf(week) != week)
        {
            return WeekInvalid;
        }

        return await RemoveInTransactionAsync<Result<int>>(async () =>
        {
            var slots = await db.TimetableSlots.Where(s => s.WeekStart == week && (level == null || s.Level == level)).ToListAsync(ct);
            db.TimetableSlots.RemoveRange(slots);
            await MarkWeeksStartedAsync([week], ct);
            audit.Write(AuditActions.TimetableChanged, nameof(TimetableSlot), null, oldValue: new { Week = week, Level = level, Cleared = slots.Count });
            await db.SaveChangesAsync(ct);
            return slots.Count;
        }, ct);
    }

    public async Task<Result<TimetableSlotDto>> CreateAsync(SaveTimetableSlotRequest request, CancellationToken ct)
    {
        if (await ValidateAsync(null, request, ct) is { } invalid)
        {
            return invalid;
        }

        var slot = new TimetableSlot(currentUser.RequiredUserId, Now);
        Apply(slot, request);
        db.TimetableSlots.Add(slot);
        await EnsureInLayoutAsync(request, ct);
        audit.Write(AuditActions.TimetableChanged, nameof(TimetableSlot), slot.Id, newValue: request);
        await db.SaveChangesAsync(ct);
        return (await LoadSlotsAsync(null, null, ct, slot.Id)).Single();
    }

    public async Task<Result<TimetableSlotDto>> UpdateAsync(Guid id, SaveTimetableSlotRequest request, CancellationToken ct)
    {
        var slot = await db.TimetableSlots.SingleOrDefaultAsync(s => s.Id == id, ct);
        if (slot is null)
        {
            return SlotNotFound;
        }

        if (await ValidateAsync(id, request, ct) is { } invalid)
        {
            return invalid;
        }

        Apply(slot, request);
        await EnsureInLayoutAsync(request, ct);
        audit.Write(AuditActions.TimetableChanged, nameof(TimetableSlot), slot.Id, newValue: request);
        await db.SaveChangesAsync(ct);
        return (await LoadSlotsAsync(null, null, ct, slot.Id)).Single();
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        return await RemoveInTransactionAsync<Result>(async () =>
        {
            var slot = await db.TimetableSlots.SingleOrDefaultAsync(s => s.Id == id, ct);
            if (slot is null)
            {
                return SlotNotFound;
            }

            db.TimetableSlots.Remove(slot);
            await MarkWeeksStartedAsync([slot.WeekStart], ct);
            audit.Write(AuditActions.TimetableChanged, nameof(TimetableSlot), id, oldValue: new { slot.DayOfWeek, slot.ShiftCode, slot.ClassName, slot.Room });
            await db.SaveChangesAsync(ct);
            return Result.Success();
        }, ct);
    }

    public async Task<Result<IReadOnlyList<TimetableShiftDto>>> SaveShiftsAsync(SaveTimetableShiftsRequest request, DateOnly? fromWeek, CancellationToken ct)
    {
        var shifts = (request.Shifts ?? []).Select(s => new TimetableShiftDto(
            (s.Code ?? string.Empty).Trim().ToUpperInvariant(), (s.Label ?? string.Empty).Trim(), string.IsNullOrWhiteSpace(s.Time) ? null : s.Time.Trim()))
            .ToList();
        if (shifts.Count > SaveTimetableShiftsRequest.MaxShifts)
        {
            return Error.Validation("SHIFTS_INVALID", $"Tối đa {SaveTimetableShiftsRequest.MaxShifts} khung giờ.", "shifts");
        }

        if (shifts.Any(s => !ShiftCodePattern().IsMatch(s.Code) || s.Label.Length is 0 or > 50 || s.Time?.Length > 50)
            || shifts.Select(s => s.Code).Distinct().Count() != shifts.Count)
        {
            return Error.Validation("SHIFTS_INVALID", "Mỗi ca cần mã riêng (chữ in hoa, số, gạch dưới), tên ≤ 50 ký tự.", "shifts");
        }

        return await RemoveInTransactionAsync<Result<IReadOnlyList<TimetableShiftDto>>>(async () =>
        {
            // Khung giờ bị bỏ: xóa các lớp đã xếp vào khung đó (người dùng đã xác nhận trên giao diện)
            var codes = shifts.Select(s => s.Code).ToList();
            var removed = await db.TimetableSlots.Where(s => !codes.Contains(s.ShiftCode) && (fromWeek == null || s.WeekStart >= fromWeek)).ToListAsync(ct);
            db.TimetableSlots.RemoveRange(removed);
            await MarkWeeksStartedAsync(removed.Select(s => s.WeekStart), ct);
            await SaveSettingAsync(ShiftsSettingKey, shifts, "Các khung giờ của thời khóa biểu (D-57)", ct);
            audit.Write(AuditActions.TimetableChanged, "TimetableShifts", null, newValue: new { shifts, FromWeek = fromWeek, RemovedSlots = removed.Count });
            await db.SaveChangesAsync(ct);
            return shifts;
        }, ct);
    }

    private async Task<Error?> ValidateAsync(Guid? id, SaveTimetableSlotRequest r, CancellationToken ct)
    {
        if (MondayOf(r.WeekStart) != r.WeekStart)
        {
            return WeekInvalid;
        }

        if (r.DayOfWeek is < 1 or > 7)
        {
            return Error.Validation("DAY_INVALID", "Thứ trong tuần không hợp lệ.", "dayOfWeek");
        }

        if (!Enum.IsDefined(r.Level))
        {
            return Error.Validation("LEVEL_INVALID", "Khối không hợp lệ.", "level");
        }

        var shifts = await LoadShiftsAsync(ct);
        if (shifts.All(s => s.Code != r.ShiftCode))
        {
            return Error.Validation("SHIFT_INVALID", "Ca học không hợp lệ.", "shiftCode");
        }

        if (string.IsNullOrWhiteSpace(r.ClassName) || r.ClassName.Trim().Length > TimetableSlot.MaxTextLength)
        {
            return Error.Validation("CLASS_NAME_REQUIRED", "Nhập tên lớp / nhóm (tối đa 100 ký tự).", "className");
        }

        if (r.Subject?.Trim().Length > TimetableSlot.MaxTextLength || r.Room?.Trim().Length > TimetableSlot.MaxRoomLength)
        {
            return Error.Validation("TEXT_TOO_LONG", "Môn tối đa 100 ký tự, phòng tối đa 50 ký tự.", "room");
        }

        var people = new[] { r.TeacherId, r.Assistant1Id, r.Assistant2Id }.Where(p => p.HasValue).Select(p => p!.Value).ToList();
        if (people.Distinct().Count() != people.Count)
        {
            return Error.Validation("STAFF_DUPLICATE", "Một người không thể vừa đứng lớp vừa trợ giảng trong cùng ca.", "assistant1Id");
        }

        var staff = (await payroll.ListStaffAsync(ct)).ToDictionary(s => s.Id, s => s.Roles);
        if (people.Any(p => !staff.ContainsKey(p)))
        {
            return Error.Validation("STAFF_INVALID", "Chỉ chọn được tài khoản Giáo viên / Trợ giảng đang hoạt động.", "teacherId");
        }

        // Đứng lớp chỉ là Giáo viên; trợ giảng chỉ là Trợ giảng
        if (r.TeacherId is { } t && !staff[t].Contains(Role.TeacherCode))
        {
            return Error.Validation("STAFF_ROLE_INVALID", "Giáo viên đứng lớp phải là tài khoản có vai trò Giáo viên.", "teacherId");
        }

        if (new[] { r.Assistant1Id, r.Assistant2Id }.Any(a => a is { } id && !staff[id].Contains(Role.TeachingAssistantCode)))
        {
            return Error.Validation("STAFF_ROLE_INVALID", "Trợ giảng phải là tài khoản có vai trò Trợ giảng.", "assistant1Id");
        }

        var sameTime = await db.TimetableSlots.AsNoTracking()
            .Where(s => s.Id != id && s.WeekStart == r.WeekStart && s.DayOfWeek == r.DayOfWeek && s.ShiftCode == r.ShiftCode)
            .ToListAsync(ct);
        var room = r.Room?.Trim();
        if (!string.IsNullOrEmpty(room) && sameTime.Find(s => string.Equals(s.Room, room, StringComparison.OrdinalIgnoreCase)) is { } roomClash)
        {
            return Error.Conflict("ROOM_CONFLICT", $"Phòng {room} đã có lớp {roomClash.ClassName} trong ca này.");
        }

        var busy = sameTime.SelectMany(s => s.StaffIds).ToHashSet();
        var clash = people.Where(busy.Contains).ToList();
        if (clash.Count > 0)
        {
            var names = await db.Users.AsNoTracking().Where(u => clash.Contains(u.Id)).Select(u => u.FullName).ToListAsync(ct);
            return Error.Conflict("STAFF_CONFLICT", $"{string.Join(", ", names)} đã được xếp lớp khác trong ca này.");
        }

        return null;
    }

    private void Apply(TimetableSlot slot, SaveTimetableSlotRequest r) =>
        slot.Set(r.WeekStart, r.DayOfWeek, r.ShiftCode, r.Level, r.IsTc, r.Subject, r.ClassName, r.Room,
            r.TeacherId, r.Assistant1Id, r.Assistant2Id, currentUser.RequiredUserId, Now);

    /// <summary>Xếp lớp vào thứ / phòng chưa có trong bố cục thì thêm luôn thứ / phòng đó (không cần tạo trước).</summary>
    private async Task EnsureInLayoutAsync(SaveTimetableSlotRequest r, CancellationToken ct)
    {
        var layout = await LoadLayoutAsync(ct);
        var room = r.Room?.Trim();
        var days = layout.Days.Contains(r.DayOfWeek) ? layout.Days : [.. layout.Days.Append(r.DayOfWeek).Order()];
        var rooms = layout.RoomsOf(r.Level);
        if (!string.IsNullOrEmpty(room) && !rooms.Contains(room, StringComparer.OrdinalIgnoreCase))
        {
            rooms = [.. rooms, room];
        }

        if (ReferenceEquals(days, layout.Days) && ReferenceEquals(rooms, layout.RoomsOf(r.Level)))
        {
            return;
        }

        var updated = r.Level == SchoolLevel.Thcs ? layout with { Days = days, ThcsRooms = rooms } : layout with { Days = days, ThptRooms = rooms };
        await SaveSettingAsync(LayoutSettingKey, updated, "Các thứ và phòng của thời khóa biểu (D-57)", ct);
    }

    private async Task SaveSettingAsync<T>(string key, T value, string description, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
        var setting = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            db.SystemSettings.Add(new SystemSetting(key, json, description, Now, currentUser.RequiredUserId));
        }
        else
        {
            setting.UpdateValue(json, Now, currentUser.RequiredUserId);
        }
    }

    private async Task<T?> LoadSettingAsync<T>(string key, CancellationToken ct)
        where T : class
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).SingleOrDefaultAsync(ct);
        if (raw is null)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(raw, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return null; // Giá trị hỏng: coi như chưa cấu hình
        }
    }

    /// <summary>Khung giờ do người dùng tạo; chưa tạo thì rỗng (không có ca mặc định cố định).</summary>
    private async Task<IReadOnlyList<TimetableShiftDto>> LoadShiftsAsync(CancellationToken ct) =>
        await LoadSettingAsync<List<TimetableShiftDto>>(ShiftsSettingKey, ct) ?? [];

    private async Task<TimetableLayoutDto> LoadLayoutAsync(CancellationToken ct)
    {
        var layout = await LoadSettingAsync<TimetableLayoutDto>(LayoutSettingKey, ct);
        return layout is null ? TimetableLayoutDto.Empty : new(layout.Days ?? [], layout.ThcsRooms ?? [], layout.ThptRooms ?? []);
    }

    private async Task<IReadOnlyList<TimetableSlotDto>> LoadSlotsAsync(DateOnly? week, Guid? staffId, CancellationToken ct, Guid? slotId = null)
    {
        var query = db.TimetableSlots.AsNoTracking();
        if (week is { } w)
        {
            query = query.Where(s => s.WeekStart == w);
        }

        if (slotId is { } one)
        {
            query = query.Where(s => s.Id == one);
        }

        if (staffId is { } me)
        {
            query = query.Where(s => s.TeacherId == me || s.Assistant1Id == me || s.Assistant2Id == me);
        }

        var slots = await query.OrderBy(s => s.DayOfWeek).ThenBy(s => s.ShiftCode).ThenBy(s => s.Room).Take(1000).ToListAsync(ct);
        var ids = slots.SelectMany(s => s.StaffIds).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        string? Name(Guid? id) => id is { } v ? names.GetValueOrDefault(v) : null;
        return slots.Select(s => new TimetableSlotDto(
            s.Id, s.WeekStart, s.DayOfWeek, s.ShiftCode, s.Level, s.IsTc, s.Subject, s.ClassName, s.Room,
            s.TeacherId, Name(s.TeacherId), s.Assistant1Id, Name(s.Assistant1Id), s.Assistant2Id, Name(s.Assistant2Id)))
            .ToList();
    }

    [GeneratedRegex("^[A-Z0-9_]{1,30}$")]
    private static partial Regex ShiftCodePattern();
}
