using ELearning.Application.LiveRooms;

namespace ELearning.ApiTests.Classes;

/// <summary>Thay Zoom thật khi test: chỉ <see cref="GoodSecret"/> là đúng.</summary>
public sealed class FakeZoomCredentialChecker : IZoomCredentialChecker
{
    public const string GoodSecret = "good-secret-from-page";

    public Task<ZoomCheckResult> CheckAsync(ZoomCredentials credentials, CancellationToken ct) =>
        Task.FromResult(credentials.ClientSecret == GoodSecret ? ZoomCheckResult.Valid : ZoomCheckResult.Invalid);
}
