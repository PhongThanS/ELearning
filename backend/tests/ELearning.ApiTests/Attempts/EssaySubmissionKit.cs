using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ELearning.ApiTests.Admin;

namespace ELearning.ApiTests.Attempts;

public sealed record AnswerImage(Guid Id, string Url, int SizeBytes, int Order);

/// <summary>Đề có câu tự luận chấm tay và ảnh bài làm (D-80).</summary>
internal static class EssaySubmissionKit
{
    /// <summary>1x1 pixel, đúng định dạng thật (server nhận diện theo nội dung).</summary>
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static object Essay(string content = "Trình bày lời giải.", decimal score = 3) =>
        new { content, questionType = "ESSAY", defaultScore = score, explanation = "LOIGIAI-MAU" };

    /// <summary>JPEG hợp lệ phần đầu, độn cho đủ dung lượng.</summary>
    public static byte[] Jpeg(int size = 2000)
    {
        var bytes = new byte[size];
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01 }.CopyTo(bytes, 0);
        return bytes;
    }

    public static async Task<(HttpResponseMessage Response, Envelope<List<AnswerImage>> Body)> UploadAsync(
        HttpClient client, Guid attemptId, Guid questionId, byte[] content, string fileName = "trang.jpg")
    {
        using var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var form = new MultipartFormDataContent { { file, "file", fileName } };
        var response = await client.PostAsync($"/api/student/attempts/{attemptId}/questions/{questionId}/images", form);
        var text = await response.Content.ReadAsStringAsync();
        return (response, JsonSerializer.Deserialize<Envelope<List<AnswerImage>>>(text, ApiClientExtensions.Json)!);
    }

    public static async Task<Guid> CreateClassAsync(AttemptTestKit kit, string name, Guid? homeroomTeacherId, params Guid[] studentIds)
    {
        var (response, body) = await kit.Admin.PostJsonAsync<ClassRef>(
            "/api/classes", new { code = ApiClientExtensions.UniqueName("TL-"), name, homeroomTeacherId });
        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", body.Errors.Select(e => e.Code)));
        await kit.Admin.PostJsonAsync<object>($"/api/classes/{body.Data!.Id}/students", new { userIds = studentIds });
        return body.Data.Id;
    }

    public static async Task<(HttpClient Client, Guid Id, string Email)> CreateStaffAsync(ApiFactory factory, AttemptTestKit kit, params string[] permissions)
    {
        var (_, all) = await kit.Admin.GetJsonAsync<List<PermissionItem>>("/api/permissions");
        var (_, role) = await kit.Admin.PostJsonAsync<RoleItem>("/api/roles", new
        {
            code = ApiClientExtensions.UniqueName("GV_").ToUpperInvariant(),
            name = "Giáo viên",
            permissionIds = all.Data!.Where(p => permissions.Contains(p.Code)).Select(p => p.Id).ToArray(),
        });
        var userName = ApiClientExtensions.UniqueName("gv");
        const string password = "GiaoVien@2026";
        var email = $"{userName}@example.test";
        var (response, created) = await kit.Admin.PostJsonAsync<UserWithPassword>(
            "/api/users", new { userName, email, fullName = "Cô Giáo", password, roleIds = new[] { role.Data!.Id } });
        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", created.Errors.Select(e => e.Code)));
        var client = factory.CreateHttpsClient();
        await client.LoginAsync(userName, password);
        return (client, created.Data!.User.Id, email);
    }

    public sealed record ClassRef(Guid Id);
}
