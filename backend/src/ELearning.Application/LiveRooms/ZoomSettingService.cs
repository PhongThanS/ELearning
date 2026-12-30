using System.Text.Json;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Settings;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.LiveRooms;

/// <param name="Connected">Có đủ hai mã để nhúng Zoom.</param>
/// <param name="FromServer">Đang dùng mã khai báo trong cấu hình máy chủ, chưa có mã lưu ở trang này.</param>
/// <param name="SecretUnreadable">Có mã đã lưu nhưng không giải mã được (khóa JWT đã đổi): phải nhập lại.</param>
public sealed record ZoomSettingDto(bool Connected, string? ClientId, bool FromServer, bool SecretUnreadable, DateTime? UpdatedAt);

/// <param name="ClientSecret">Bỏ trống = giữ mã đang lưu (chỉ khi Client ID không đổi).</param>
public sealed record SetZoomSettingRequest(string? ClientId, string? ClientSecret);

public enum ZoomCheckResult
{
    Valid,
    Invalid,
    Unreachable,
}

public sealed record ZoomCheckDto(ZoomCheckResult Result);

public sealed record ZoomCredentials(string ClientId, string ClientSecret);

/// <summary>Hỏi Zoom xem Client ID và Client Secret có đúng không.</summary>
public interface IZoomCredentialChecker
{
    Task<ZoomCheckResult> CheckAsync(ZoomCredentials credentials, CancellationToken ct);
}

/// <summary>Kết nối Zoom do quản trị viên nhập trên giao diện (D-110); chưa nhập thì dùng section "Zoom" của máy chủ.</summary>
public interface IZoomSettingService
{
    Task<ZoomCredentials?> GetCredentialsAsync(CancellationToken ct);

    Task<ZoomSettingDto> GetAsync(CancellationToken ct);

    Task<Result<ZoomSettingDto>> SetAsync(SetZoomSettingRequest request, CancellationToken ct);

    Task<ZoomSettingDto> RemoveAsync(CancellationToken ct);

    Task<Result<ZoomCheckDto>> CheckAsync(CancellationToken ct);
}

internal sealed class ZoomSettingService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    SecretProtector protector,
    IZoomCredentialChecker checker,
    TimeProvider time,
    IOptions<ZoomOptions> options) : IZoomSettingService
{
    public const string SettingKey = "Zoom.MeetingSdk";
    private const int MaxLength = 200;

    private sealed record Stored(string ClientId, string Secret);

    public async Task<ZoomCredentials?> GetCredentialsAsync(CancellationToken ct) => (await LoadAsync(ct)).Credentials;

    public async Task<ZoomSettingDto> GetAsync(CancellationToken ct)
    {
        var (setting, stored, credentials) = await LoadAsync(ct);
        return new ZoomSettingDto(
            credentials is not null,
            stored?.ClientId ?? credentials?.ClientId,
            setting is null && credentials is not null,
            setting is not null && credentials is null,
            setting?.UpdatedAt);
    }

    public async Task<Result<ZoomSettingDto>> SetAsync(SetZoomSettingRequest request, CancellationToken ct)
    {
        var clientId = request.ClientId?.Trim() ?? "";
        var secret = request.ClientSecret?.Trim() ?? "";
        if (!IsCode(clientId))
        {
            return Error.Validation("ZOOM_CLIENT_ID_INVALID", "Client ID không đúng. Hãy bấm nút chép cạnh Client ID trên trang Zoom.", "clientId");
        }

        var setting = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == SettingKey, ct);
        var stored = Read(setting);
        if (secret.Length == 0 && stored?.ClientId == clientId && protector.Unprotect(stored.Secret, SettingKey) is { } current)
        {
            secret = current;
        }

        if (!IsCode(secret))
        {
            return Error.Validation(
                "ZOOM_CLIENT_SECRET_INVALID", "Client Secret không đúng. Hãy bấm nút chép cạnh Client Secret trên trang Zoom.", "clientSecret");
        }

        var value = JsonSerializer.Serialize(new Stored(clientId, protector.Protect(secret, SettingKey)));
        var now = time.GetUtcNow().UtcDateTime;
        if (setting is null)
        {
            db.SystemSettings.Add(new SystemSetting(SettingKey, value, "Ứng dụng Zoom Meeting SDK (bí mật đã mã hóa)", now, currentUser.RequiredUserId));
        }
        else
        {
            setting.UpdateValue(value, now, currentUser.RequiredUserId);
        }

        // Nhật ký chỉ ghi Client ID, không ghi bí mật
        audit.Write(AuditActions.ZoomConnectionChanged, nameof(SystemSetting), oldValue: new { stored?.ClientId }, newValue: new { ClientId = clientId });
        await db.SaveChangesAsync(ct);
        return await GetAsync(ct);
    }

    public async Task<ZoomSettingDto> RemoveAsync(CancellationToken ct)
    {
        var setting = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (setting is not null)
        {
            audit.Write(
                AuditActions.ZoomConnectionChanged, nameof(SystemSetting), oldValue: new { Read(setting)?.ClientId }, newValue: new { ClientId = (string?)null });
            db.SystemSettings.Remove(setting);
            await db.SaveChangesAsync(ct);
        }

        return await GetAsync(ct);
    }

    public async Task<Result<ZoomCheckDto>> CheckAsync(CancellationToken ct) =>
        await GetCredentialsAsync(ct) is { } credentials
            ? new ZoomCheckDto(await checker.CheckAsync(credentials, ct))
            : Error.Business(ErrorCodes.ZoomNotConfigured, "Chưa nhập mã ứng dụng Zoom.");

    private async Task<(SystemSetting? Setting, Stored? Stored, ZoomCredentials? Credentials)> LoadAsync(CancellationToken ct)
    {
        var setting = await db.SystemSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Key == SettingKey, ct);
        if (setting is null)
        {
            var server = options.Value;
            return (null, null, server.IsConfigured ? new ZoomCredentials(server.ClientId.Trim(), server.ClientSecret.Trim()) : null);
        }

        var stored = Read(setting);
        var secret = protector.Unprotect(stored?.Secret, SettingKey);
        return (setting, stored, stored is null || secret is null ? null : new ZoomCredentials(stored.ClientId, secret));
    }

    private static Stored? Read(SystemSetting? setting)
    {
        try
        {
            return setting is null ? null : JsonSerializer.Deserialize<Stored>(setting.Value);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Mã của Zoom chỉ gồm chữ không dấu, số, gạch; chặn dán nhầm cả câu hoặc mã bị cắt bằng dấu "…".</summary>
    private static bool IsCode(string value) =>
        value.Length is >= 8 and <= MaxLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
