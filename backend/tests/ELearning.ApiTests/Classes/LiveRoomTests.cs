using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ELearning.ApiTests.Attempts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ELearning.ApiTests.Classes;

public sealed record LiveRoom(
    Guid ClassroomId, string ClassroomName, bool HasRoom, string? MeetingNumber, string? JoinUrl, bool CanManage, bool Embedded, string? Passcode);

public sealed record LiveRoomJoin(string Signature, string MeetingNumber, string Passcode, string UserName);

public sealed record MyLiveRoom(Guid ClassroomId, string ClassroomName);

/// <summary>Phòng học Zoom của lớp (D-109).</summary>
[Collection(ApiCollection.Name)]
public class LiveRoomTests(ApiFactory factory)
{
    private const string Link = "https://us05web.zoom.us/j/84512345678?pwd=abc.1";

    [Fact]
    public async Task Class_member_joins_with_a_valid_signature_and_never_sees_the_secret()
    {
        var (kit, classroom, student) = await CreateClassWithStudentAsync();
        await SetRoomAsync(kit.Admin, classroom);

        var (_, mine) = await student.GetJsonAsync<List<MyLiveRoom>>("/api/live-rooms");
        var (_, room) = await student.GetJsonAsync<LiveRoom>($"/api/live-rooms/{classroom}");
        var (joined, join) = await student.PostJsonAsync<LiveRoomJoin>($"/api/live-rooms/{classroom}/join");

        mine.Data!.Should().ContainSingle(r => r.ClassroomId == classroom);
        room.Data!.HasRoom.Should().BeTrue();
        room.Data.CanManage.Should().BeFalse();
        room.Data.Embedded.Should().BeTrue();
        room.Data.Passcode.Should().BeNull("mật mã chỉ hiện ở form của người quản lý phòng");
        room.Data.JoinUrl.Should().Be("https://zoom.us/j/84512345678?pwd=abc.1");

        joined.StatusCode.Should().Be(HttpStatusCode.OK);
        (await joined.Content.ReadAsStringAsync()).Should().NotContain(ApiFactory.ZoomClientSecret);
        join.Data!.MeetingNumber.Should().Be("84512345678");
        join.Data.Passcode.Should().Be("abc.1", "mã trong link luôn khớp số phòng nên được dùng trước mật mã gõ tay");
        join.Data.UserName.Should().NotBeNullOrWhiteSpace();

        var parts = join.Data.Signature.Split('.');
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(ApiFactory.ZoomClientSecret), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
        parts[2].Should().Be(Base64Url.EncodeToString(expected));
        using var payload = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
        payload.RootElement.GetProperty("appKey").GetString().Should().Be(ApiFactory.ZoomClientId);
        payload.RootElement.GetProperty("mn").GetString().Should().Be("84512345678");
        payload.RootElement.GetProperty("role").GetInt32().Should().Be(0);
        var lifetime = payload.RootElement.GetProperty("exp").GetInt64() - payload.RootElement.GetProperty("iat").GetInt64();
        lifetime.Should().BeInRange(1800, 172800, "Zoom chỉ nhận chữ ký từ 30 phút tới 48 giờ");
    }

    [Fact]
    public async Task Student_of_another_class_gets_not_found_and_member_cannot_change_the_room()
    {
        var (kit, classroom, member) = await CreateClassWithStudentAsync();
        await SetRoomAsync(kit.Admin, classroom);
        var (outsider, _, _) = await kit.CreateStudentAsync();

        var (read, _) = await outsider.GetJsonAsync<object>($"/api/live-rooms/{classroom}");
        var (join, _) = await outsider.PostJsonAsync<object>($"/api/live-rooms/{classroom}/join");
        var (_, none) = await outsider.GetJsonAsync<List<MyLiveRoom>>("/api/live-rooms");
        var (change, _) = await member.SendJsonAsync<object>(HttpMethod.Put, $"/api/live-rooms/{classroom}", new { link = Link });
        var (remove, _) = await member.SendJsonAsync<object>(HttpMethod.Delete, $"/api/live-rooms/{classroom}");

        read.StatusCode.Should().Be(HttpStatusCode.NotFound);
        join.StatusCode.Should().Be(HttpStatusCode.NotFound);
        none.Data!.Should().BeEmpty();
        change.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        remove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Inactive_class_closes_the_room_for_students()
    {
        var (kit, classroom, student) = await CreateClassWithStudentAsync();
        await SetRoomAsync(kit.Admin, classroom);
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/classes/{classroom}/status", new { isActive = false });

        var (join, _) = await student.PostJsonAsync<object>($"/api/live-rooms/{classroom}/join");
        var (_, mine) = await student.GetJsonAsync<List<MyLiveRoom>>("/api/live-rooms");

        join.StatusCode.Should().Be(HttpStatusCode.NotFound);
        mine.Data!.Should().BeEmpty();
    }

    [Fact]
    public async Task Link_is_validated_and_room_can_be_removed_and_class_deleted()
    {
        var (kit, classroom, student) = await CreateClassWithStudentAsync();

        var (bad, badBody) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/live-rooms/{classroom}", new { link = "https://meet.google.com/abc" });
        var (noRoom, noRoomBody) = await student.PostJsonAsync<object>($"/api/live-rooms/{classroom}/join");
        await SetRoomAsync(kit.Admin, classroom);
        var (removed, removedBody) = await kit.Admin.SendJsonAsync<LiveRoom>(HttpMethod.Delete, $"/api/live-rooms/{classroom}");
        await SetRoomAsync(kit.Admin, classroom);
        var (deleted, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/classes/{classroom}");

        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badBody.Errors.Single().Code.Should().Be("ZOOM_LINK_INVALID");
        noRoom.StatusCode.Should().Be(HttpStatusCode.NotFound);
        noRoomBody.Errors.Single().Code.Should().Be("LIVE_ROOM_NOT_FOUND");
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        removedBody.Data!.HasRoom.Should().BeFalse();
        deleted.IsSuccessStatusCode.Should().BeTrue("phòng Zoom không được chặn việc xóa lớp");
    }

    [Fact]
    public async Task Without_zoom_app_the_room_can_only_be_opened_in_the_zoom_client()
    {
        var (kit, classroom, _) = await CreateClassWithStudentAsync();
        await SetRoomAsync(kit.Admin, classroom);
        await using var unconfigured = factory.WithWebHostBuilder(b => b.UseSetting("Zoom:ClientId", "").UseSetting("Zoom:ClientSecret", ""));
        var admin = unconfigured.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);

        var (_, room) = await admin.GetJsonAsync<LiveRoom>($"/api/live-rooms/{classroom}");
        var (join, body) = await admin.PostJsonAsync<object>($"/api/live-rooms/{classroom}/join");

        room.Data!.Embedded.Should().BeFalse();
        room.Data.JoinUrl.Should().StartWith("https://zoom.us/j/");
        join.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body.Errors.Single().Code.Should().Be("ZOOM_NOT_CONFIGURED");
    }

    private static async Task SetRoomAsync(HttpClient admin, Guid classroom)
    {
        var (response, body) = await admin.SendJsonAsync<LiveRoom>(HttpMethod.Put, $"/api/live-rooms/{classroom}", new { link = Link, passcode = "123456" });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Data!.Passcode.Should().Be("123456");
    }

    private async Task<(AttemptTestKit Kit, Guid Classroom, HttpClient Student)> CreateClassWithStudentAsync()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var (_, created) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("ZM-"), name = "Lớp học Zoom" });
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{created.Data!.Id}/students", new { userIds = new[] { studentId } });
        return (kit, created.Data.Id, student);
    }
}
