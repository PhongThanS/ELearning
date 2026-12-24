using System.Net;
using ClosedXML.Excel;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ELearning.ApiTests.Classes;

public sealed record AcLevels(decimal Level1, decimal Level2, decimal Level3);

public sealed record AcStudent(Guid Id, string FullName, List<string> ClassCodes, int DiscountLevel, decimal Fee, bool FeeOverridden, bool IsPaid, List<int> OwedMonths, string? Note,
    DateOnly? PaidDate = null, string? Method = null, string? PaymentNote = null);

public sealed record AcClass(string Code, int StudentCount, int PaidCount, decimal Due, decimal Collected);

public sealed record AcLedger(Guid Id, DateOnly Date, string Kind, string Content, decimal Amount);

public sealed record AcOverview(int Year, int Month, AcLevels Levels, List<AcClass> Classes, List<AcStudent> Students, List<AcLedger> Ledger);

public sealed record AcMonth(int Year, int Month, decimal Fee, decimal? FeeOverride, bool IsPaid, DateOnly? PaidDate, string? Method, string? Note = null);

public sealed record AcHistory(Guid StudentId, int DiscountLevel, string? Note, List<AcMonth> Months, string? ParentName = null, string? ParentPhone = null);

public sealed record AcParent(Guid StudentId, string? ParentName, string? ParentPhone);

/// <summary>Kế toán học phí và sổ thu – chi (D-72).</summary>
[Collection(ApiCollection.Name)]
public class AccountingTests(ApiFactory factory)
{
    private readonly int _year = Random.Shared.Next(2040, 2099);

