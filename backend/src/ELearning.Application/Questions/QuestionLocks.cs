using ELearning.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

/// <summary>
/// Khóa dòng câu hỏi (D-104, D-105). Phải gọi trong transaction và trước khi nạp entity. Thứ tự chung để không deadlock:
/// <see cref="LockQuestionRelationsAsync"/> trước nếu thao tác đụng nhiều câu, rồi khóa các câu theo Id, rồi mới ghi
/// <c>QuestionPairs</c>. Job dò cặp không bao giờ chờ khóa câu hỏi: câu đang bị khóa thì để lượt sau.
/// </summary>
internal static class QuestionLocks
{
    private const long RelationsLockKey = 1_050_001;

    public static Task LockQuestionAsync(this IAppDbContext db, Guid questionId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Questions" WHERE "Id" = {questionId} FOR UPDATE""", ct);

    /// <summary>Khóa nhiều câu theo Id để hai thao tác không khóa chéo nhau.</summary>
    public static Task LockQuestionsAsync(this IAppDbContext db, Guid[] questionIds, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Questions" WHERE "Id" = ANY({questionIds}) ORDER BY "Id" FOR UPDATE""", ct);

    /// <summary>
    /// Xếp hàng các thao tác đổi nhóm biến thể hoặc xóa câu: thành viên của nhóm có thể đổi trong lúc chờ khóa dòng nên khóa
    /// từng câu là chưa đủ. Tự nhả khi hết transaction.
    /// </summary>
    public static Task LockQuestionRelationsAsync(this IAppDbContext db, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({RelationsLockKey})", ct);

    /// <summary>Khóa câu sắp xóa và các câu cùng nhóm biến thể (có thể phải giải tán nhóm).</summary>
    public static async Task LockForDeletionAsync(this IAppDbContext db, Guid questionId, CancellationToken ct)
    {
        await db.LockQuestionRelationsAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            SELECT 1 FROM "Questions"
            WHERE "Id" = {questionId} OR "VariantGroupId" = (SELECT "VariantGroupId" FROM "Questions" WHERE "Id" = {questionId})
            ORDER BY "Id" FOR UPDATE
            """, ct);
    }

    /// <summary>Như <see cref="LockForDeletionAsync"/> cho mọi câu của một chuyên đề.</summary>
    public static async Task LockCategoryForDeletionAsync(this IAppDbContext db, Guid categoryId, CancellationToken ct)
    {
        await db.LockQuestionRelationsAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            SELECT 1 FROM "Questions"
            WHERE "CategoryId" = {categoryId}
                OR "VariantGroupId" IN (SELECT "VariantGroupId" FROM "Questions" WHERE "CategoryId" = {categoryId} AND "VariantGroupId" IS NOT NULL)
            ORDER BY "Id" FOR UPDATE
            """, ct);
    }
}
