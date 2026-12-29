using ELearning.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

/// <summary>
/// Giữ <c>QuestionPairs</c> và nhóm biến thể đúng khi câu bị sửa, tắt, xóa (D-105). Đều gọi trong transaction đang khóa câu.
/// </summary>
internal static class QuestionRelations
{
    /// <summary>
    /// Số cặp chưa xử lý tối đa ghi trong mỗi lần dò một câu; cặp đã xử lý có giới hạn riêng cũng bằng số này. Không phải giới
    /// hạn cặp của một câu: các câu khác khi được dò vẫn ghi thêm cặp với nó, để câu mới trùng hẳn không bị giấu.
    /// </summary>
    public const int MaxPairsPerQuestion = 20;

    /// <summary>
    /// Nội dung câu vừa đổi: các cặp cũ không còn tin được. Cặp đã đánh dấu "không trùng" chỉ ẩn đi, để quyết định có hiệu lực
    /// trở lại nếu câu được sửa về như cũ.
    /// </summary>
    public static async Task ForgetPairsAsync(this IAppDbContext db, Guid questionId, CancellationToken ct)
    {
        await db.RescanFullPartnersAsync([questionId], ct);
        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "QuestionPairs"
            WHERE ("LeftQuestionId" = {questionId} OR "RightQuestionId" = {questionId}) AND "DismissedAt" IS NULL
            """, ct);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "QuestionPairs" SET "IsDetected" = FALSE
            WHERE "LeftQuestionId" = {questionId} OR "RightQuestionId" = {questionId}
            """, ct);
    }

    /// <summary>Trước khi xóa câu: xóa mọi cặp của chúng và giải tán nhóm chỉ còn một câu.</summary>
    public static async Task DetachForDeletionAsync(this IAppDbContext db, Guid[] questionIds, CancellationToken ct)
    {
        await db.RescanFullPartnersAsync(questionIds, ct);
        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "QuestionPairs" WHERE "LeftQuestionId" = ANY({questionIds}) OR "RightQuestionId" = ANY({questionIds})
            """, ct);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "Questions" SET "VariantGroupId" = NULL
            WHERE "Id" <> ALL({questionIds}) AND "VariantGroupId" IN (
                SELECT "VariantGroupId" FROM "Questions"
                WHERE "VariantGroupId" IN (SELECT "VariantGroupId" FROM "Questions" WHERE "Id" = ANY({questionIds}) AND "VariantGroupId" IS NOT NULL)
                    AND "Id" <> ALL({questionIds})
                GROUP BY "VariantGroupId" HAVING COUNT(*) = 1)
            """, ct);
    }

    /// <summary>Nhờ job nền dò lại các câu này.</summary>
    public static Task RequestScanAsync(this IAppDbContext db, Guid[] questionIds, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            UPDATE "QuestionFingerprints" SET "PairsScannedAt" = NULL
            WHERE "QuestionId" IN (SELECT "QuestionId" FROM "QuestionFingerprints" WHERE "QuestionId" = ANY({questionIds}) ORDER BY "QuestionId" FOR UPDATE)
            """, ct);

    /// <summary>
    /// Các câu này sắp bớt cặp chưa xử lý: câu giống chúng mà đang đủ <see cref="MaxPairsPerQuestion"/> cặp có thể còn cặp chưa
    /// được ghi, nên cần dò lại.
    /// </summary>
    public static Task RescanFullPartnersAsync(this IAppDbContext db, Guid[] questionIds, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            UPDATE "QuestionFingerprints" SET "PairsScannedAt" = NULL
            WHERE "QuestionId" IN (
                SELECT f."QuestionId" FROM "QuestionFingerprints" f
                WHERE f."QuestionId" IN (
                    SELECT "LeftQuestionId" FROM "QuestionPairs" WHERE "LeftQuestionId" = ANY({questionIds}) OR "RightQuestionId" = ANY({questionIds})
                    UNION
                    SELECT "RightQuestionId" FROM "QuestionPairs" WHERE "LeftQuestionId" = ANY({questionIds}) OR "RightQuestionId" = ANY({questionIds}))
                    AND {MaxPairsPerQuestion} <= (
                        SELECT COUNT(*) FROM "QuestionPairs" p WHERE p."LeftQuestionId" = f."QuestionId" OR p."RightQuestionId" = f."QuestionId")
                ORDER BY f."QuestionId" FOR UPDATE OF f)
            """, ct);
}
