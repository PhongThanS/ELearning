using System.Diagnostics;
using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Classes;

public sealed record PayrollTeacher(Guid Id, string FullName, List<string> Roles, decimal MainRate, decimal TcRate, string? Title, bool HasCustomRate);

public sealed record TimesheetCell(Guid TeacherId, DateOnly Date, string Sheet, string Value);

public sealed record TimesheetMonthView(int Year, int Month, List<DateOnly> Days, List<PayrollTeacher> Teachers, List<TimesheetCell> Cells);

public sealed record SaveCellsResult(int Saved, List<TimesheetCell> Cells);

public sealed record Payslip(
    Guid TeacherId, decimal ThcsShifts, decimal ThptShifts, decimal SubstituteShifts, decimal TcShifts, int LeaveDays,
    decimal MainRate, decimal TcRate, decimal ThcsAmount, decimal ThptAmount, decimal TcAmount, decimal Bonus, decimal Total, decimal BaseSalary);

public sealed record PayrollSummary(int Year, int Month, List<Payslip> Rows, decimal TotalPayroll);

public sealed record PayslipDay(DateOnly Date, string? Thcs, string? Thpt, string? Tc);

public sealed record MyPayslip(Payslip Payslip, List<PayslipDay> Days, bool CanEdit);

public sealed record TimesheetAdjustment(Guid TeacherId, decimal SubstituteShifts, decimal Bonus, string? Note);

public sealed record TimetableSlotView(Guid Id, DateOnly WeekStart, int DayOfWeek, string ShiftCode, string Level, string ClassName, string? Room, Guid? TeacherId, string? TeacherName);

public sealed record TimetableLayoutView(List<int> Days, List<string> ThcsRooms, List<string> ThptRooms);

public sealed record TimetableView(List<object> Shifts, List<TimetableSlotView> Slots, TimetableLayoutView Layout);

/// <summary>Chấm công, bảng lương giáo viên và thời khóa biểu (D-57).</summary>
[Collection(ApiCollection.Name)]
public class PayrollTests(ApiFactory factory)
{
    // Mỗi lần chạy một tháng riêng để không lẫn dữ liệu với test khác
    private readonly int _year = Random.Shared.Next(2040, 2099);

