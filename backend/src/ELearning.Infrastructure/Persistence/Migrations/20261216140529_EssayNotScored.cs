using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EssayNotScored : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // D-70: câu tự luận không tính điểm, không chấm tay. Đưa dữ liệu cũ về cùng quy tắc:
            // 1) điểm của câu tự luận trong mọi bài đã chấm = 0 (giữ ManualScore / ManualComment làm lịch sử);
            migrationBuilder.Sql("""
                UPDATE "AttemptAnswers" aa
                SET "Score" = 0, "IsCorrect" = FALSE
                FROM "AttemptQuestions" aq
                JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId"
                WHERE aa."AttemptQuestionId" = aq."Id"
                  AND q."QuestionType" = 'ESSAY'
                  AND aa."Score" IS NOT NULL;
                """);

            // 2) tính lại kết quả của các lượt có câu tự luận: bỏ câu tự luận khỏi tổng điểm tối đa, hết "chờ chấm",
            //    tỉ lệ và đạt / chưa đạt theo điểm mới (làm tròn 2 chữ số, nửa lên như AttemptScore.Calculate);
            migrationBuilder.Sql("""
                WITH s AS (
                    SELECT r."Id",
                           SUM(CASE WHEN q."QuestionType" = 'ESSAY' THEN 0 ELSE q."Score" END) AS max_score,
                           SUM(CASE WHEN q."QuestionType" = 'ESSAY' THEN 0 ELSE COALESCE(aa."Score", 0) END) AS total_score,
                           COUNT(*) FILTER (WHERE q."QuestionType" <> 'ESSAY' AND aa."IsCorrect") AS correct_count,
                           COUNT(*) FILTER (WHERE q."QuestionType" <> 'ESSAY') AS question_count
                    FROM "ExamResults" r
                    JOIN "AttemptQuestions" aq ON aq."AttemptId" = r."AttemptId"
                    JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId"
                    LEFT JOIN "AttemptAnswers" aa ON aa."AttemptQuestionId" = aq."Id"
                    WHERE EXISTS (
                        SELECT 1 FROM "AttemptQuestions" aq2
                        JOIN "ExamQuestions" q2 ON q2."Id" = aq2."ExamQuestionId"
                        WHERE aq2."AttemptId" = r."AttemptId" AND q2."QuestionType" = 'ESSAY')
                    GROUP BY r."Id"
                ),
                p AS (
                    SELECT s.*, CASE WHEN s.max_score = 0 THEN 0 ELSE ROUND(s.total_score / s.max_score * 100, 2) END AS pct
                    FROM s
                )
                UPDATE "ExamResults" r
                SET "MaxScore" = p.max_score,
                    "TotalScore" = p.total_score,
                    "CorrectCount" = p.correct_count,
                    "TotalQuestion" = p.question_count,
                    "Percentage" = p.pct,
                    "PendingManualCount" = 0,
                    "Passed" = CASE WHEN v."PassPercentage" IS NULL THEN NULL ELSE p.pct >= v."PassPercentage" END
                FROM p, "ExamVersions" v
                WHERE r."Id" = p."Id" AND v."Id" = r."ExamVersionId";
                """);

            // 3) tổng điểm tối đa của các version đã publish có câu tự luận cố định: tính lại = câu cố định không phải
            //    tự luận + điểm các quy tắc pool (chạy lại nhiều lần vẫn cho cùng kết quả).
            migrationBuilder.Sql("""
                UPDATE "ExamVersions" v
                SET "MaxScore" =
                    COALESCE((SELECT SUM(q."Score") FROM "ExamQuestions" q
                              WHERE q."ExamVersionId" = v."Id" AND q."PoolRuleId" IS NULL AND q."QuestionType" <> 'ESSAY'), 0)
                  + COALESCE((SELECT SUM(r."DrawCount" * r."ScorePerQuestion") FROM "ExamPoolRules" r
                              WHERE r."ExamVersionId" = v."Id"), 0)
                WHERE v."MaxScore" IS NOT NULL
                  AND EXISTS (SELECT 1 FROM "ExamQuestions" q
                              WHERE q."ExamVersionId" = v."Id" AND q."PoolRuleId" IS NULL AND q."QuestionType" = 'ESSAY');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Không khôi phục: điểm tự luận cũ (chấm tay / tạm 0) không còn dùng (D-70)
        }
    }
}
