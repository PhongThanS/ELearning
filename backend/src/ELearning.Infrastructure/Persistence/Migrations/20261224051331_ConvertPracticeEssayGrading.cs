using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// D-94: chuyển một lần các đề luyện dùng chung đang không chấm tự luận sang giáo viên chấm, gồm cả bài đã nộp.
    /// Giá trị cũ nằm trong ba bảng EssayConversion* (chỉ dùng để quay lại, không có trong model EF).
    /// </summary>
    public partial class ConvertPracticeEssayGrading : Migration
    {
        /// <summary>
        /// Điểm phải bằng GradingEngine + AttemptScore.Calculate. Chỉ tính lại câu tự luận; điểm câu khác lấy nguyên từ AttemptAnswers.
        /// Khóa "answer-key" giống IAttemptLock.LockAnswerKeyAsync để không sót lượt đang nộp lúc migration chạy.
        /// </summary>
        public const string ConvertSql = """
            -- Không đặt FK: xóa đề / xóa tài khoản dùng danh sách DELETE viết tay, FK sẽ chặn các lệnh đó
            CREATE TABLE "EssayConversionVersions" (
                "ExamVersionId" uuid NOT NULL CONSTRAINT "PK_EssayConversionVersions" PRIMARY KEY,
                "Status" character varying(40) NOT NULL,
                "EssayGradingMode" character varying(20) NOT NULL,
                "MaxScore" numeric(10,2) NULL,
                "ConvertedAt" timestamp with time zone NOT NULL
            );

            CREATE TABLE "EssayConversionResults" (
                "ExamResultId" uuid NOT NULL CONSTRAINT "PK_EssayConversionResults" PRIMARY KEY,
                "ExamVersionId" uuid NOT NULL,
                "TotalQuestion" integer NOT NULL,
                "CorrectCount" integer NOT NULL,
                "TotalScore" numeric(10,2) NOT NULL,
                "MaxScore" numeric(10,2) NOT NULL,
                "Percentage" numeric(5,2) NOT NULL,
                "Passed" boolean NULL,
                "PendingManualCount" integer NOT NULL,
                "GradingRevision" integer NOT NULL,
                "GradedAt" timestamp with time zone NOT NULL
            );

            CREATE TABLE "EssayConversionAnswers" (
                "AttemptAnswerId" uuid NOT NULL CONSTRAINT "PK_EssayConversionAnswers" PRIMARY KEY,
                "ExamVersionId" uuid NOT NULL,
                "Score" numeric(10,2) NULL,
                "IsCorrect" boolean NULL,
                "GradedAt" timestamp with time zone NULL
            );

            DO $convert$
            DECLARE
                version_id uuid;
            BEGIN
                -- Khóa rộng hơn phạm vi chuyển; phạm vi thật đọc lại sau khi có khóa
                FOR version_id IN
                    SELECT v."Id"
                    FROM "ExamVersions" v
                    JOIN "Exams" e ON e."Id" = v."ExamId"
                    WHERE e."Kind" = 'PRACTICE' AND e."OwnerUserId" IS NULL AND v."EssayGradingMode" = 'NONE'
                    ORDER BY v."Id"
                LOOP
                    PERFORM pg_advisory_xact_lock(hashtextextended('answer-key:' || version_id::text, 0));
                END LOOP;

                -- 1) Lưu giá trị cũ. Phiên bản đã phát hành có câu tự luận 0 điểm thì để lại: chuyển sang cũng không chấm được
                INSERT INTO "EssayConversionVersions" ("ExamVersionId", "Status", "EssayGradingMode", "MaxScore", "ConvertedAt")
                SELECT v."Id", v."Status", v."EssayGradingMode", v."MaxScore", now()
                FROM "ExamVersions" v
                JOIN "Exams" e ON e."Id" = v."ExamId"
                WHERE e."Kind" = 'PRACTICE' AND e."OwnerUserId" IS NULL AND v."EssayGradingMode" = 'NONE'
                  AND EXISTS (SELECT 1 FROM "ExamQuestions" q WHERE q."ExamVersionId" = v."Id" AND q."QuestionType" = 'ESSAY')
                  AND (v."Status" = 'DRAFT' OR NOT EXISTS (
                      SELECT 1 FROM "ExamQuestions" q WHERE q."ExamVersionId" = v."Id" AND q."QuestionType" = 'ESSAY' AND q."Score" = 0))
                FOR NO KEY UPDATE OF v;

                INSERT INTO "EssayConversionResults" (
                    "ExamResultId", "ExamVersionId", "TotalQuestion", "CorrectCount", "TotalScore", "MaxScore", "Percentage", "Passed",
                    "PendingManualCount", "GradingRevision", "GradedAt")
                SELECT r."Id", r."ExamVersionId", r."TotalQuestion", r."CorrectCount", r."TotalScore", r."MaxScore", r."Percentage", r."Passed",
                       r."PendingManualCount", r."GradingRevision", r."GradedAt"
                FROM "ExamResults" r
                JOIN "EssayConversionVersions" c ON c."ExamVersionId" = r."ExamVersionId";

                INSERT INTO "EssayConversionAnswers" ("AttemptAnswerId", "ExamVersionId", "Score", "IsCorrect", "GradedAt")
                SELECT aa."Id", r."ExamVersionId", aa."Score", aa."IsCorrect", aa."GradedAt"
                FROM "EssayConversionResults" b
                JOIN "ExamResults" r ON r."Id" = b."ExamResultId"
                JOIN "AttemptQuestions" aq ON aq."AttemptId" = r."AttemptId"
                JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId" AND q."QuestionType" = 'ESSAY'
                JOIN "AttemptAnswers" aa ON aa."AttemptQuestionId" = aq."Id";

                -- 2) Điểm câu tự luận: câu hủy trọn điểm, bỏ trống 0 điểm, đã chấm tay thì theo điểm chấm, còn lại chờ chấm
                CREATE TEMP TABLE essay_regrade ON COMMIT DROP AS
                SELECT x."Id",
                       CASE WHEN x."IsVoided" THEN x.max_score
                            WHEN x.answered THEN LEAST(COALESCE(x."ManualScore", 0), x.max_score)
                            ELSE 0 END AS score,
                       x."IsVoided" OR (x.answered AND COALESCE(x."ManualScore" >= x.max_score, FALSE)) AS is_correct,
                       NOT x."IsVoided" AND x.answered AND x."ManualScore" IS NULL AS pending
                FROM (
                    SELECT aa."Id", aa."ManualScore", q."IsVoided", q."Score" AS max_score,
                           aa."ImageCount" > 0 OR COALESCE(aa."AnswerText" ~ '\S', FALSE)
                             OR EXISTS (SELECT 1 FROM "AttemptAnswerOptions" o WHERE o."AttemptAnswerId" = aa."Id") AS answered
                    FROM "EssayConversionAnswers" b
                    JOIN "AttemptAnswers" aa ON aa."Id" = b."AttemptAnswerId"
                    JOIN "AttemptQuestions" aq ON aq."Id" = aa."AttemptQuestionId"
                    JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId"
                ) x;

                UPDATE "AttemptAnswers" aa
                SET "Score" = t.score, "IsCorrect" = t.is_correct
                FROM essay_regrade t
                WHERE aa."Id" = t."Id";

                -- 3) Kết quả lượt thi, gồm cả lượt đã hủy (khớp phiên bản như khi sửa đáp án)
                WITH s AS (
                    SELECT b."ExamResultId",
                           COUNT(*) FILTER (WHERE q."Score" > 0 OR aa."IsCorrect") AS question_count,
                           COUNT(*) FILTER (WHERE aa."IsCorrect") AS correct_count,
                           COALESCE(SUM(aa."Score"), 0) AS total_score,
                           SUM(q."Score") AS max_score,
                           COUNT(*) FILTER (WHERE t.pending) AS pending_count
                    FROM "EssayConversionResults" b
                    JOIN "ExamResults" r ON r."Id" = b."ExamResultId"
                    JOIN "AttemptQuestions" aq ON aq."AttemptId" = r."AttemptId"
                    JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId"
                    LEFT JOIN "AttemptAnswers" aa ON aa."AttemptQuestionId" = aq."Id"
                    LEFT JOIN essay_regrade t ON t."Id" = aa."Id"
                    GROUP BY b."ExamResultId"
                ),
                p AS (
                    SELECT s.*, ROUND(s.total_score / s.max_score * 100, 2) AS pct FROM s
                )
                UPDATE "ExamResults" r
                SET "TotalQuestion" = p.question_count,
                    "CorrectCount" = p.correct_count,
                    "TotalScore" = p.total_score,
                    "MaxScore" = p.max_score,
                    "Percentage" = p.pct,
                    "PendingManualCount" = p.pending_count,
                    "Passed" = CASE WHEN p.pending_count > 0 OR v."PassPercentage" IS NULL THEN NULL ELSE p.pct >= v."PassPercentage" END
                FROM p, "ExamVersions" v
                WHERE r."Id" = p."ExamResultId" AND v."Id" = r."ExamVersionId";

                -- 4) Phiên bản. RowVersion mới để màn soạn đề đang mở nhận 409 thay vì ghi đè về NONE
                UPDATE "ExamVersions" v
                SET "EssayGradingMode" = 'MANUAL',
                    "RowVersion" = uuid_send(gen_random_uuid()),
                    "MaxScore" = CASE WHEN c."Status" = 'DRAFT' THEN v."MaxScore" ELSE
                        COALESCE((SELECT SUM(q."Score") FROM "ExamQuestions" q WHERE q."ExamVersionId" = v."Id" AND q."PoolRuleId" IS NULL), 0)
                      + COALESCE((SELECT SUM(p."DrawCount" * p."ScorePerQuestion") FROM "ExamPoolRules" p WHERE p."ExamVersionId" = v."Id"), 0)
                    END
                FROM "EssayConversionVersions" c
                WHERE c."ExamVersionId" = v."Id";

                INSERT INTO "AuditLogs" ("Action", "EntityName", "EntityId", "OldValue", "NewValue", "Reason", "CreatedAt")
                SELECT 'ESSAY_GRADING_CONVERTED', 'ExamVersion', v."Id",
                       jsonb_build_object('essayGradingMode', c."EssayGradingMode", 'maxScore', c."MaxScore")::text,
                       jsonb_build_object('essayGradingMode', v."EssayGradingMode", 'maxScore', v."MaxScore",
                           'results', COUNT(r."Id"), 'pendingResults', COUNT(r."Id") FILTER (WHERE r."PendingManualCount" > 0))::text,
                       'D-94', now()
                FROM "EssayConversionVersions" c
                JOIN "ExamVersions" v ON v."Id" = c."ExamVersionId"
                LEFT JOIN "ExamResults" r ON r."ExamVersionId" = v."Id"
                GROUP BY v."Id", c."ExamVersionId";

                DROP TABLE essay_regrade;
            END
            $convert$;
            """;

        /// <summary>
        /// Trả lại giá trị cũ. Hai script trong thư mục Scripts chứa đúng đoạn SQL này để chạy tay trên server (có test so khớp).
        /// Chạy lại khi ba bảng đã bị xóa thì không làm gì.
        /// </summary>
        public const string RevertSql = """
            DO $revert$
            DECLARE
                version_id uuid;
            BEGIN
                IF to_regclass('"EssayConversionVersions"') IS NULL THEN
                    RAISE NOTICE 'Không có dữ liệu chuyển đổi để quay lại.';
                    RETURN;
                END IF;

                FOR version_id IN SELECT c."ExamVersionId" FROM "EssayConversionVersions" c ORDER BY c."ExamVersionId" LOOP
                    PERFORM pg_advisory_xact_lock(hashtextextended('answer-key:' || version_id::text, 0));
                END LOOP;

                -- Bản nháp lúc chuyển mà nay đã phát hành thì giữ MANUAL
                PERFORM 1
                FROM "ExamVersions" v
                JOIN "EssayConversionVersions" c ON c."ExamVersionId" = v."Id"
                ORDER BY v."Id"
                FOR NO KEY UPDATE OF v;

                CREATE TEMP TABLE revert_versions ON COMMIT DROP AS
                SELECT v."Id", v."EssayGradingMode" AS mode, v."MaxScore" AS max_score
                FROM "ExamVersions" v
                JOIN "EssayConversionVersions" c ON c."ExamVersionId" = v."Id"
                WHERE v."EssayGradingMode" = 'MANUAL' AND (c."Status" <> 'DRAFT' OR v."Status" = 'DRAFT');

                -- restorable: trả đúng giá trị cũ. Lượt nộp sau khi chuyển hoặc đã chấm lại do sửa đáp án thì tính lại theo NONE.
                -- Lượt bốc toàn câu tự luận không có điểm nào theo NONE (MaxScore phải > 0) nên giữ nguyên kết quả đang có
                CREATE TEMP TABLE revert_results ON COMMIT DROP AS
                SELECT x.*
                FROM (
                    SELECT r."Id", r."AttemptId", r."ExamVersionId",
                           COALESCE(b."GradingRevision" = r."GradingRevision", FALSE) AS restorable,
                           (SELECT COALESCE(SUM(q."Score"), 0)
                            FROM "AttemptQuestions" aq
                            JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId" AND q."QuestionType" <> 'ESSAY'
                            WHERE aq."AttemptId" = r."AttemptId") AS max_score
                    FROM "ExamResults" r
                    JOIN revert_versions v ON v."Id" = r."ExamVersionId"
                    LEFT JOIN "EssayConversionResults" b ON b."ExamResultId" = r."Id"
                ) x
                WHERE x.restorable OR x.max_score > 0;

                -- Chỉ đổi điểm tính vào bài; ManualScore, nhận xét, người và giờ chấm giữ nguyên
                UPDATE "AttemptAnswers" aa
                SET "Score" = CASE WHEN t.restorable THEN b."Score" ELSE 0 END,
                    "IsCorrect" = CASE WHEN t.restorable THEN b."IsCorrect" ELSE FALSE END,
                    "GradedAt" = CASE WHEN t.restorable THEN b."GradedAt" ELSE aa."GradedAt" END
                FROM revert_results t
                JOIN "AttemptQuestions" aq ON aq."AttemptId" = t."AttemptId"
                JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId" AND q."QuestionType" = 'ESSAY'
                JOIN "AttemptAnswers" old ON old."AttemptQuestionId" = aq."Id"
                LEFT JOIN "EssayConversionAnswers" b ON b."AttemptAnswerId" = old."Id"
                WHERE aa."Id" = old."Id";

                UPDATE "ExamResults" r
                SET "TotalQuestion" = b."TotalQuestion",
                    "CorrectCount" = b."CorrectCount",
                    "TotalScore" = b."TotalScore",
                    "MaxScore" = b."MaxScore",
                    "Percentage" = b."Percentage",
                    "Passed" = b."Passed",
                    "PendingManualCount" = b."PendingManualCount",
                    "GradedAt" = b."GradedAt"
                FROM revert_results t
                JOIN "EssayConversionResults" b ON b."ExamResultId" = t."Id"
                WHERE r."Id" = t."Id" AND t.restorable;

                WITH s AS (
                    SELECT t."Id", t.max_score,
                           COUNT(*) FILTER (WHERE q."Score" > 0 OR aa."IsCorrect") AS question_count,
                           COUNT(*) FILTER (WHERE aa."IsCorrect") AS correct_count,
                           COALESCE(SUM(aa."Score"), 0) AS total_score
                    FROM revert_results t
                    JOIN "AttemptQuestions" aq ON aq."AttemptId" = t."AttemptId"
                    JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId" AND q."QuestionType" <> 'ESSAY'
                    LEFT JOIN "AttemptAnswers" aa ON aa."AttemptQuestionId" = aq."Id"
                    WHERE NOT t.restorable
                    GROUP BY t."Id", t.max_score
                ),
                p AS (
                    SELECT s.*, ROUND(s.total_score / s.max_score * 100, 2) AS pct FROM s
                )
                UPDATE "ExamResults" r
                SET "TotalQuestion" = p.question_count,
                    "CorrectCount" = p.correct_count,
                    "TotalScore" = p.total_score,
                    "MaxScore" = p.max_score,
                    "Percentage" = p.pct,
                    "PendingManualCount" = 0,
                    "Passed" = CASE WHEN v."PassPercentage" IS NULL THEN NULL ELSE p.pct >= v."PassPercentage" END
                FROM p, "ExamVersions" v
                WHERE r."Id" = p."Id" AND v."Id" = r."ExamVersionId";

                UPDATE "ExamVersions" v
                SET "EssayGradingMode" = c."EssayGradingMode",
                    "MaxScore" = c."MaxScore",
                    "RowVersion" = uuid_send(gen_random_uuid())
                FROM revert_versions t
                JOIN "EssayConversionVersions" c ON c."ExamVersionId" = t."Id"
                WHERE v."Id" = t."Id";

                INSERT INTO "AuditLogs" ("Action", "EntityName", "EntityId", "OldValue", "NewValue", "Reason", "CreatedAt")
                SELECT 'ESSAY_GRADING_REVERTED', 'ExamVersion', v."Id",
                       jsonb_build_object('essayGradingMode', t.mode, 'maxScore', t.max_score)::text,
                       jsonb_build_object('essayGradingMode', v."EssayGradingMode", 'maxScore', v."MaxScore",
                           'restoredResults', COUNT(*) FILTER (WHERE r.restorable), 'recalculatedResults', COUNT(*) FILTER (WHERE NOT r.restorable))::text,
                       'D-94', now()
                FROM revert_versions t
                JOIN "ExamVersions" v ON v."Id" = t."Id"
                LEFT JOIN revert_results r ON r."ExamVersionId" = v."Id"
                GROUP BY v."Id", t.mode, t.max_score;

                DROP TABLE revert_results;
                DROP TABLE revert_versions;
                DROP TABLE "EssayConversionAnswers";
                DROP TABLE "EssayConversionResults";
                DROP TABLE "EssayConversionVersions";
            END
            $revert$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(ConvertSql);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(RevertSql);
    }
}
