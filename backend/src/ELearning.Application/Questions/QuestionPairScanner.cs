using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Enums;
using ELearning.Domain.Questions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Questions;

public interface IQuestionPairScanner
{
    /// <summary>Dò cặp câu giống nhau cho một lô câu mới, vừa sửa hoặc cần dò lại; trả số câu đã dò xong.</summary>
    Task<int> ScanAsync(int batchSize, CancellationToken ct);
}

/// <summary>
/// Dò cặp câu giống nhau cho màn "Rà câu trùng" (docs/02-nghiep-vu.md mục 1.8, D-105). Câu nào dò sau thì thấy các câu đã có
/// trước nó, nên không cần dò cả kho mỗi lần có câu mới.
/// </summary>
internal sealed class QuestionPairScanner(IAppDbContext db, TimeProvider time, IOptions<QuestionSimilarityOptions> options)
    : IQuestionPairScanner
{
    private const long ScannerLockKey = 1_050_002;

    public Task<int> ScanAsync(int batchSize, CancellationToken ct) =>
        db.InTransactionAsync(
            async () =>
            {
                // Nhiều API cùng chạy thì mỗi lúc chỉ một nơi dò, để không ghi chéo cùng một cặp
                if (!await db.Database.SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({ScannerLockKey}) AS "Value" """).SingleAsync(ct))
                {
                    return 0;
                }

                // Khóa cả dòng dữ liệu so trùng: yêu cầu dò lại tới trong lúc đang dò phải chờ, nếu không sẽ bị ghi đè.
                // Câu mới và câu vừa sửa dò trước: lần đầu dò cả kho có thể mất vài giờ
                var ids = await db.Database.SqlQuery<Guid>($"""
                    SELECT f."QuestionId" AS "Value"
                    FROM "QuestionFingerprints" f JOIN "Questions" q ON q."Id" = f."QuestionId"
                    WHERE f."PairsScannedAt" IS NULL AND f."RuleVersion" = {QuestionFingerprint.CurrentRuleVersion} AND q."IsActive"
                    ORDER BY COALESCE(q."UpdatedAt", q."CreatedAt") DESC, f."QuestionId"
                    LIMIT {batchSize}
                    FOR SHARE OF q SKIP LOCKED FOR UPDATE OF f SKIP LOCKED
                    """).ToListAsync(ct);
                if (ids.Count == 0)
                {
                    return 0;
                }

                var found = await FindAsync([.. ids], ct);

                // Giữ các câu kia không bị xóa cho tới khi ghi xong cặp. Câu đang bị sửa hoặc xóa thì để cả câu này lượt sau
                var partners = found.Select(f => f.OtherId).Distinct().ToArray();
                var locked = (await db.Database.SqlQuery<Guid>($"""
                    SELECT "Id" AS "Value" FROM "Questions" WHERE "Id" = ANY({partners}) ORDER BY "Id" FOR KEY SHARE SKIP LOCKED
                    """).ToListAsync(ct)).ToHashSet();
                var busy = found.Where(f => !locked.Contains(f.OtherId)).Select(f => f.QuestionId).ToHashSet();
                var done = ids.Where(id => !busy.Contains(id)).ToArray();

                await SaveAsync(found.Where(f => !busy.Contains(f.QuestionId)).ToList(), ct);
                var now = time.GetUtcNow().UtcDateTime;
                await db.Database.ExecuteSqlAsync($"""
                    UPDATE "QuestionFingerprints" SET "PairsScannedAt" = {now} WHERE "QuestionId" = ANY({done})
                    """, ct);
                return done.Length;
            },
            ct);

    /// <summary>
    /// Với mỗi câu: các cặp nên có (tối đa 20 cặp chưa xử lý, loại cần xem trước lên đầu) và mọi cặp đang ghi trong bảng. Cặp
    /// đang ghi mà <c>Kind</c> null là không còn giống. Cặp đã xử lý hoặc có câu đang tắt xếp hạng riêng để không chiếm chỗ.
    /// </summary>
    private async Task<List<FoundPair>> FindAsync(Guid[] ids, CancellationToken ct)
    {
        var minimum = options.Value.MinSimilarity / 100.0;
        // Chỉ có hiệu lực trong transaction này. PostgreSQL coi phép % rẻ như phép so thường nên chọn duyệt cả bảng (hoặc cả khóa
        // chính) rồi lọc: đo với 10.000 câu là 0,35 giây mỗi câu, qua index trigram là 0,03 giây. Tắt hai kiểu duyệt đó thì mọi
        // phép tìm, kể cả theo khóa, đều qua bitmap index
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('pg_trgm.similarity_threshold', {minimum.ToString(System.Globalization.CultureInfo.InvariantCulture)}, TRUE),
                set_config('enable_seqscan', 'off', TRUE), set_config('enable_indexscan', 'off', TRUE), set_config('jit', 'off', TRUE)
            """, ct);
        return await db.Database.SqlQuery<FoundPair>($"""
            SELECT r."QuestionId", r."OtherId", r."Kind", r."Similarity", r."ImageCheck"
            FROM (
                SELECT s.*, ROW_NUMBER() OVER (
                    PARTITION BY s."QuestionId", s."IsSettled", s."Kind" IS NULL
                    ORDER BY s."Kind", s."Similarity" DESC, s."OtherId") AS "Position"
                FROM (
                    SELECT a."QuestionId", o."QuestionId" AS "OtherId", p."Id" IS NOT NULL AS "IsStored",
                        NOT q."IsActive"
                            OR COALESCE(q."VariantGroupId" = aq."VariantGroupId", FALSE)
                            OR COALESCE(p."DismissedAt" IS NOT NULL
                                AND p."LeftStamp" = CASE WHEN p."LeftQuestionId" = a."QuestionId" THEN a."StampHash" ELSE o."StampHash" END
                                AND p."RightStamp" = CASE WHEN p."RightQuestionId" = a."QuestionId" THEN a."StampHash" ELSE o."StampHash" END, FALSE)
                            AS "IsSettled",
                        CASE WHEN k."Kind" <= {(int)QuestionMatchKind.Exact} THEN 100 ELSE LEAST(99, ROUND((sim."Value" * 100)::numeric)::int) END AS "Similarity",
                        i."ImageCheck", k."Kind"
                    FROM "QuestionFingerprints" a
                    JOIN "Questions" aq ON aq."Id" = a."QuestionId"
                    CROSS JOIN LATERAL (
                        SELECT f."QuestionId" FROM "QuestionFingerprints" f WHERE f."TextHash" = a."TextHash"
                        UNION SELECT f."QuestionId" FROM "QuestionFingerprints" f WHERE f."FoldedTextHash" = a."FoldedTextHash"
                        UNION SELECT f."QuestionId" FROM "QuestionFingerprints" f WHERE f."FormHash" = a."FormHash"
                        UNION SELECT f."QuestionId" FROM "QuestionFingerprints" f WHERE f."OutlineHash" = a."OutlineHash"
                        UNION SELECT f."QuestionId" FROM "QuestionFingerprints" f WHERE f."CompareText" % a."CompareText"
                        UNION SELECT e."RightQuestionId" FROM "QuestionPairs" e WHERE e."LeftQuestionId" = a."QuestionId"
                        UNION SELECT e."LeftQuestionId" FROM "QuestionPairs" e WHERE e."RightQuestionId" = a."QuestionId"
                    ) c
                    JOIN "QuestionFingerprints" o ON o."QuestionId" = c."QuestionId" AND o."RuleVersion" = {QuestionFingerprint.CurrentRuleVersion}
                    JOIN "Questions" q ON q."Id" = o."QuestionId"
                    LEFT JOIN "QuestionPairs" p
                        ON p."LeftQuestionId" = LEAST(a."QuestionId", o."QuestionId") AND p."RightQuestionId" = GREATEST(a."QuestionId", o."QuestionId")
                    CROSS JOIN LATERAL (SELECT similarity(a."CompareText", o."CompareText") AS "Value") sim
                    CROSS JOIN LATERAL (SELECT CASE
                        WHEN a."ImageCount" = 0 AND o."ImageCount" = 0 THEN {(int)QuestionImageCheck.None}
                        WHEN a."ImageCount" = o."ImageCount" AND a."ImageHash" = o."ImageHash" THEN {(int)QuestionImageCheck.Same}
                        ELSE {(int)QuestionImageCheck.Different} END AS "ImageCheck") i
                    CROSS JOIN LATERAL (SELECT CASE
                        WHEN o."ContentHash" = a."ContentHash" AND o."AnswerHash" <> a."AnswerHash" THEN {(int)QuestionMatchKind.AnswerConflict}
                        WHEN o."ContentHash" = a."ContentHash" THEN {(int)QuestionMatchKind.Exact}
                        WHEN a."CompareText" = '' OR o."CompareText" = '' THEN NULL
                        WHEN o."TextHash" <> a."TextHash" AND o."FoldedTextHash" = a."FoldedTextHash" AND i."ImageCheck" <> {(int)QuestionImageCheck.Different}
                            THEN {(int)QuestionMatchKind.CaseOnly}
                        WHEN o."TextHash" = a."TextHash" AND i."ImageCheck" = {(int)QuestionImageCheck.Different} THEN {(int)QuestionMatchKind.SameForm}
                        WHEN o."StemHash" <> a."StemHash" AND (o."FormHash" = a."FormHash" OR o."OutlineHash" = a."OutlineHash")
                            THEN {(int)QuestionMatchKind.SameForm}
                        WHEN sim."Value" >= {minimum}::real THEN {(int)QuestionMatchKind.Similar} END AS "Kind") k
                    WHERE a."QuestionId" = ANY({ids}) AND o."QuestionId" <> a."QuestionId" AND (q."IsActive" OR p."Id" IS NOT NULL)
                ) s
            ) r
            WHERE r."IsStored" OR (r."Kind" IS NOT NULL AND r."Position" <= {QuestionRelations.MaxPairsPerQuestion})
            """).ToListAsync(ct);
    }

    private async Task SaveAsync(List<FoundPair> found, CancellationToken ct)
    {
        // Hai câu cùng lô thì cặp ra hai lần, cùng kết quả vì mọi phép so đều đối xứng
        var pairs = found.Where(f => f.Kind is not null).DistinctBy(f => f.Ends).ToList();
        if (pairs.Count > 0)
        {
            var id = pairs.Select(_ => Guid.CreateVersion7()).ToArray();
            var a = pairs.Select(p => p.QuestionId).ToArray();
            var b = pairs.Select(p => p.OtherId).ToArray();
            var kind = pairs.Select(p => p.Kind!.Value).ToArray();
            var similarity = pairs.Select(p => p.Similarity).ToArray();
            var image = pairs.Select(p => p.ImageCheck).ToArray();
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "QuestionPairs" ("Id", "LeftQuestionId", "RightQuestionId", "Kind", "Similarity", "ImageCheck", "IsDetected")
                SELECT n."Id", LEAST(n."A", n."B"), GREATEST(n."A", n."B"),
                    (ARRAY['ANSWER_CONFLICT', 'EXACT', 'CASE_ONLY', 'SAME_FORM', 'SIMILAR'])[n."Kind"], n."Similarity",
                    (ARRAY['NONE', 'SAME', 'DIFFERENT'])[n."ImageCheck"], TRUE
                FROM unnest({id}, {a}, {b}, {kind}, {similarity}, {image}) AS n("Id", "A", "B", "Kind", "Similarity", "ImageCheck")
                ORDER BY 2, 3
                ON CONFLICT ("LeftQuestionId", "RightQuestionId") DO UPDATE
                SET "Kind" = EXCLUDED."Kind", "Similarity" = EXCLUDED."Similarity", "ImageCheck" = EXCLUDED."ImageCheck", "IsDetected" = TRUE
                """, ct);
        }

        var gone = found.Where(f => f.Kind is null).DistinctBy(f => f.Ends).ToList();
        if (gone.Count > 0)
        {
            var a = gone.Select(p => p.QuestionId).ToArray();
            var b = gone.Select(p => p.OtherId).ToArray();
            await db.Database.ExecuteSqlAsync($"""
                DELETE FROM "QuestionPairs" p USING unnest({a}, {b}) AS n("A", "B")
                WHERE p."LeftQuestionId" = LEAST(n."A", n."B") AND p."RightQuestionId" = GREATEST(n."A", n."B") AND p."DismissedAt" IS NULL
                """, ct);
            await db.Database.ExecuteSqlAsync($"""
                UPDATE "QuestionPairs" p SET "IsDetected" = FALSE FROM unnest({a}, {b}) AS n("A", "B")
                WHERE p."LeftQuestionId" = LEAST(n."A", n."B") AND p."RightQuestionId" = GREATEST(n."A", n."B")
                """, ct);
        }
    }

    private sealed record FoundPair(Guid QuestionId, Guid OtherId, int? Kind, int Similarity, int ImageCheck)
    {
        public (Guid, Guid) Ends => QuestionId.CompareTo(OtherId) < 0 ? (QuestionId, OtherId) : (OtherId, QuestionId);
    }
}
