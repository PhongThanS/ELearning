using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.Domain.Identity;

namespace ELearning.ApiTests.Classes;

public sealed record PayrollLockStatusView(bool HasPassword);

public sealed record PayrollUnlockView(string Token, DateTime ExpiresAt);

public sealed record PayrollLockUserView(Guid UserId, string UserName, string FullName);

/// <summary>Mật khẩu cấp 2 của trang Chấm công &amp; lương (D-67).</summary>
[Collection(ApiCollection.Name)]
public class PayrollLockTests(ApiFactory factory)
{
    private const string Header = "X-Payroll-Unlock";
    private const string Month = "/api/payroll/months/2039/1";
    private const string LoginPassword = "QuanTri@2026";
    private const string SecondPassword = "Luong-cap-2!";

    /// <summary>Đặt (lần đầu) hoặc nhập mật khẩu cấp 2 rồi gắn header mở khóa vào client.</summary>
    public static async Task<string> UnlockAsync(HttpClient client, string loginPassword)
    {
        var (_, status) = await client.GetJsonAsync<PayrollLockStatusView>("/api/payroll/lock");
        var (response, body) = status.Data!.HasPassword
            ? await client.PostJsonAsync<PayrollUnlockView>("/api/payroll/lock/unlock", new { password = SecondPassword })
            : await client.PostJsonAsync<PayrollUnlockView>("/api/payroll/lock/setup", new { loginPassword, newPassword = SecondPassword });
        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Code)));
        Use(client, body.Data!.Token);
        return body.Data.Token;
    }

    [Fact]
    public async Task Payroll_stays_locked_until_the_second_password_is_entered()
    {
        var (admin, _) = await CreateAdminAsync();
        var (other, _) = await CreateAdminAsync();

        var (locked, lockedBody) = await admin.GetJsonAsync<object>(Month);
        var (export, _) = await admin.GetJsonAsync<object>($"{Month}/export");
        var (badLogin, badLoginBody) = await admin.PostJsonAsync<object>(
            "/api/payroll/lock/setup", new { loginPassword = "sai-mat-khau", newPassword = SecondPassword });
        var (same, sameBody) = await admin.PostJsonAsync<object>(
            "/api/payroll/lock/setup", new { loginPassword = LoginPassword, newPassword = LoginPassword });
        var token = await UnlockAsync(admin, LoginPassword);
        var (open, _) = await admin.GetJsonAsync<object>(Month);

        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        lockedBody.Errors.Should().Contain(e => e.Code == "PAYROLL_LOCKED");
        export.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        badLogin.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        badLoginBody.Errors.Should().Contain(e => e.Code == "INVALID_CURRENT_PASSWORD");
        same.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        sameBody.Errors.Should().Contain(e => e.Code == "PAYROLL_PASSWORD_SAME_AS_LOGIN");
        open.StatusCode.Should().Be(HttpStatusCode.OK);

        // Phiên mở khóa của người này không dùng được cho tài khoản khác, và không thay được access token
        await UnlockAsync(other, LoginPassword);
        Use(other, token);
        (await other.GetJsonAsync<object>(Month)).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var bare = factory.CreateHttpsClient();
        bare.UseToken(token);
        (await bare.GetJsonAsync<object>(Month)).Item1.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changing_the_password_ends_old_sessions_and_only_another_admin_can_reset_it()
    {
        var (admin, adminId) = await CreateAdminAsync();
        var (other, otherId) = await CreateAdminAsync();
        var oldToken = await UnlockAsync(admin, LoginPassword);

        var (changed, changedBody) = await admin.SendJsonAsync<PayrollUnlockView>(
            HttpMethod.Put, "/api/payroll/lock/password", new { currentPassword = SecondPassword, newPassword = "Mat-khau-moi-9" });
        changed.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", changedBody.Errors.Select(e => e.Code)));
        (await admin.GetJsonAsync<object>(Month)).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden, "token cũ hết hiệu lực: " + oldToken[..8]);
        Use(admin, changedBody.Data!.Token);
        (await admin.GetJsonAsync<object>(Month)).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        // Chưa mở khóa thì không đặt lại được cho ai; không tự đặt lại được cho mình
        (await other.SendJsonAsync<object>(HttpMethod.Delete, $"/api/payroll/lock/users/{adminId}")).Item1.StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        (await admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/payroll/lock/users/{adminId}")).Item1.StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        await UnlockAsync(other, LoginPassword);
        var (_, users) = await other.GetJsonAsync<List<PayrollLockUserView>>("/api/payroll/lock/users");
        users.Data!.Should().Contain(u => u.UserId == adminId).And.NotContain(u => u.UserId == otherId);
        (await other.SendJsonAsync<object>(HttpMethod.Delete, $"/api/payroll/lock/users/{adminId}")).Item1.StatusCode
            .Should().Be(HttpStatusCode.NoContent);

        (await admin.GetJsonAsync<object>(Month)).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await admin.GetJsonAsync<PayrollLockStatusView>("/api/payroll/lock")).Item2.Data!.HasPassword.Should().BeFalse();
    }

    [Fact]
    public async Task Repeated_wrong_passwords_lock_the_second_password_even_in_parallel()
    {
        var (admin, _) = await CreateAdminAsync();
        await UnlockAsync(admin, LoginPassword);

        var (_, first) = await admin.PostJsonAsync<object>("/api/payroll/lock/unlock", new { password = "sai-1" });
        var parallel = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => admin.PostJsonAsync<object>("/api/payroll/lock/unlock", new { password = $"sai-{i}" })));
        var (right, rightBody) = await admin.PostJsonAsync<object>("/api/payroll/lock/unlock", new { password = SecondPassword });

        first.Errors.Should().Contain(e => e.Code == "PAYROLL_PASSWORD_INCORRECT");
        parallel.Count(r => r.Item2.Errors.Any(e => e.Code == "PAYROLL_PASSWORD_INCORRECT"))
            .Should().BeLessThanOrEqualTo(3, "tối đa 5 lần thử tính cả lần đầu và lần làm khóa");
        right.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        rightBody.Errors.Should().Contain(e => e.Code == "PAYROLL_PASSWORD_LOCKED_OUT", "đang khóa thì mật khẩu đúng cũng bị từ chối");
    }

    /// <summary>D-84: người chỉ có quyền kế toán tự đặt và mở khóa được, nhưng mở khóa không cấp thêm quyền lương.</summary>
    [Fact]
    public async Task Accounting_only_user_can_unlock_accounting_but_not_payroll()
    {
        const string staffPassword = "GiaoVien@2026";
        const string overview = "/api/accounting/overview?year=2039&month=1";
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (accountant, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.AccountingManage);
        var (other, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.AttemptGrade);

        var (locked, lockedBody) = await accountant.GetJsonAsync<object>(overview);
        locked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        lockedBody.Errors.Should().Contain(e => e.Code == "PAYROLL_LOCKED");

        await UnlockAsync(accountant, staffPassword);
        (await accountant.GetJsonAsync<object>(overview)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var url in new[] { Month, "/api/payroll/lock/users" })
        {
            var (denied, deniedBody) = await accountant.GetJsonAsync<object>(url);
            denied.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            deniedBody.Errors.Should().NotContain(e => e.Code == "PAYROLL_LOCKED", "thiếu quyền chứ không phải chưa mở khóa");
        }

        // Không có quyền lương lẫn kế toán: không đặt, không xem được trạng thái mật khẩu cấp 2
        (await other.GetJsonAsync<object>("/api/payroll/lock")).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await other.PostJsonAsync<object>("/api/payroll/lock/setup", new { loginPassword = staffPassword, newPassword = SecondPassword }))
            .Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await other.PostJsonAsync<object>("/api/payroll/lock/unlock", new { password = SecondPassword }))
            .Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static void Use(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Remove(Header);
        client.DefaultRequestHeaders.Add(Header, token);
    }

    private async Task<(HttpClient Client, Guid UserId)> CreateAdminAsync()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var userName = ApiClientExtensions.UniqueName("qt");
        var (_, created) = await kit.Admin.PostJsonAsync<UserWithPassword>(
            "/api/users", new { userName, email = $"{userName}@test.vn", fullName = "Quản Trị " + userName, password = LoginPassword });
        var (_, roles) = await kit.Admin.GetJsonAsync<List<RoleItem>>("/api/roles");
        var roleId = roles.Data!.Single(r => r.Code == Role.AdminCode).Id;
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/users/{created.Data!.User.Id}/roles", new { roleIds = new[] { roleId } });
        var client = factory.CreateHttpsClient();
        await client.LoginAsync(userName, LoginPassword);
        return (client, created.Data.User.Id);
    }
}
