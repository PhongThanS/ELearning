using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Identity;
using ELearning.Domain.Payroll;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Payroll;

public sealed record PayrollLockStatusDto(bool HasPassword);

/// <summary>Phiên mở khóa: gửi lại <c>Token</c> ở header <c>X-Payroll-Unlock</c>.</summary>
public sealed record PayrollUnlockDto(string Token, DateTime ExpiresAt);

/// <summary>Đặt mật khẩu cấp 2 lần đầu: phải nhập lại mật khẩu đăng nhập.</summary>
public sealed record SetupPayrollPasswordRequest(string LoginPassword, string NewPassword);

public sealed record UnlockPayrollRequest(string Password);

public sealed record ChangePayrollPasswordRequest(string CurrentPassword, string NewPassword);

public sealed record PayrollLockUserDto(Guid UserId, string UserName, string FullName);

public interface IPayrollLockService
{
    Task<PayrollLockStatusDto> GetStatusAsync(CancellationToken ct);
    Task<Result<PayrollUnlockDto>> SetupAsync(SetupPayrollPasswordRequest request, CancellationToken ct);
    Task<Result<PayrollUnlockDto>> UnlockAsync(UnlockPayrollRequest request, CancellationToken ct);
    Task<Result<PayrollUnlockDto>> ChangeAsync(ChangePayrollPasswordRequest request, CancellationToken ct);
    Task<bool> IsUnlockedAsync(string? token, CancellationToken ct);
    Task<IReadOnlyList<PayrollLockUserDto>> ListOtherUsersAsync(CancellationToken ct);

    /// <summary>Xóa mật khẩu cấp 2 của quản trị khác (người đó quên mật khẩu) để họ đặt lại.</summary>
    Task<Result> ResetAsync(Guid userId, CancellationToken ct);
}

