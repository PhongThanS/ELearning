using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Attempts;

public interface IExamActivityService
{
    /// <summary>Có từ <paramref name="attemptCount"/> lượt đang làm trở lên hay không; job nặng dựa vào đây để nhường CPU.</summary>
    Task<bool> IsBusyAsync(int attemptCount, CancellationToken ct);
}

internal sealed class ExamActivityService(IAppDbContext db, TimeProvider time) : IExamActivityService
{
    /// <summary>Đề luyện không tính giờ có thể bị bỏ dở nhiều tháng: lượt bắt đầu quá lâu không coi là đang có người làm.</summary>
    private static readonly TimeSpan RecentStart = TimeSpan.FromHours(3);

    public async Task<bool> IsBusyAsync(int attemptCount, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var since = now - RecentStart;
        return await db.ExamAttempts
            .Where(a => a.Status == AttemptStatus.InProgress && a.ExpiredAt > now && a.StartedAt > since)
            .Take(attemptCount)
            .CountAsync(ct) >= attemptCount;
    }
}
