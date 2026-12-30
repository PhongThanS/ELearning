using System.Buffers.Text;
using System.Net;
using System.Text;
using ELearning.ApiTests.Attempts;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.LiveRooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Classes;

public sealed record ZoomSetting(bool Connected, string? ClientId, bool FromServer, bool SecretUnreadable, DateTime? UpdatedAt);

public sealed record ZoomCheck(string Result);

/// <summary>Quản trị viên tự nhập mã ứng dụng Zoom (D-110).</summary>
[Collection(ApiCollection.Name)]
public class ZoomSettingTests(ApiFactory factory) : IAsyncLifetime
{
    private const string Url = "/api/admin/zoom-setting";

    public Task InitializeAsync() => Task.CompletedTask;

    /// <summary>Trả cài đặt chung về như cũ cho các test khác.</summary>
    public async Task DisposeAsync() => await (await AdminAsync()).SendJsonAsync<object>(HttpMethod.Delete, Url);

    [Fact]
    public async Task Saved_codes_take_effect_at_once_and_secret_is_encrypted_and_never_returned()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, before) = await kit.Admin.GetJsonAsync<ZoomSetting>(Url);

        var (saved, savedBody) = await SetAsync(kit.Admin, "page-client-id", FakeZoomCredentialChecker.GoodSecret);

        before.Data!.FromServer.Should().BeTrue("chưa nhập thì dùng cấu hình máy chủ");
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        savedBody.Data!.Should().Match<ZoomSetting>(s => s.Connected && !s.FromServer && !s.SecretUnreadable && s.ClientId == "page-client-id");
        (await saved.Content.ReadAsStringAsync()).Should().NotContain(FakeZoomCredentialChecker.GoodSecret);

        // Database và nhật ký không chứa bí mật dạng rõ
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        (await db.SystemSettings.SingleAsync(s => s.Key == "Zoom.MeetingSdk")).Value.Should().NotContain(FakeZoomCredentialChecker.GoodSecret);
        var logs = await db.AuditLogs.Where(l => l.Action == "ZOOM_CONNECTION_CHANGED").ToListAsync();
        logs.Should().NotBeEmpty().And.OnlyContain(l => l.NewValue == null || !l.NewValue.Contains(FakeZoomCredentialChecker.GoodSecret));

        // Chữ ký vào phòng dùng ngay mã mới
        var (_, classroom) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("ZS-"), name = "Lớp Zoom" });
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/live-rooms/{classroom.Data!.Id}", new { link = "84512345678" });
        var (_, join) = await kit.Admin.PostJsonAsync<LiveRoomJoin>($"/api/live-rooms/{classroom.Data.Id}/join");
        Encoding.UTF8.GetString(Base64Url.DecodeFromChars(join.Data!.Signature.Split('.')[1])).Should().Contain("page-client-id");
    }

    [Fact]
    public async Task Check_tells_right_codes_from_wrong_ones()
    {
        var admin = await AdminAsync();
        await SetAsync(admin, "page-client-id", "wrong-secret-value");
        var (_, wrong) = await admin.PostJsonAsync<ZoomCheck>($"{Url}/check");
        await SetAsync(admin, "page-client-id", FakeZoomCredentialChecker.GoodSecret);
        var (_, right) = await admin.PostJsonAsync<ZoomCheck>($"{Url}/check");

        wrong.Data!.Result.Should().Be("INVALID");
        right.Data!.Result.Should().Be("VALID");
    }

    [Fact]
    public async Task Blank_secret_keeps_the_saved_one_only_for_the_same_client_id()
    {
        var admin = await AdminAsync();
        await SetAsync(admin, "page-client-id", FakeZoomCredentialChecker.GoodSecret);

        var (same, _) = await SetAsync(admin, "page-client-id", "");
        var (_, check) = await admin.PostJsonAsync<ZoomCheck>($"{Url}/check");
        var (other, otherBody) = await SetAsync(admin, "another-client-id", "");
        var (cut, cutBody) = await SetAsync(admin, "CxNWJYVySyOKEb…", "secret-value");

        same.StatusCode.Should().Be(HttpStatusCode.OK);
        check.Data!.Result.Should().Be("VALID");
        other.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        otherBody.Errors.Single().Code.Should().Be("ZOOM_CLIENT_SECRET_INVALID");
        cut.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        cutBody.Errors.Single().Code.Should().Be("ZOOM_CLIENT_ID_INVALID");
    }

    [Fact]
    public async Task Unreadable_secret_asks_for_new_codes_and_students_have_no_access()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        await SetAsync(kit.Admin, "page-client-id", FakeZoomCredentialChecker.GoodSecret);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var setting = await db.SystemSettings.SingleAsync(s => s.Key == "Zoom.MeetingSdk");
            setting.UpdateValue("""{"ClientId":"page-client-id","Secret":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""", DateTime.UtcNow, null);
            await db.SaveChangesAsync(CancellationToken.None);
        }

        var (_, broken) = await kit.Admin.GetJsonAsync<ZoomSetting>(Url);
        var (student, _, _) = await kit.CreateStudentAsync();
        var (read, _) = await student.GetJsonAsync<object>(Url);
        var (write, _) = await SetAsync(student, "page-client-id", "secret-value");

        broken.Data!.Connected.Should().BeFalse();
        broken.Data.SecretUnreadable.Should().BeTrue();
        read.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static Task<(HttpResponseMessage Response, Envelope<ZoomSetting> Body)> SetAsync(HttpClient client, string clientId, string clientSecret) =>
        client.SendJsonAsync<ZoomSetting>(HttpMethod.Put, Url, new { clientId, clientSecret });

    private async Task<HttpClient> AdminAsync()
    {
        var client = factory.CreateHttpsClient();
        await client.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        return client;
    }
}
