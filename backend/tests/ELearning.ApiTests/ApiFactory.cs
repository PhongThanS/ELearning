using ELearning.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ELearning.ApiTests;

/// <summary>
/// Chạy API thật (môi trường Development, có seed tài khoản demo) trên database PostgreSQL tạm,
/// kết nối bằng tài khoản quyền tối thiểu như ở production.
/// Đồng hồ là FakeTimeProvider để test ân hạn / hết hạn.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminUserName = "admin";
    public const string AdminPassword = "Admin@123456";
    public const string ZoomClientId = "zoom-client-id-test";
    public const string ZoomClientSecret = "zoom-client-secret-test";
    public const string StudentUserName = "student01";
    public const string StudentPassword = "Student@123456";

    private readonly SqlServerTestDatabase _database = new();
    private string _appConnection = null!;

    /// <summary>Thư mục ảnh riêng cho mỗi factory (Media:RootPath), xóa khi xong.</summary>
    public string MediaRoot { get; } = Path.Combine(Path.GetTempPath(), $"elearning-media-{Guid.NewGuid():N}");

    public FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    public Classes.FakeZaloSender ZaloSender { get; } = new();

    /// <summary>Nới rộng để các test chung một địa chỉ IP không chặn nhau.</summary>
    protected static readonly IReadOnlyDictionary<string, int> RelaxedRateLimits = new Dictionary<string, int>
    {
        ["AuthLoginPerMinute"] = 10_000,
        ["AuthRefreshPerMinute"] = 10_000,
        ["AnonymousPerMinute"] = 100_000,
        ["DefaultPerMinute"] = 100_000,
        ["AttemptActionPerMinute"] = 100_000,
        ["AttemptWritePerMinute"] = 100_000,
        ["AttemptWriteBurst"] = 100_000,
    };

    /// <summary>Mức ghi đè mục RateLimits; test rate limit dùng factory riêng, để trống là chạy với mức mặc định.</summary>
    protected virtual IReadOnlyDictionary<string, int> RateLimits => RelaxedRateLimits;

    public async Task InitializeAsync()
    {
        await _database.InitializeAsync();
        _appConnection = await _database.CreateAppUserAsync();
    }

    /// <summary>Đưa database về một migration (null: mới nhất) như bước migrate lúc deploy; API không có quyền tự làm.</summary>
    public Task MigrateDatabaseAsync(string? target) => _database.MigrateAsync(target);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
        if (Directory.Exists(MediaRoot))
        {
            Directory.Delete(MediaRoot, recursive: true);
        }
    }

    /// <summary>Client HTTPS; cookie refresh token được test tự quản lý (đọc Set-Cookie, gửi header Cookie).</summary>
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", _appConnection);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        builder.UseSetting("Zoom:ClientId", ZoomClientId);
        builder.UseSetting("Zoom:ClientSecret", ZoomClientSecret);
        builder.UseSetting("Seed:DevPassword", StudentPassword);
        foreach (var (name, limit) in RateLimits)
        {
            builder.UseSetting($"RateLimits:{name}", limit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        builder.UseSetting("Exam:ExpirationWorkerEnabled", "false");
        builder.UseSetting("Monitoring:SnapshotEnabled", "false");
        // Test tự gọi IQuestionFingerprintService.BackfillAsync
        builder.UseSetting("QuestionSimilarity:WorkerEnabled", "false");
        builder.UseSetting("Media:RootPath", MediaRoot);
        // Gửi Zalo: bật provider Log nhưng thay sender bằng bản giả; test tự gọi IZaloDispatchService thay cho job nền
        builder.UseSetting("Zalo:Provider", "Log");
        builder.UseSetting("Zalo:WorkerEnabled", "false");
        builder.UseSetting("Zalo:SendIntervalMs", "0");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);

            services.RemoveAll<ELearning.Application.Zalo.IZaloSender>();
            services.AddSingleton<ELearning.Application.Zalo.IZaloSender>(ZaloSender);

            services.RemoveAll<ELearning.Application.LiveRooms.IZoomCredentialChecker>();
            services.AddSingleton<ELearning.Application.LiveRooms.IZoomCredentialChecker, Classes.FakeZoomCredentialChecker>();

            // Không gọi YouTube thật khi test
            services.RemoveAll<ELearning.Application.Videos.IYoutubeMetadataClient>();
            services.AddSingleton<ELearning.Application.Videos.IYoutubeMetadataClient, Videos.FakeYoutubeMetadataClient>();
        });
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}
