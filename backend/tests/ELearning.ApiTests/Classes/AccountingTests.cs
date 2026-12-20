using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Classes;

public sealed record AcLevels(decimal Level1, decimal Level2, decimal Level3);

public sealed record AcStudent(Guid Id, string FullName, List<string> ClassCodes, int DiscountLevel, decimal Fee, bool FeeOverridden, bool IsPaid, List<int> OwedMonths, string? Note);

public sealed record AcClass(string Code, int StudentCount, int PaidCount, decimal Due, decimal Collected);

public sealed record AcLedger(Guid Id, DateOnly Date, string Kind, string Content, decimal Amount);

public sealed record AcOverview(int Year, int Month, AcLevels Levels, List<AcClass> Classes, List<AcStudent> Students, List<AcLedger> Ledger);

public sealed record AcMonth(int Year, int Month, decimal Fee, decimal? FeeOverride, bool IsPaid, DateOnly? PaidDate, string? Method);

public sealed record AcHistory(Guid StudentId, int DiscountLevel, string? Note, List<AcMonth> Months);

/// <summary>Kế toán học phí và sổ thu – chi (D-72).</summary>
[Collection(ApiCollection.Name)]
public class AccountingTests(ApiFactory factory)
{
    private readonly int _year = Random.Shared.Next(2040, 2099);

    [Fact]
    public async Task Tuition_follows_discount_level_payments_and_owed_months()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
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
        var kit = await AttemptTestKit.CreateAsync(factory);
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
}