/// <summary>Mật khẩu cấp 2 của trang Chấm công &amp; lương (D-67, docs/07-bao-mat.md).</summary>
internal sealed class PayrollLockService(
    IAppDbContext db,
    IPasswordHasher passwordHasher,
    IPayrollUnlockTokenService tokens,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    IOptions<AuthOptions> authOptions) : IPayrollLockService
{
    public static readonly TimeSpan UnlockLifetime = TimeSpan.FromMinutes(30);

    private static readonly Error LockedOut = Error.Business(
        ErrorCodes.PayrollPasswordLockedOut, "Nhập sai mật khẩu quá nhiều lần. Vui lòng thử lại sau ít phút.");

    private static readonly Error NotSet = Error.Business(
        ErrorCodes.PayrollPasswordNotSet, "Bạn chưa đặt mật khẩu cấp 2.");

    private readonly AuthOptions _auth = authOptions.Value;

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PayrollLockStatusDto> GetStatusAsync(CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        return new PayrollLockStatusDto(await db.PayrollPasswords.AnyAsync(p => p.UserId == userId, ct));
    }

    public async Task<Result<PayrollUnlockDto>> SetupAsync(SetupPayrollPasswordRequest request, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        if (await db.PayrollPasswords.AnyAsync(p => p.UserId == userId, ct))
        {
            return Error.Business(ErrorCodes.PayrollPasswordAlreadySet, "Bạn đã đặt mật khẩu cấp 2.");
        }

        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        if (user.IsLockedOut(Now))
        {
            return LockedOut;
        }

        if (string.IsNullOrEmpty(request.LoginPassword) || passwordHasher.Verify(user, request.LoginPassword) == PasswordCheck.Failed)
        {
            // Đếm như đăng nhập sai để không dò được mật khẩu đăng nhập qua đây
            user.RecordFailedLogin(Now, _auth.LockoutMaxFailedAttempts, TimeSpan.FromMinutes(_auth.LockoutMinutes));
            audit.Write(AuditActions.PayrollUnlockFailed, nameof(User), userId);
            await db.SaveChangesAsync(ct);
            return Error.Business(ErrorCodes.InvalidCurrentPassword, "Mật khẩu đăng nhập không đúng.");
        }

        if (ValidateNewPassword(user, request.NewPassword) is { } invalid)
        {
            return invalid;
        }

        var password = new PayrollPassword(userId, passwordHasher.Hash(user, request.NewPassword), Now);
        db.PayrollPasswords.Add(password);
        audit.Write(AuditActions.PayrollPasswordSet, nameof(User), userId);
        await db.SaveChangesAsync(ct);

        return Issue(userId, password.Stamp);
    }

    public async Task<Result<PayrollUnlockDto>> UnlockAsync(UnlockPayrollRequest request, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        var (password, error) = await CheckPasswordAsync(userId, request.Password, ct);
        if (error is not null)
        {
            return error;
        }

        audit.Write(AuditActions.PayrollUnlocked, nameof(User), userId);
        await db.SaveChangesAsync(ct);
        return Issue(userId, password!.Stamp);
    }

    public async Task<Result<PayrollUnlockDto>> ChangeAsync(ChangePayrollPasswordRequest request, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        var (password, error) = await CheckPasswordAsync(userId, request.CurrentPassword, ct);
        if (error is not null)
        {
            return error;
        }

        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        if (ValidateNewPassword(user, request.NewPassword) is { } invalid)
        {
            return invalid;
        }

        password!.SetPassword(passwordHasher.Hash(user, request.NewPassword), Now);
        audit.Write(AuditActions.PayrollPasswordChanged, nameof(User), userId);
        await db.SaveChangesAsync(ct);
        return Issue(userId, password.Stamp);
    }

    public async Task<bool> IsUnlockedAsync(string? token, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        return !string.IsNullOrEmpty(token)
            && await tokens.ReadStampAsync(token, userId) is { } stamp
            && await db.PayrollPasswords.AnyAsync(p => p.UserId == userId && p.Stamp == stamp, ct);
    }

    public async Task<IReadOnlyList<PayrollLockUserDto>> ListOtherUsersAsync(CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        return await (
            from p in db.PayrollPasswords.AsNoTracking()
            join u in db.Users on p.UserId equals u.Id
            where p.UserId != userId
            orderby u.FullName
            select new PayrollLockUserDto(u.Id, u.UserName, u.FullName)).Take(100).ToListAsync(ct);
    }

    public async Task<Result> ResetAsync(Guid userId, CancellationToken ct)
    {
        // Tự đặt lại mà không cần mật khẩu cũ thì mất ý nghĩa của lớp bảo mật
        var password = userId == currentUser.RequiredUserId
            ? null
            : await db.PayrollPasswords.SingleOrDefaultAsync(p => p.UserId == userId, ct);
        if (password is null)
        {
            return Result.Failure(Error.NotFound());
        }

        db.PayrollPasswords.Remove(password);
        audit.Write(AuditActions.PayrollPasswordReset, nameof(User), userId);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>
    /// Kiểm tra mật khẩu cấp 2. Lượt thử được ghi trước bằng một câu UPDATE nguyên tử, nên gửi song song nhiều lần
    /// cũng không thử được quá giới hạn.
    /// </summary>
    private async Task<(PayrollPassword? Password, Error? Error)> CheckPasswordAsync(Guid userId, string? candidate, CancellationToken ct)
    {
        if (!await db.PayrollPasswords.AnyAsync(p => p.UserId == userId, ct))
        {
            return (null, NotSet);
        }

        var now = Now;
        var attempts = await db.Database.SqlQuery<int>($"""
            UPDATE "PayrollPasswords"
            SET "AccessFailedCount" = CASE WHEN "LockoutEnd" IS NULL THEN "AccessFailedCount" + 1 ELSE 1 END, "LockoutEnd" = NULL
            WHERE "UserId" = {userId} AND ("LockoutEnd" IS NULL OR "LockoutEnd" <= {now})
            RETURNING "AccessFailedCount" AS "Value"
            """).ToListAsync(ct);
        if (attempts.Count == 0)
        {
            return (null, LockedOut);
        }

        var password = await db.PayrollPasswords.SingleAsync(p => p.UserId == userId, ct);
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        var max = _auth.LockoutMaxFailedAttempts;
        var correct = attempts[0] <= max
            && !string.IsNullOrEmpty(candidate)
            && passwordHasher.VerifyHash(user, password.PasswordHash, candidate) != PasswordCheck.Failed;
        if (correct)
        {
            await db.PayrollPasswords.Where(p => p.UserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.AccessFailedCount, 0).SetProperty(p => p.LockoutEnd, (DateTime?)null), ct);
            return (password, null);
        }

        var lockNow = attempts[0] >= max;
        if (lockNow)
        {
            var until = now.AddMinutes(_auth.LockoutMinutes);
            await db.PayrollPasswords.Where(p => p.UserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.LockoutEnd, (DateTime?)until), ct);
        }

        audit.Write(AuditActions.PayrollUnlockFailed, nameof(User), userId);
        await db.SaveChangesAsync(ct);
        return (null, lockNow ? LockedOut : Error.Business(ErrorCodes.PayrollPasswordIncorrect, "Mật khẩu cấp 2 không đúng."));
    }

    private Error? ValidateNewPassword(User user, string? newPassword)
    {
        if (newPassword is null || newPassword.Length is < PasswordRules.MinLength or > PasswordRules.MaxLength)
        {
            return Error.Validation(
                "PASSWORD_TOO_SHORT", $"Mật khẩu cấp 2 phải từ {PasswordRules.MinLength} đến {PasswordRules.MaxLength} ký tự.", "newPassword");
        }

        return passwordHasher.Verify(user, newPassword) != PasswordCheck.Failed
            ? Error.Validation("PAYROLL_PASSWORD_SAME_AS_LOGIN", "Mật khẩu cấp 2 phải khác mật khẩu đăng nhập.", "newPassword")
            : null;
    }

    private PayrollUnlockDto Issue(Guid userId, Guid stamp)
    {
        var token = tokens.Create(userId, stamp, UnlockLifetime);
        return new PayrollUnlockDto(token.Token, token.ExpiresAt);
    }
}