    [Fact]
    public async Task Timesheet_cells_are_normalized_and_payslip_follows_the_template_formula()
    {
        var kit = await CreateUnlockedKitAsync();
        var (teacher, teacherId) = await CreateStaffAsync(kit, Role.TeacherCode);
        var (_, assistantId) = await CreateStaffAsync(kit, Role.TeachingAssistantCode);
        var (student, _, _) = await kit.CreateStudentAsync();
        var month = $"/api/payroll/months/{_year}/3";
        DateOnly Day(int d) => new(_year, 3, d);

        // Đơn giá riêng: 200k / ca chính, 400k / ca tăng cường, lương cứng 1 triệu / tháng
        (await kit.Admin.SendJsonAsync<PayrollTeacher>(HttpMethod.Put, $"/api/payroll/rates/{teacherId}",
            new { mainRate = 200000, tcRate = 400000, title = "Giáo viên", baseSalary = 1000000 })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/payroll/rates/{teacherId}",
            new { mainRate = 200000, tcRate = 400000, baseSalary = -1 })).Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var (save, saved) = await kit.Admin.SendJsonAsync<SaveCellsResult>(HttpMethod.Put, $"{month}/cells", new
        {
            cells = new object[]
            {
                new { teacherId, date = Day(2), sheet = "THCS", value = "1,5" },
                new { teacherId, date = Day(3), sheet = "THCS", value = "tc" },
                new { teacherId, date = Day(4), sheet = "THPT", value = "2" },
                new { teacherId, date = Day(5), sheet = "THPT", value = "x" },
                new { teacherId, date = Day(6), sheet = "TC", value = "1" },
                new { teacherId = assistantId, date = Day(2), sheet = "THCS", value = "1" },
            },
        });
        save.StatusCode.Should().Be(HttpStatusCode.OK);
        var day2 = Day(2);
        var day3 = Day(3);
        saved.Data!.Cells.Should().Contain(c => c.Date == day2 && c.TeacherId == teacherId && c.Value == "1.5");
        saved.Data.Cells.Should().Contain(c => c.Date == day3 && c.Value == "TC");

        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"{month}/teachers/{teacherId}",
            new { substituteShifts = 1, bonus = 50000, note = "Thưởng chuyên cần" })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        // Giá trị sai / ngày ngoài tháng / "TC" ở bảng Tăng cường / người không phải giáo viên → 400
        var (bad, badBody) = await kit.Admin.SendJsonAsync<SaveCellsResult>(HttpMethod.Put, $"{month}/cells", new
        {
            cells = new object[]
            {
                new { teacherId, date = Day(7), sheet = "THCS", value = "abc" },
                new { teacherId, date = new DateOnly(_year, 4, 1), sheet = "THCS", value = "1" },
                new { teacherId, date = Day(8), sheet = "TC", value = "TC" },
                new { teacherId = Guid.NewGuid(), date = Day(9), sheet = "THCS", value = "1" },
            },
        });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badBody.Errors.Select(e => e.Code).Should().BeEquivalentTo(["VALUE_INVALID", "DATE_OUT_OF_PERIOD", "VALUE_INVALID", "TEACHER_INVALID"]);

        // THCS 1,5 ca; THPT 2 ca + 1 dạy thay; TC 1 ca + 1 ô "TC"; 1 ngày nghỉ
        // = 1tr lương cứng + 1,5×200k + 3×200k + 2×400k + 50k = 1tr + 300k + 600k + 800k + 50k = 2.750.000
        var (_, summary) = await kit.Admin.GetJsonAsync<PayrollSummary>($"{month}/summary");
        var row = summary.Data!.Rows.Single(r => r.TeacherId == teacherId);
        row.Should().Match<Payslip>(r => r.ThcsShifts == 1.5m && r.ThptShifts == 2m && r.SubstituteShifts == 1m && r.TcShifts == 2m
            && r.LeaveDays == 1 && r.ThcsAmount == 300000m && r.ThptAmount == 600000m && r.TcAmount == 800000m
            && r.BaseSalary == 1000000m && r.Total == 2750000m);
        // Trợ giảng chưa có đơn giá riêng → đơn giá mặc định, lương cứng 0
        var assistantRow = summary.Data.Rows.Single(r => r.TeacherId == assistantId);
        assistantRow.ThcsShifts.Should().Be(1m);
        assistantRow.BaseSalary.Should().Be(0m);

        // Giáo viên chỉ xem được phiếu lương của mình; không vào được bảng quản trị
        var (_, mine) = await teacher.GetJsonAsync<MyPayslip>($"/api/payroll/me/{_year}/3");
        mine.Data!.Payslip.Total.Should().Be(2750000m);
        mine.Data.Days.Should().HaveCount(5);
        (await teacher.GetJsonAsync<object>($"{month}/summary")).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await student.GetJsonAsync<object>($"/api/payroll/me/{_year}/3")).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Xuất Excel; xóa trắng tháng thì không còn ô nào
        var export = await kit.Admin.GetAsync($"{month}/export");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Contain("spreadsheetml");
        (await kit.Admin.SendJsonAsync<int>(HttpMethod.Delete, month)).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        var (_, cleared) = await kit.Admin.GetJsonAsync<TimesheetMonthView>(month);
        cleared.Data!.Cells.Should().BeEmpty();
        cleared.Data.Days.Should().HaveCount(DateTime.DaysInMonth(_year, 3));
    }

    [Fact]
    public async Task Teaching_assistant_edits_only_own_timesheet_row_and_note()
    {
        var kit = await CreateUnlockedKitAsync();
        var (assistant, assistantId) = await CreateStaffAsync(kit, Role.TeachingAssistantCode);
        var (teacher, teacherId) = await CreateStaffAsync(kit, Role.TeacherCode);
        var me = $"/api/payroll/me/{_year}/5";
        DateOnly Day(int d) => new(_year, 5, d);

        // Quản trị nhập dạy thay + thưởng trước; trợ giảng ghi chú không được làm mất
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/payroll/months/{_year}/5/teachers/{assistantId}",
            new { substituteShifts = 2, bonus = 100000, note = (string?)null })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        // teacherId trong body bị bỏ qua: ô luôn ghi vào dòng của chính trợ giảng
        var (save, saved) = await assistant.SendJsonAsync<SaveCellsResult>(HttpMethod.Put, $"{me}/cells", new
        {
            cells = new object[]
            {
                new { teacherId, date = Day(2), sheet = "THPT", value = "1,5" },
                new { date = Day(3), sheet = "TC", value = "1" },
            },
        });
        save.StatusCode.Should().Be(HttpStatusCode.OK);
        saved.Data!.Cells.Should().OnlyContain(c => c.TeacherId == assistantId);

        var (note, noteBody) = await assistant.SendJsonAsync<TimesheetAdjustment>(HttpMethod.Put, $"{me}/note", new { note = "7/5 làm thay ca Dung lớp 10T3" });
        note.StatusCode.Should().Be(HttpStatusCode.OK);
        noteBody.Data!.Should().Match<TimesheetAdjustment>(a => a.SubstituteShifts == 2m && a.Bonus == 100000m && a.Note == "7/5 làm thay ca Dung lớp 10T3");

        var (_, mine) = await assistant.GetJsonAsync<MyPayslip>(me);
        mine.Data!.CanEdit.Should().BeTrue();
        mine.Data.Payslip.ThptShifts.Should().Be(1.5m);
        mine.Data.Payslip.TcShifts.Should().Be(1m);

        var (_, month) = await kit.Admin.GetJsonAsync<TimesheetMonthView>($"/api/payroll/months/{_year}/5");
        month.Data!.Cells.Should().NotContain(c => c.TeacherId == teacherId);

        // Ô sai → 400; giáo viên (không phải trợ giảng) không tự chấm / ghi chú được
        (await assistant.SendJsonAsync<object>(HttpMethod.Put, $"{me}/cells", new { cells = new[] { new { date = Day(4), sheet = "THCS", value = "abc" } } }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await teacher.GetJsonAsync<MyPayslip>(me)).Item2.Data!.CanEdit.Should().BeFalse();
        (await teacher.SendJsonAsync<object>(HttpMethod.Put, $"{me}/cells", new { cells = new[] { new { date = Day(2), sheet = "THCS", value = "1" } } }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await teacher.SendJsonAsync<object>(HttpMethod.Put, $"{me}/note", new { note = "x" })).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Timetable_blocks_room_and_staff_clashes_and_staff_see_their_own_slots()
    {
        var kit = await CreateUnlockedKitAsync();
        var (teacher, teacherId) = await CreateStaffAsync(kit, Role.TeacherCode);
        var (_, otherId) = await CreateStaffAsync(kit, Role.TeacherCode);
        var (_, assistantId) = await CreateStaffAsync(kit, Role.TeachingAssistantCode);
        var room = ApiClientExtensions.UniqueName("P.");
        // Mỗi tuần một lịch riêng: dùng một tuần ở năm ngẫu nhiên để không đụng dữ liệu khác
        var june = new DateOnly(_year, 6, 1);
        var week = june.AddDays(-(((int)june.DayOfWeek + 6) % 7));
        var w = week.ToString("yyyy-MM-dd");

        // Khung giờ do người dùng tự tạo (không có ca mặc định)
        var shifts = new[] { new { code = "CA_SANG", label = "Ca sáng", time = "08:00 – 11:00" }, new { code = "CA_TOI_1", label = "Tối 1", time = "17:30 – 19:30" } };
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, "/api/timetable/shifts", new { shifts })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        var (created, slot) = await kit.Admin.PostJsonAsync<TimetableSlotView>("/api/timetable/slots", new
        {
            weekStart = w,
            dayOfWeek = 1,
            shiftCode = "CA_TOI_1",
            level = "THCS",
            isTc = false,
            subject = "Toán",
            className = "8A1",
            room,
            teacherId,
            assistant1Id = assistantId,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        slot.Data!.TeacherName.Should().NotBeNullOrEmpty();

        var (roomClash, roomBody) = await kit.Admin.PostJsonAsync<object>("/api/timetable/slots", new
        {
            weekStart = w,
            dayOfWeek = 1,
            shiftCode = "CA_TOI_1",
            level = "THPT",
            className = "10A1",
            room,
            teacherId = otherId,
        });
        roomClash.StatusCode.Should().Be(HttpStatusCode.Conflict);
        roomBody.Errors.Single().Code.Should().Be("ROOM_CONFLICT");

        var (staffClash, staffBody) = await kit.Admin.PostJsonAsync<object>("/api/timetable/slots", new
        {
            weekStart = w,
            dayOfWeek = 1,
            shiftCode = "CA_TOI_1",
            level = "THPT",
            className = "10A2",
            room = room + "B",
            assistant1Id = assistantId,
        });
        staffClash.StatusCode.Should().Be(HttpStatusCode.Conflict);
        staffBody.Errors.Single().Code.Should().Be("STAFF_CONFLICT");

        // Đứng lớp chỉ nhận Giáo viên, trợ giảng chỉ nhận Trợ giảng
        foreach (var wrong in new object[]
        {
            new { weekStart = w, dayOfWeek = 3, shiftCode = "CA_SANG", level = "THPT", className = "10A9", teacherId = assistantId },
            new { weekStart = w, dayOfWeek = 3, shiftCode = "CA_SANG", level = "THPT", className = "10A9", assistant1Id = otherId },
        })
        {
            var (roleWrong, roleBody) = await kit.Admin.PostJsonAsync<object>("/api/timetable/slots", wrong);
            roleWrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            roleBody.Errors.Single().Code.Should().Be("STAFF_ROLE_INVALID");
        }

        var (_, mine) = await teacher.GetJsonAsync<TimetableView>($"/api/timetable/me?week={w}");
        mine.Data!.Slots.Should().ContainSingle(s => s.Id == slot.Data.Id);
        mine.Data.Shifts.Should().HaveCount(2);
        mine.Data.Layout.Days.Should().Contain(1);
        mine.Data.Layout.ThcsRooms.Should().Contain(room); // xếp lớp vào phòng mới thì phòng được thêm vào bố cục
        (await teacher.GetJsonAsync<object>("/api/timetable")).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Bỏ phòng khỏi bố cục thì các lớp trong phòng bị xóa theo
        var (_, all) = await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={w}");
        var layout = all.Data!.Layout;
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/timetable/layout?fromWeek={w}",
            new { layout.Days, thcsRooms = layout.ThcsRooms.Where(r => r != room).ToList(), layout.ThptRooms })).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        var (_, afterRoom) = await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={w}");
        afterRoom.Data!.Slots.Should().NotContain(s => s.Id == slot.Data.Id);

        // Xóa hết lịch một khối
        var (_, again) = await kit.Admin.PostJsonAsync<TimetableSlotView>("/api/timetable/slots", new
        {
            weekStart = w,
            dayOfWeek = 2,
            shiftCode = "CA_SANG",
            level = "THPT",
            className = "10A3",
            room = room + "C",
        });
        // Sao chép sang tuần sau: tuần sau có bản sao, tuần này giữ nguyên
        var next = week.AddDays(7).ToString("yyyy-MM-dd");
        var (copied, copiedBody) = await kit.Admin.PostJsonAsync<int>("/api/timetable/copy-week", new { fromWeek = w, toWeek = next, level = "THPT" });
        copied.StatusCode.Should().Be(HttpStatusCode.OK);
        copiedBody.Data.Should().Be(1);
        var (_, nextWeek) = await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={next}");
        nextWeek.Data!.Slots.Should().ContainSingle(s => s.ClassName == "10A3" && s.WeekStart == week.AddDays(7));
        (await kit.Admin.PostJsonAsync<object>("/api/timetable/copy-week", new { fromWeek = w, toWeek = w, level = "THPT" })).Item1.StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
        (await kit.Admin.SendJsonAsync<int>(HttpMethod.Delete, $"/api/timetable/slots?week={next}")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        (await kit.Admin.SendJsonAsync<int>(HttpMethod.Delete, $"/api/timetable/slots?week={w}&level=THPT")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        var (_, cleared) = await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={w}");
        cleared.Data!.Slots.Should().NotContain(s => s.Id == again.Data!.Id || s.Level == "THPT");
    }

    /// <summary>D-88: tuần này / tuần sau còn trống thì lấy lịch tuần trước; đã xóa thì không tự chép lại.</summary>
    [Fact]
    public async Task Empty_week_starts_from_the_previous_week_once()
    {
        var kit = await CreateUnlockedKitAsync();
        await ResetTimetableAsync();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().AddHours(7).DateTime);
        var current = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var next = current.AddDays(7).ToString("yyyy-MM-dd");
        var week = current.ToString("yyyy-MM-dd");
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, "/api/timetable/shifts", new { shifts = new[] { new { code = "CA_SANG", label = "Ca sáng" } } });
        await kit.Admin.SendJsonAsync<int>(HttpMethod.Delete, $"/api/timetable/slots?week={week}");
        var (created, _) = await kit.Admin.PostJsonAsync<TimetableSlotView>("/api/timetable/slots",
            new { weekStart = week, dayOfWeek = 5, shiftCode = "CA_SANG", level = "THPT", className = "Lớp chép tuần" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        var (_, first) = await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={next}");
        var (_, again) = await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={next}");
        var (_, copied) = await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={next}");
        await kit.Admin.SendJsonAsync<int>(HttpMethod.Delete, $"/api/timetable/slots?week={next}");
        var (_, afterClear) = await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={next}");
        var (_, farAway) = await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={current.AddDays(70):yyyy-MM-dd}");

        first.Data.Should().BeGreaterThan(0);
        copied.Data!.Slots.Should().Contain(s => s.ClassName == "Lớp chép tuần");
        (again.Data, afterClear.Data, farAway.Data).Should().Be((0, 0, 0));
    }

    /// <summary>D-88: bỏ khung giờ, thứ hoặc phòng làm tuần hết lớp cũng là xóa lịch, mở lại không được tự chép tuần trước vào.</summary>
    [Theory]
    [InlineData("shift")]
    [InlineData("day")]
    [InlineData("room")]
    public async Task Week_emptied_by_a_layout_change_is_not_filled_again(string removed)
    {
        var kit = await CreateUnlockedKitAsync();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().AddHours(7).DateTime);
        var current = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var (week, next) = (current.ToString("yyyy-MM-dd"), current.AddDays(7).ToString("yyyy-MM-dd"));
        object Shifts(params string[] codes) => new { shifts = codes.Select(c => new { code = c, label = c }) };
        async Task SaveAsync(string url, object body) =>
            (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, url, body)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        async Task AddAsync(string weekStart, int day, string shift, string room) =>
            (await kit.Admin.PostJsonAsync<object>("/api/timetable/slots", new { weekStart, dayOfWeek = day, shiftCode = shift, level = "THPT", className = "Lớp bỏ khung", room }))
                .Response.StatusCode.Should().Be(HttpStatusCode.Created);

        await ResetTimetableAsync();
        await SaveAsync("/api/timetable/shifts", Shifts("CA_SANG", "CA_BO"));
        await SaveAsync("/api/timetable/layout", new { days = new[] { 1, 2 }, thcsRooms = Array.Empty<string>(), thptRooms = new[] { "P1", "P2" } });
        await AddAsync(week, 1, "CA_SANG", "P1");
        await AddAsync(next, removed == "day" ? 2 : 1, removed == "shift" ? "CA_BO" : "CA_SANG", removed == "room" ? "P2" : "P1");

        await (removed switch
        {
            "shift" => SaveAsync($"/api/timetable/shifts?fromWeek={week}", Shifts("CA_SANG")),
            "day" => SaveAsync($"/api/timetable/layout?fromWeek={week}", new { days = new[] { 1 }, thcsRooms = Array.Empty<string>(), thptRooms = new[] { "P1", "P2" } }),
            _ => SaveAsync($"/api/timetable/layout?fromWeek={week}", new { days = new[] { 1, 2 }, thcsRooms = Array.Empty<string>(), thptRooms = new[] { "P1" } }),
        });

        (await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={next}")).Body.Data.Should().Be(0);
        (await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={next}")).Body.Data!.Slots.Should().BeEmpty();
        (await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={week}")).Body.Data!.Slots.Should().ContainSingle();
    }

    /// <summary>
    /// BUG-01: nút "Xóa các lớp chưa gán phòng" gửi các lệnh xóa cùng lúc; các lệnh cùng đánh dấu một tuần không được làm nhau thất bại.
    /// </summary>
    [Theory]
    [InlineData(-7)]
    [InlineData(0)]
    [InlineData(7)]
    public async Task Slots_of_an_unmarked_week_can_be_deleted_in_parallel(int offset)
    {
        var kit = await CreateUnlockedKitAsync();
        var current = CurrentWeek();
        var week = current.AddDays(offset);
        await SaveShiftAsync(kit, "CA_SANG");

        for (var round = 0; round < 3; round++)
        {
            await ResetTimetableAsync();
            // Tuần nguồn: có lịch để tự chép, nên tuần vừa xóa hết phải nhờ dòng đánh dấu mới giữ được trạng thái trống
            await AddSlotAsync(kit, week.AddDays(-7), 1, "Tuần nguồn");
            var ids = new List<Guid>();
            for (var day = 1; day <= 6; day++)
            {
                ids.Add(await AddSlotAsync(kit, week, day, $"Lớp {day}"));
            }

            var deleted = await Task.WhenAll(ids.Select(id => kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/timetable/slots/{id}")));

            deleted.Select(d => d.Response.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.NoContent);
            (await SlotsAsync(kit, week)).Should().BeEmpty();
            (await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={week:yyyy-MM-dd}")).Body.Data.Should().Be(0);
            (await SlotsAsync(kit, week)).Should().BeEmpty("tuần đã xóa hết lớp thì không tự chép lại");
        }
    }

    /// <summary>BUG-01: nhiều lệnh xóa cả tuần gửi cùng lúc cũng không báo trùng.</summary>
    [Fact]
    public async Task Week_can_be_cleared_in_parallel()
    {
        var kit = await CreateUnlockedKitAsync();
        await ResetTimetableAsync();
        await SaveShiftAsync(kit, "CA_SANG");
        var week = CurrentWeek();

        var cleared = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => kit.Admin.SendJsonAsync<int>(HttpMethod.Delete, $"/api/timetable/slots?week={week:yyyy-MM-dd}")));

        cleared.Select(c => c.Response.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK);
    }

    /// <summary>D-88: nhiều người mở cùng một tuần trống cùng lúc thì lịch chỉ được chép một lần.</summary>
    [Fact]
    public async Task Parallel_start_week_copies_only_once()
    {
        var kit = await CreateUnlockedKitAsync();
        var current = CurrentWeek();
        await SaveShiftAsync(kit, "CA_SANG");

        for (var round = 0; round < 3; round++)
        {
            await ResetTimetableAsync();
            await AddSlotAsync(kit, current.AddDays(-7), 1, "Lớp A");
            await AddSlotAsync(kit, current.AddDays(-7), 2, "Lớp B");

            var calls = await Task.WhenAll(Enumerable.Range(0, 12)
                .Select(_ => kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={current:yyyy-MM-dd}")));

            calls.Select(c => c.Response.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK);
            calls.Select(c => c.Body.Data).Where(n => n > 0).Should().Equal(2);
            (await SlotsAsync(kit, current)).Select(s => s.ClassName).Should().BeEquivalentTo("Lớp A", "Lớp B");
        }
    }

    /// <summary>
    /// BUG-FE-02, BUG-FE-03: hai người mở tuần trống lệch nhau vài mili giây. Lịch không được nhân đôi, và người nhận 0 tải lại
    /// ngay phải thấy đủ lịch người kia vừa chép.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(25)]
    public async Task Start_week_a_few_milliseconds_apart_copies_only_once(int lagMs)
    {
        var kit = await CreateUnlockedKitAsync();
        var current = CurrentWeek();
        await SaveShiftAsync(kit, "CA_SANG");
        await ResetTimetableAsync();
        await AddSlotAsync(kit, current.AddDays(-7), 1, "Lớp A");
        await AddSlotAsync(kit, current.AddDays(-7), 2, "Lớp B");

        for (var round = 0; round < 15; round++)
        {
            await ResetWeekAsync(current);
            var clock = Stopwatch.StartNew();
            var calls = await Task.WhenAll(OpenAsync(0), OpenAsync(lagMs));

            calls.Select(c => c.Copied).Should().BeEquivalentTo([2, 0], "vòng {0}", round);
            calls.Should().OnlyContain(c => c.Seen == 2, "vòng {0}: tải lại sau start-week phải thấy đủ lịch", round);

            async Task<(int Copied, int Seen)> OpenAsync(int afterMs)
            {
                // Task.Delay chỉ chính xác tới ~15 ms trên Windows
                while (clock.ElapsedMilliseconds < afterMs)
                {
                    await Task.Yield();
                }

                var (response, body) = await kit.Admin.PostJsonAsync<int>($"/api/timetable/start-week?week={current:yyyy-MM-dd}");
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                return (body.Data, (await SlotsAsync(kit, current)).Count);
            }
        }
    }

    /// <summary>AC-38: chỉ người có Timetable.Manage mới khởi tạo được tuần; người khác bị từ chối và lịch không đổi.</summary>
    [Fact]
    public async Task Start_week_requires_the_timetable_permission()
    {
        var kit = await CreateUnlockedKitAsync();
        await ResetTimetableAsync();
        var current = CurrentWeek();
        await SaveShiftAsync(kit, "CA_SANG");
        await AddSlotAsync(kit, current.AddDays(-7), 1, "Lớp tuần trước");
        var url = $"/api/timetable/start-week?week={current:yyyy-MM-dd}";
        var (teacher, _) = await CreateStaffAsync(kit, Role.TeacherCode);
        var (accountant, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.AccountingManage, Permissions.PayrollManage);
        var (scheduler, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.TimetableManage);

        (await teacher.PostJsonAsync<object>(url)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await accountant.PostJsonAsync<object>(url)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SlotsAsync(kit, current)).Should().BeEmpty();

        // Lần bị từ chối không để lại dấu: người có quyền vẫn chép được
        (await scheduler.PostJsonAsync<int>(url)).Body.Data.Should().Be(1);
    }

    private DateOnly CurrentWeek()
    {
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().AddHours(7).DateTime);
        return today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
    }

    private static async Task SaveShiftAsync(AttemptTestKit kit, string code) =>
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, "/api/timetable/shifts", new { shifts = new[] { new { code, label = code } } }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task<Guid> AddSlotAsync(AttemptTestKit kit, DateOnly weekStart, int dayOfWeek, string className)
    {
        var (response, body) = await kit.Admin.PostJsonAsync<TimetableSlotView>(
            "/api/timetable/slots", new { weekStart, dayOfWeek, shiftCode = "CA_SANG", level = "THPT", className });
        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", body.Errors.Select(e => e.Code)));
        return body.Data!.Id;
    }

    private static async Task<List<TimetableSlotView>> SlotsAsync(AttemptTestKit kit, DateOnly week) =>
        (await kit.Admin.GetJsonAsync<TimetableView>($"/api/timetable?week={week:yyyy-MM-dd}")).Body.Data!.Slots;

    /// <summary>Các test dùng chung database: đưa mọi tuần về trống và chưa từng khởi tạo.</summary>
    private async Task ResetTimetableAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Database.ExecuteSqlRawAsync(
            """DELETE FROM "TimetableSlots"; DELETE FROM "SystemSettings" WHERE "Key" LIKE 'Timetable.Week.%';""");
    }

    /// <summary>Đưa riêng một tuần về trống và chưa từng khởi tạo.</summary>
    private async Task ResetWeekAsync(DateOnly week)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var key = $"Timetable.Week.{week:yyyy-MM-dd}";
        await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Database.ExecuteSqlInterpolatedAsync(
            $"""DELETE FROM "TimetableSlots" WHERE "WeekStart" = {week}; DELETE FROM "SystemSettings" WHERE "Key" = {key};""");
    }

    /// <summary>Quản trị của bộ test đã mở khóa trang lương bằng mật khẩu cấp 2 (D-67).</summary>
    private async Task<AttemptTestKit> CreateUnlockedKitAsync()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        await PayrollLockTests.UnlockAsync(kit.Admin, ApiFactory.AdminPassword);
        return kit;
    }

    private async Task<(HttpClient Client, Guid UserId)> CreateStaffAsync(AttemptTestKit kit, string roleCode)
    {
        var userName = ApiClientExtensions.UniqueName("gv");
        const string password = "GiaoVien@2026";
        var (_, created) = await kit.Admin.PostJsonAsync<UserWithPassword>(
            "/api/users", new { userName, email = $"{userName}@test.vn", fullName = "Giáo Viên " + userName, password });
        var (_, roles) = await kit.Admin.GetJsonAsync<List<RoleItem>>("/api/roles");
        var roleId = roles.Data!.Single(r => r.Code == roleCode).Id;
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/users/{created.Data!.User.Id}/roles", new { roleIds = new[] { roleId } });
        var client = factory.CreateHttpsClient();
        await client.LoginAsync(userName, password);
        return (client, created.Data.User.Id);
    }
}
