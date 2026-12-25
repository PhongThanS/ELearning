using System.Net;

namespace ELearning.ApiTests.Auth;

/// <summary>Factory riêng với giới hạn theo IP thấp để kiểm tra 429 (docs/07-bao-mat.md mục 5).</summary>
public sealed class LowRateLimitApiFactory : ApiFactory
{
    protected override IReadOnlyDictionary<string, int> RateLimits { get; } =
        new Dictionary<string, int>(RelaxedRateLimits) { ["AuthLoginPerMinute"] = 3, ["AnonymousPerMinute"] = 5 };
}

/// <summary>Giới hạn lấy từ appsettings.json như khi chạy thật.</summary>
public sealed class DefaultRateLimitApiFactory : ApiFactory
{
    protected override IReadOnlyDictionary<string, int> RateLimits { get; } = new Dictionary<string, int>();
}

public class RateLimitTests(LowRateLimitApiFactory factory) : IClassFixture<LowRateLimitApiFactory>
{
    [Fact]
    public async Task Login_is_rate_limited_with_retry_after()
    {
        var client = factory.CreateHttpsClient();
        HttpResponseMessage? last = null;
        Envelope<object>? lastBody = null;

        for (var i = 0; i < 4; i++)
        {
            (last, lastBody) = await client.PostJsonAsync<object>("/api/auth/login", new { userName = "x", password = "y" });
        }

        last!.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        lastBody!.Errors.Single().Code.Should().Be("RATE_LIMITED");
        last.Headers.RetryAfter.Should().NotBeNull();
    }

    [Fact]
    public async Task Anonymous_requests_are_still_limited_per_ip()
    {
        var client = factory.CreateHttpsClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            statuses.Add((await client.GetJsonAsync<object>("/api/auth/registration-status")).Response.StatusCode);
        }

        statuses.Take(5).Should().OnlyContain(s => s == HttpStatusCode.OK);
        statuses[5].Should().Be(HttpStatusCode.TooManyRequests);
    }
}

/// <summary>CS-108: cả phòng thi dùng chung một IP phải vào được với mức giới hạn mặc định.</summary>
public class DefaultRateLimitTests(DefaultRateLimitApiFactory factory) : IClassFixture<DefaultRateLimitApiFactory>
{
    /// <summary>Chỉ tiêu 500 lượt bắt đầu trong 60 giây (docs/01-tong-quan.md mục 6).</summary>
    private const int Students = 500;

    [Fact]
    public async Task A_full_room_behind_one_ip_can_open_the_login_page_and_sign_in()
    {
        var client = factory.CreateHttpsClient();
        var statuses = new System.Collections.Concurrent.ConcurrentBag<HttpStatusCode>();

        await Parallel.ForEachAsync(Enumerable.Range(0, Students), new ParallelOptions { MaxDegreeOfParallelism = 16 }, async (i, _) =>
        {
            // Mỗi người: khôi phục phiên, đọc cờ tự đăng ký, đăng nhập
            statuses.Add((await client.PostJsonAsync<object>("/api/auth/refresh", csrf: true)).Response.StatusCode);
            statuses.Add((await client.GetJsonAsync<object>("/api/auth/registration-status")).Response.StatusCode);
            statuses.Add((await client.PostJsonAsync<object>("/api/auth/login", new { userName = $"khong-co-{i}", password = "x" })).Response.StatusCode);
        });

        statuses.Should().HaveCount(Students * 3);
        statuses.Count(s => s == HttpStatusCode.TooManyRequests).Should().Be(0);
    }

    /// <summary>
    /// Token hết hạn thì server coi là chưa đăng nhập. Nhiều máy cùng IP hết hạn một lúc phải nhận 401 để tự làm mới phiên,
    /// không được nhận 429 vì dùng chung mức 10 hoặc 20 request của một người.
    /// </summary>
    [Fact]
    public async Task Expired_sessions_behind_one_ip_get_401_not_429_on_attempt_endpoints()
    {
        var client = factory.CreateHttpsClient();
        for (var i = 0; i < 40; i++)
        {
            var attempt = $"/api/student/attempts/{Guid.NewGuid()}";
            (await client.SendJsonAsync<object>(HttpMethod.Put, $"{attempt}/answers", new { answers = Array.Empty<object>() }))
                .Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "lần lưu thứ {0}", i + 1);
            (await client.PostJsonAsync<object>($"{attempt}/submit"))
                .Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "lần nộp thứ {0}", i + 1);
        }
    }

    [Fact]
    public async Task Signed_in_users_keep_their_own_limits()
    {
        var client = factory.CreateHttpsClient();
        await client.LoginAsync(ApiFactory.StudentUserName, ApiFactory.StudentPassword);

        var submits = new List<HttpStatusCode>();
        for (var i = 0; i < 11; i++)
        {
            submits.Add((await client.PostJsonAsync<object>($"/api/student/attempts/{Guid.NewGuid()}/submit")).Response.StatusCode);
        }

        submits.Take(10).Should().OnlyContain(s => s == HttpStatusCode.NotFound);
        submits[10].Should().Be(HttpStatusCode.TooManyRequests, "nộp bài tối đa 10 lần mỗi phút mỗi người");
        (await client.GetJsonAsync<object>("/api/auth/me")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
