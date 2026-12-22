using ELearning.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ELearning.Infrastructure.Persistence;

/// <summary>Khóa dòng lượt thi bằng SELECT ... FOR UPDATE (PostgreSQL, D-21, docs/10-bay-ky-thuat.md mục 6).</summary>
internal sealed class AttemptLock(ELearningDbContext db) : IAttemptLock
{
    public async Task LockAsync(Guid attemptId, CancellationToken ct)
    {
        EnsureTransaction();

        // PostgreSQL khóa dòng bằng SELECT ... FOR UPDATE
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"ExamAttempts\" WHERE \"Id\" = {attemptId} FOR UPDATE", ct);
    }

    public async Task LockAnswerKeyAsync(Guid versionId, bool exclusive, CancellationToken ct)
    {
        EnsureTransaction();

        // Khóa theo tên thay cho khóa dòng ExamVersions: không đụng UPDATE lúc phát hành / lưu trữ phiên bản, và người chờ
        // khóa riêng được xếp hàng nên không bị các lượt nộp mới chen mãi.
        var key = $"answer-key:{versionId}";
        if (exclusive)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        }
        else
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({key}, 0))", ct);
        }
    }

    private void EnsureTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Khóa lượt thi / đáp án phải được gọi bên trong transaction.");
        }
    }

    public bool IsUniqueViolation(Exception exception) =>
        exception is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } };
}
