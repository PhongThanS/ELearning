using System.Net;
using ELearning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace ELearning.ApiTests.Auth;

/// <summary>API tin proxy ở mạng 172.28.0.0/24 như production; test tự chọn địa chỉ của máy đang kết nối tới API.</summary>
public sealed class ReverseProxyApiFactory : ApiFactory
{
    public const string PeerHeader = "X-Test-Peer";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("ReverseProxy:KnownNetworks:0", "172.28.0.0/24");
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, PeerAddressFilter>());
    }

    // TestServer không có địa chỉ kết nối thật nên phải gán trước UseForwardedHeaders
    private sealed class PeerAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[PeerHeader].ToString());
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}

/// <summary>
/// CS-109, CS-113: API dùng IP và giao thức do Nginx báo, và chỉ tin Nginx. Phần Nginx lấy hai giá trị này từ Cloudflare Tunnel
/// được kiểm ở deploy/nginx/test/run.sh.
/// </summary>
public class ReverseProxyTests(ReverseProxyApiFactory factory) : IClassFixture<ReverseProxyApiFactory>
{
    private const string Nginx = "172.28.0.5";

    [Theory]
    [InlineData(Nginx, "https", "203.0.113.9", true)]
    [InlineData(Nginx, "https", "2001:db8::9", true)]
    [InlineData(Nginx, "http", "203.0.113.10", false)]
    [InlineData("198.51.100.7", "https", "198.51.100.7", false)]
    public async Task Session_uses_client_address_and_scheme_reported_by_trusted_proxy_only(
        string peer, string scheme, string expectedIp, bool expectSecure)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });
        client.DefaultRequestHeaders.Add(ReverseProxyApiFactory.PeerHeader, peer);
        client.DefaultRequestHeaders.Add("X-Forwarded-For", peer == Nginx ? expectedIp : "203.0.113.99");
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", scheme);

        var (response, _) = await client.PostJsonAsync<LoginData>(
            "/api/auth/login", new { userName = ApiFactory.StudentUserName, password = ApiFactory.StudentPassword });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var cookie = response.Headers.GetValues(HeaderNames.SetCookie).Single(c => c.StartsWith("elearning_rt=", StringComparison.Ordinal));
        cookie.Contains("; secure", StringComparison.OrdinalIgnoreCase).Should().Be(expectSecure);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        (await db.RefreshTokens.CountAsync(t => t.CreatedByIp == expectedIp)).Should().Be(1);
        (await db.RefreshTokens.AnyAsync(t => t.CreatedByIp == "203.0.113.99")).Should().BeFalse();
    }
}
