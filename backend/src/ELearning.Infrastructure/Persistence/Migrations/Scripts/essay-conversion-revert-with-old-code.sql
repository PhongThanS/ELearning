-- Trả lại điểm và cách tính cũ của các đề luyện đã chuyển sang giáo viên chấm (D-94).
-- Dùng khi lùi cả code: về image cũ trước, chạy script này sau. Lần lên bản mới kế tiếp sẽ chuyển đổi lại.
-- Các bước đầy đủ: docs/09-van-hanh.md mục 5.8. Chạy ở /opt/elearning, sao lưu bằng pg_dump trước.
-- Sau khi lùi commit, thư mục mã nguồn không còn file này nên phải lấy từ commit của bản mới:
--   set -o pipefail
--   git show <commit bản mới>:backend/src/ELearning.Infrastructure/Persistence/Migrations/Scripts/essay-conversion-revert-with-old-code.sql \
--     | docker compose exec -T postgres psql -U postgres -d elearning_db -v ON_ERROR_STOP=1
-- Phần giữa BEGIN và COMMIT phải giống RevertSql của migration ConvertPracticeEssayGrading (có test so khớp).

BEGIN;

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

-- Bỏ dấu "đã chạy" để bản mới chuyển đổi lại khi được deploy lần sau
DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261224051331_ConvertPracticeEssayGrading';

COMMIT;