    [Fact]
    public async Task Tuition_follows_discount_level_payments_and_owed_months()
    {
        var kit = await CreateUnlockedKitAsync();
        var (student, studentAId, _) = await kit.CreateStudentAsync();
        var (_, studentBId, _) = await kit.CreateStudentAsync();
        var code = ApiClientExtensions.UniqueName("KT-");
        var (created, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code, name = "Lớp kế toán" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentAId, studentBId } });

        // Học viên không có quyền kế toán
        (await student.GetJsonAsync<object>($"/api/accounting/overview?year={_year}&month=12")).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await kit.Admin.SendJsonAsync<AcLevels>(HttpMethod.Put, "/api/accounting/levels", new { level1 = 1600000, level2 = 1300000, level3 = 1100000 }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, "/api/accounting/levels", new { level1 = -1, level2 = 0, level3 = 0 }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var overviewUrl = $"/api/accounting/overview?year={_year}&month=12";
        var (_, first) = await kit.Admin.GetJsonAsync<AcOverview>(overviewUrl);
        var a = first.Data!.Students.Single(s => s.Id == studentAId);
        a.DiscountLevel.Should().Be(1);
        a.Fee.Should().Be(1600000);
        a.IsPaid.Should().BeFalse();
        a.OwedMonths.Should().Equal(9, 10, 11, 12);
        var row = first.Data.Classes.Single(c => c.Code == code);
        (row.StudentCount, row.PaidCount, row.Due, row.Collected).Should().Be((2, 0, 3200000m, 0m));

        // Thu tháng 9 và tháng 12 của học viên A; tháng 12 sửa tay còn 1.000.000
        var pay = $"/api/accounting/students/{studentAId}/payments";
        (await kit.Admin.SendJsonAsync<AcHistory>(HttpMethod.Put, $"{pay}/{_year}/9?viewYear={_year}&viewMonth=12", new { isPaid = true, method = "Chuyển khoản" }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        var (_, history) = await kit.Admin.SendJsonAsync<AcHistory>(HttpMethod.Put, $"{pay}/{_year}/12?viewYear={_year}&viewMonth=12", new { isPaid = true, feeOverride = 1000000 });
        history.Data!.Months.Select(m => m.Month).Should().Equal(9, 10, 11, 12);
        history.Data.Months[0].IsPaid.Should().BeTrue();
        history.Data.Months[0].Method.Should().Be("Chuyển khoản");
        history.Data.Months[3].Fee.Should().Be(1000000);

        var (_, second) = await kit.Admin.GetJsonAsync<AcOverview>(overviewUrl);
        a = second.Data!.Students.Single(s => s.Id == studentAId);
        (a.IsPaid, a.Fee, a.FeeOverridden).Should().Be((true, 1000000m, true));
        a.OwedMonths.Should().Equal(10, 11);
        row = second.Data.Classes.Single(c => c.Code == code);
        (row.PaidCount, row.Due, row.Collected).Should().Be((1, 2600000m, 1000000m));

        // Đổi về chưa thu: xóa ngày thu và hình thức
        var (_, undone) = await kit.Admin.SendJsonAsync<AcHistory>(HttpMethod.Put, $"{pay}/{_year}/9?viewYear={_year}&viewMonth=12", new { isPaid = false });
        undone.Data!.Months[0].IsPaid.Should().BeFalse();
        undone.Data.Months[0].PaidDate.Should().BeNull();
        undone.Data.Months[0].Method.Should().BeNull();

        // Mức 0 = miễn phí: học phí 0, không nợ, tính là đã đóng; ghi chú lưu cùng hồ sơ
        var (_, profile) = await kit.Admin.SendJsonAsync<AcHistory>(
            HttpMethod.Put, $"/api/accounting/students/{studentBId}/profile?year={_year}&month=12", new { discountLevel = 0, note = "Miễn học phí" });
        profile.Data!.DiscountLevel.Should().Be(0);
        var (_, third) = await kit.Admin.GetJsonAsync<AcOverview>(overviewUrl);
        var b = third.Data!.Students.Single(s => s.Id == studentBId);
        (b.Fee, b.IsPaid, b.OwedMonths.Count, b.Note).Should().Be((0m, true, 0, "Miễn học phí"));

        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/accounting/students/{studentBId}/profile?year={_year}&month=12", new { discountLevel = 4 }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/accounting/students/{Guid.NewGuid()}/profile?year={_year}&month=12", new { discountLevel = 1 }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ledger_entries_are_validated_and_listed_by_month()
    {
        var kit = await CreateUnlockedKitAsync();
        var date = new DateOnly(_year, 5, 17);
        var (created, entry) = await kit.Admin.PostJsonAsync<AcLedger>("/api/accounting/ledger", new { date, kind = "EXPENSE", content = "Mua giấy in đề", amount = 850000 });
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        entry.Data!.Kind.Should().Be("EXPENSE");

        foreach (var bad in new object[]
        {
            new { date, kind = "EXPENSE", content = "", amount = 1000 },
            new { date, kind = "INCOME", content = "Thu", amount = 0 },
        })
        {
            (await kit.Admin.PostJsonAsync<object>("/api/accounting/ledger", bad)).Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var (_, may) = await kit.Admin.GetJsonAsync<AcOverview>($"/api/accounting/overview?year={_year}&month=5");
        may.Data!.Ledger.Should().ContainSingle(e => e.Id == entry.Data.Id);
        var (_, june) = await kit.Admin.GetJsonAsync<AcOverview>($"/api/accounting/overview?year={_year}&month=6");
        june.Data!.Ledger.Should().NotContain(e => e.Id == entry.Data.Id);
    }

    /// <summary>
    /// BUG-A05: danh sách học viên trả ngày thu, hình thức, ghi chú của tháng để sửa số tiền hay trạng thái không làm mất chúng.
    /// </summary>
    [Fact]
    public async Task Student_list_returns_payment_details_so_editing_the_fee_keeps_them()
    {
        var kit = await CreateUnlockedKitAsync();
        var (_, studentId, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("KTG-"), name = "Lớp ghi chú" });
        await kit.Admin.PostJsonAsync<object>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentId } });
        await kit.Admin.SendJsonAsync<AcHistory>(
            HttpMethod.Put, $"/api/accounting/students/{studentId}/profile?year={_year}&month=12", new { discountLevel = 2, note = "Ghi chú chung" });
        var url = $"/api/accounting/students/{studentId}/payments/{_year}/12?viewYear={_year}&viewMonth=12";
        var paidDate = new DateOnly(_year, 12, 3);
        (await StudentAsync(12)).Should().Match<AcStudent>(s => s.PaidDate == null && s.Method == null && s.PaymentNote == null);
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, url, new { isPaid = true, paidDate, method = "Chuyển khoản", note = "Bố đóng" });

        // Sửa học phí từ bảng Học viên: gửi lại đúng các giá trị vừa đọc
        var row = await StudentAsync(12);
        row.Should().Match<AcStudent>(
            s => s.Note == "Ghi chú chung" && s.PaidDate == paidDate && s.Method == "Chuyển khoản" && s.PaymentNote == "Bố đóng");
        await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, url, new { row.IsPaid, feeOverride = 900000, row.PaidDate, row.Method, note = row.PaymentNote });
        (await StudentAsync(12)).Should().Be(row with { Fee = 900000, FeeOverridden = true }, "chỉ số tiền đổi");
        (await StudentAsync(11)).Should().Match<AcStudent>(s => s.PaidDate == null && s.PaymentNote == null, "tháng khác không lẫn");

        // Đổi về "Chưa thu": xóa ngày thu và hình thức như D-72, giữ ghi chú
        await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, url, new { isPaid = false, feeOverride = 900000, row.PaidDate, row.Method, note = row.PaymentNote });
        (await StudentAsync(12)).Should().Match<AcStudent>(s => !s.IsPaid && s.PaidDate == null && s.Method == null && s.PaymentNote == "Bố đóng");

        async Task<AcStudent> StudentAsync(int month)
        {
            var (_, overview) = await kit.Admin.GetJsonAsync<AcOverview>($"/api/accounting/overview?year={_year}&month={month}");
            var student = overview.Data!.Students.Single(s => s.Id == studentId);
            return student with { ClassCodes = Shared, OwedMonths = Months };
        }
    }

    // Danh sách trong record so sánh theo tham chiếu: dùng chung một thể hiện để so cả dòng
    private static readonly List<string> Shared = [];

    private static readonly List<int> Months = [];

    /// <summary>
    /// 1 giờ sáng giờ Việt Nam thì ngày UTC còn là hôm trước, ngày đầu tháng thì còn là tháng trước. Dùng đồng hồ riêng vì đồng hồ
    /// chung của các test chỉ chạy tới.
    /// </summary>
    [Theory]
    [InlineData(10, 31, 18, 11, 1)]
    [InlineData(11, 1, 16, 11, 1)]
    [InlineData(11, 1, 17, 11, 2)]
    public async Task Default_paid_date_and_joined_month_use_business_time(int utcMonth, int utcDay, int utcHour, int localMonth, int localDay)
    {
        var kit = await CreateUnlockedKitAsync();
        var (_, studentId, _) = await kit.CreateStudentAsync();
        var clock = new FakeTimeProvider(new DateTimeOffset(_year, utcMonth, utcDay, utcHour, 0, 0, TimeSpan.Zero));
        await using var early = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        var admin = early.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        await PayrollLockTests.UnlockAsync(admin, ApiFactory.AdminPassword);
        var (_, cls) = await admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("KT-"), name = "Lớp vào lúc rạng sáng" });
        await admin.PostJsonAsync<object>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentId } });

        var (_, overview) = await admin.GetJsonAsync<AcOverview>($"/api/accounting/overview?year={_year}&month=12");
        var (_, history) = await admin.SendJsonAsync<AcHistory>(
            HttpMethod.Put, $"/api/accounting/students/{studentId}/payments/{_year}/11?viewYear={_year}&viewMonth=12", new { isPaid = true });

        overview.Data!.Students.Single(s => s.Id == studentId).OwedMonths.Should().Equal([11, 12], "vào lớp trong tháng 11 theo giờ Việt Nam");
        history.Data!.Months.Single(m => m.Month == 11).PaidDate.Should().Be(new DateOnly(_year, localMonth, localDay));
    }

    [Fact]
    public async Task Export_has_one_sheet_per_tab_with_the_same_totals_as_the_screen()
    {
        var kit = await CreateUnlockedKitAsync();
        var (student, studentId, userName) = await kit.CreateStudentAsync();
        var code = ApiClientExtensions.UniqueName("KTX-");
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code, name = "Lớp xuất Excel" });
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentId } });
        await kit.Admin.SendJsonAsync<AcLevels>(HttpMethod.Put, "/api/accounting/levels", new { level1 = 1600000, level2 = 1300000, level3 = 1100000 });
        await kit.Admin.SendJsonAsync<AcHistory>(
            HttpMethod.Put, $"/api/accounting/students/{studentId}/payments/{_year}/12?viewYear={_year}&viewMonth=12", new { isPaid = true, feeOverride = 1200000 });
        var date = new DateOnly(_year, 12, 5);
        await kit.Admin.PostJsonAsync<AcLedger>("/api/accounting/ledger", new { date, kind = "INCOME", content = "Bán sách", amount = 500000 });
        await kit.Admin.PostJsonAsync<AcLedger>("/api/accounting/ledger", new { date, kind = "EXPENSE", content = "Mua giấy", amount = 200000 });
        var url = $"/api/accounting/export?year={_year}&month=12";

        var response = await kit.Admin.GetAsync(url);
        var (_, overview) = await kit.Admin.GetJsonAsync<AcOverview>($"/api/accounting/overview?year={_year}&month=12");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        response.Content.Headers.ContentDisposition!.FileNameStar.Should().Be($"ke-toan-{_year}-12.xlsx");
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        workbook.Worksheets.Select(w => w.Name).Should().Equal("Học phí theo lớp", "Học viên", "Sổ thu – chi");

        var classes = workbook.Worksheet(1);
        var classRow = classes.Column(1).CellsUsed().Single(c => c.GetString() == code).WorksheetRow();
        (classRow.Cell(3).GetValue<int>(), classRow.Cell(4).GetValue<int>(), classRow.Cell(6).GetValue<decimal>()).Should().Be((1, 1, 1200000m));
        var total = classes.LastRowUsed()!;
        total.Cell(5).GetValue<decimal>().Should().Be(overview.Data!.Students.Sum(s => s.Fee));

        var studentRow = workbook.Worksheet(2).Column(3).CellsUsed().Single(c => c.GetString() == userName).WorksheetRow();
        (studentRow.Cell(6).GetValue<decimal>(), studentRow.Cell(7).GetString()).Should().Be((1200000m, "Đã thu"));

        var ledger = workbook.Worksheet(3);
        ledger.Column(2).CellsUsed().Select(c => c.GetString()).Should().Contain(["Bán sách", "Mua giấy"]);
        ledger.LastRowUsed()!.Cell(4).GetValue<decimal>().Should().Be(300000m);

        // Sai tháng → 400; không có quyền kế toán → 403
        var (invalid, invalidBody) = await kit.Admin.GetJsonAsync<object>($"/api/accounting/export?year={_year}&month=13");
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invalidBody.Errors.Should().Contain(e => e.Code == "PERIOD_INVALID");
        (await student.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>D-97: popup lịch sử học phí dùng chung StudentContacts với trang Người dùng; mỗi ô lưu riêng, không ghi đè ô kia.</summary>
    [Fact]
    public async Task Parent_contact_is_shared_with_user_page_and_each_field_saves_alone()
    {
        var kit = await CreateUnlockedKitAsync();
        var (student, studentId) = await StudentInClassAsync(kit);
        var historyUrl = $"/api/accounting/students/{studentId}/history?year={_year}&month=12";
        var parentUrl = $"/api/accounting/students/{studentId}/parent";
        (await kit.Admin.GetJsonAsync<AcHistory>(historyUrl)).Item2.Data!.Should().Match<AcHistory>(h => h.ParentName == null && h.ParentPhone == null);

        // Chưa có dòng liên hệ: ô đầu tiên tạo dòng; ô sau chỉ gửi phần của nó
        (await PatchAsync(new { parentName = "  Mẹ Lan  " })).Should().Be(new AcParent(studentId, "Mẹ Lan", null));
        (await PatchAsync(new { parentPhone = "0912 345 678" })).Should().Be(new AcParent(studentId, "Mẹ Lan", "0912 345 678"));

        // Trang Người dùng sửa thì popup thấy, và ngược lại; SĐT học sinh không bị đụng tới
        await kit.Admin.SendJsonAsync<UserContactView>(
            HttpMethod.Put, $"/api/users/{studentId}/contact", new { studentPhone = "0900000111", parentName = "Mẹ Lan", parentPhone = "0987654321" });
        (await kit.Admin.GetJsonAsync<AcHistory>(historyUrl)).Item2.Data!.ParentPhone.Should().Be("0987654321");
        (await PatchAsync(new { parentName = "Bố Hùng" })).Should().Be(new AcParent(studentId, "Bố Hùng", "0987654321"));
        (await PatchAsync(new { parentPhone = "" })).Should().Be(new AcParent(studentId, "Bố Hùng", null));
        (await kit.Admin.GetJsonAsync<UserContactView>($"/api/users/{studentId}")).Item2.Data
            .Should().Be(new UserContactView(studentId, "0900000111", "Bố Hùng", null));

        // Lưu học phí trả lại lịch sử kèm liên hệ hiện tại
        var (_, profile) = await kit.Admin.SendJsonAsync<AcHistory>(
            HttpMethod.Put, $"/api/accounting/students/{studentId}/profile?year={_year}&month=12", new { discountLevel = 2 });
        profile.Data!.ParentName.Should().Be("Bố Hùng");

        // Danh sách cả tháng không mang theo liên hệ; học viên không gọi được
        var overview = await kit.Admin.GetStringAsync($"/api/accounting/overview?year={_year}&month=12");
        overview.Should().NotContain("parentName").And.NotContain("parentPhone").And.NotContain("Bố Hùng");
        (await student.GetAsync(historyUrl)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await student.SendJsonAsync<object>(HttpMethod.Patch, parentUrl, new { parentName = "x" })).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        async Task<AcParent> PatchAsync(object body)
        {
            var (response, saved) = await kit.Admin.SendJsonAsync<AcParent>(HttpMethod.Patch, parentUrl, body);
            response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", saved.Errors.Select(e => e.Code)));
            return saved.Data!;
        }
    }

    [Fact]
    public async Task Parent_contact_is_validated_and_needs_the_second_password()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, studentId) = await StudentInClassAsync(kit);
        var url = $"/api/accounting/students/{studentId}/parent";

        var (locked, lockedBody) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, url, new { parentName = "Mẹ Lan" });
        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        lockedBody.Errors.Should().Contain(e => e.Code == "PAYROLL_LOCKED");
        await PayrollLockTests.UnlockAsync(kit.Admin, ApiFactory.AdminPassword);

        foreach (var (body, code) in new (object, string)[]
        {
            (new { parentPhone = "abc" }, "PHONE_INVALID"),
            (new { parentPhone = "1234567" }, "PHONE_INVALID"),
            (new { parentPhone = new string('0', 21) }, "PHONE_INVALID"),
            (new { parentName = new string('a', 201) }, "PARENT_NAME_TOO_LONG"),
        })
        {
            var (bad, badBody) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, url, body);
            bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            badBody.Errors.Single().Code.Should().Be(code);
        }

        (await kit.Admin.SendJsonAsync<AcParent>(HttpMethod.Patch, url, new { parentName = new string('a', 200), parentPhone = "+84 912.345-678" }))
            .Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        // Học viên không thuộc lớp đang hoạt động nào, hoặc không tồn tại
        var (_, outsiderId, _) = await kit.CreateStudentAsync();
        foreach (var id in new[] { outsiderId, Guid.NewGuid() })
        {
            (await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/accounting/students/{id}/parent", new { parentName = "Mẹ" }))
                .Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }

    [Fact]
    public async Task Parent_contact_audit_masks_the_phone_and_skips_unchanged_saves()
    {
        var kit = await CreateUnlockedKitAsync();
        var (_, studentId) = await StudentInClassAsync(kit);
        var url = $"/api/accounting/students/{studentId}/parent";
        foreach (var body in new object[]
        {
            new { parentName = "", parentPhone = " " },
            new { },
            new { parentPhone = "0912 345 678" },
            new { parentPhone = "0912 345 678 " },
            new { parentPhone = "0987.654.321" },
        })
        {
            (await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, url, body)).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var logs = await scope.ServiceProvider.GetRequiredService<ELearningDbContext>().AuditLogs.AsNoTracking()
            .Where(l => l.Action == "STUDENT_CONTACT_UPDATED" && l.EntityId == studentId).OrderBy(l => l.Id)
            .Select(l => new { l.OldValue, l.NewValue }).ToListAsync();

        logs.Should().HaveCount(2, "lần gửi không đổi gì thì không ghi");
        logs[1].OldValue.Should().Contain("***678");
        logs[1].NewValue.Should().Contain("***321").And.Contain("ACCOUNTING");
        string.Concat(logs.Select(l => l.OldValue + l.NewValue)).Should().NotContain("0912").And.NotContain("0987").And.NotContain("654");
    }

    [Fact]
    public async Task Accounting_stays_locked_until_the_second_password_is_entered()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var url = $"/api/accounting/overview?year={_year}&month=1";

        var (locked, body) = await kit.Admin.GetJsonAsync<object>(url);
        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        body.Errors.Select(e => e.Code).Should().Contain("PAYROLL_LOCKED");
        (await kit.Admin.PostJsonAsync<object>("/api/accounting/ledger", new { date = $"{_year}-01-05", kind = "EXPENSE", content = "Mua giấy", amount = 1000 })).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        await PayrollLockTests.UnlockAsync(kit.Admin, ApiFactory.AdminPassword);
        (await kit.Admin.GetJsonAsync<object>(url)).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<(HttpClient Client, Guid Id)> StudentInClassAsync(AttemptTestKit kit)
    {
        var (client, studentId, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("KTP-"), name = "Lớp phụ huynh" });
        await kit.Admin.PostJsonAsync<object>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentId } });
        return (client, studentId);
    }

    private async Task<AttemptTestKit> CreateUnlockedKitAsync()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        await PayrollLockTests.UnlockAsync(kit.Admin, ApiFactory.AdminPassword);
        return kit;
    }
}
