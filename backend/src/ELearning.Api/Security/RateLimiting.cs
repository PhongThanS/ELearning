using System.Diagnostics;
using System.Globalization;
using System.Threading.RateLimiting;
using ELearning.Api.Common;
using ELearning.Infrastructure.Security;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.AspNetCore.RateLimiting;

namespace ELearning.Api.Security;

/// <summary>Các policy rate limit (docs/07-bao-mat.md mục 5).</summary>
public static class RateLimitPolicies
{
    public const string AuthLogin = "auth-login";
    public const string AuthRefresh = "auth-refresh";
    public const string AttemptWrite = "attempt-write";
    public const string AttemptAction = "attempt-action";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimits");
        int Limit(string name, int fallback) => section.GetValue(name, fallback);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;

            options.AddPolicy(AuthLogin, ctx => RateLimitPartition.GetFixedWindowLimiter(
                $"login:{IpKey(ctx)}",
                _ => FixedWindow(Limit("AuthLoginPerMinute", 600))));

            options.AddPolicy(AuthRefresh, ctx => RateLimitPartition.GetFixedWindowLimiter(
                $"refresh:{IpKey(ctx)}",
                _ => FixedWindow(Limit("AuthRefreshPerMinute", 1200))));

            options.AddPolicy(AttemptWrite, ctx => UserId(ctx) is { } userId
                ? RateLimitPartition.GetTokenBucketLimiter(
                    $"attempt-write:{userId}",
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = Limit("AttemptWriteBurst", 20),
                        TokensPerPeriod = Limit("AttemptWritePerMinute", 60),
                        ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    })
                : AnonymousPartition(ctx));

            options.AddPolicy(AttemptAction, ctx => UserId(ctx) is { } userId
                ? RateLimitPartition.GetFixedWindowLimiter(
                    $"attempt-action:{userId}",
                    _ => FixedWindow(Limit("AttemptActionPerMinute", 10)))
                : AnonymousPartition(ctx));

            // GlobalLimiter chạy trước policy và áp cho mọi request, nên phải tự bỏ qua endpoint đã có giới hạn riêng
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
            {
                if (ctx.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>() is not null)
                {
                    return RateLimitPartition.GetNoLimiter("own-policy");
                }

                return UserId(ctx) is { } userId
                    ? RateLimitPartition.GetFixedWindowLimiter($"default:{userId}", _ => FixedWindow(Limit("DefaultPerMinute", 300)))
                    : AnonymousPartition(ctx);
            });
        });

        return services;

        // Chưa đăng nhập hoặc token đã hết hạn: cả phòng thi chung một IP dùng chung mức này
        RateLimitPartition<string> AnonymousPartition(HttpContext ctx) => RateLimitPartition.GetFixedWindowLimiter(
            $"anonymous:{IpKey(ctx)}",
            _ => FixedWindow(Limit("AnonymousPerMinute", 3000)));
    }

    private static FixedWindowRateLimiterOptions FixedWindow(int permitLimit) => new()
    {
        PermitLimit = permitLimit,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
        AutoReplenishment = true,
    };

    private static string IpKey(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string? UserId(HttpContext ctx) => ctx.User.FindFirst(AuthClaimTypes.Subject)?.Value;

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken ct)
    {
        var response = context.HttpContext.Response;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var error = new Error(ErrorType.RateLimited, ErrorCodes.RateLimited, "Bạn thao tác quá nhanh. Vui lòng thử lại sau.");
        await response.WriteAsJsonAsync(
            ApiResponse.Fail(error, Activity.Current?.Id ?? context.HttpContext.TraceIdentifier), ct);
    }
}
