using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ELearning.Application.LiveRooms;
using Microsoft.Extensions.Logging;

namespace ELearning.Infrastructure.Zoom;

/// <summary>
/// Kiểm tra cặp mã bằng cách đổi một mã ủy quyền giả ở máy chủ OAuth của Zoom (D-110): sai cặp mã thì Zoom trả <c>invalid_client</c>,
/// đúng cặp mã thì Zoom chê mã ủy quyền. Không lấy hay lưu token nào.
/// </summary>
internal sealed class ZoomCredentialChecker(HttpClient http, ILogger<ZoomCredentialChecker> logger) : IZoomCredentialChecker
{
    public const string BaseAddress = "https://zoom.us/";

    private sealed record OAuthError([property: JsonPropertyName("error")] string? Error);

    public async Task<ZoomCheckResult> CheckAsync(ZoomCredentials credentials, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "oauth/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = "connection-check" }),
        };
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.ClientId}:{credentials.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        try
        {
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadFromJsonAsync<OAuthError>(ct);
            logger.LogInformation("Kiểm tra mã ứng dụng Zoom: HTTP {Status}, {Error}", (int)response.StatusCode, body?.Error);
            return body?.Error switch
            {
                "invalid_client" => ZoomCheckResult.Invalid,
                "invalid_grant" or "invalid_request" => ZoomCheckResult.Valid,
                _ => ZoomCheckResult.Unreachable,
            };
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(e, "Không hỏi được Zoom để kiểm tra mã ứng dụng");
            return ZoomCheckResult.Unreachable;
        }
    }
}
