namespace ELearning.Domain.Payroll;

/// <summary>
/// Mật khẩu cấp 2 của một tài khoản quản trị để mở trang Chấm công &amp; lương (D-67). Chỉ lưu hash.
/// <see cref="Stamp"/> đổi mỗi lần đặt lại mật khẩu, làm mọi phiên mở khóa cũ hết hiệu lực.
/// </summary>
public sealed class PayrollPassword
{
    private PayrollPassword()
    {
    }

    public PayrollPassword(Guid userId, string passwordHash, DateTime now)
    {
        UserId = userId;
        CreatedAt = now;
        SetPassword(passwordHash, now);
    }

    public Guid UserId { get; private set; }

    public string PasswordHash { get; private set; } = null!;

    public Guid Stamp { get; private set; }

    /// <summary>Số lần thử từ lần đúng gần nhất; tăng bằng một câu UPDATE để thử song song không vượt giới hạn.</summary>
    public int AccessFailedCount { get; private set; }

    public DateTime? LockoutEnd { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public void SetPassword(string passwordHash, DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        Stamp = Guid.NewGuid();
        AccessFailedCount = 0;
        LockoutEnd = null;
        UpdatedAt = now;
    }
}
