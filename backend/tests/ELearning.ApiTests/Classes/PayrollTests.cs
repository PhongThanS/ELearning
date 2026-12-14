using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.Domain.Identity;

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
