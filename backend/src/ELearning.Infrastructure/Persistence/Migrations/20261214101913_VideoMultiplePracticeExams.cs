using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VideoMultiplePracticeExams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VideoLessonPracticeExams",
                columns: table => new
                {
                    VideoLessonId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExamId = table.Column<Guid>(type: "uuid", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VideoLessonPracticeExams", x => new { x.VideoLessonId, x.ExamId });
                    table.ForeignKey(
                        name: "FK_VideoLessonPracticeExams_Exam",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VideoLessonPracticeExams_VideoLesson",
                        column: x => x.VideoLessonId,
                        principalTable: "VideoLessons",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_VideoLessonPracticeExams_Exam",
                table: "VideoLessonPracticeExams",
                column: "ExamId");

            // D-66: chuyển đề luyện đang gắn sang bảng mới trước khi bỏ cột
            migrationBuilder.Sql("""
                INSERT INTO "VideoLessonPracticeExams" ("VideoLessonId", "ExamId", "SortOrder")
                SELECT "Id", "PracticeExamId", 0 FROM "VideoLessons" WHERE "PracticeExamId" IS NOT NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_VideoLessons_PracticeExam",
                table: "VideoLessons");

            migrationBuilder.DropIndex(
                name: "IX_VideoLessons_PracticeExamId",
                table: "VideoLessons");

            migrationBuilder.DropColumn(
                name: "PracticeExamId",
                table: "VideoLessons");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PracticeExamId",
                table: "VideoLessons",
                type: "uuid",
                nullable: true);

            // Lược đồ cũ chỉ giữ được một đề mỗi video: lấy đề đứng đầu
            migrationBuilder.Sql("""
                UPDATE "VideoLessons" v SET "PracticeExamId" = (
                    SELECT p."ExamId" FROM "VideoLessonPracticeExams" p WHERE p."VideoLessonId" = v."Id" ORDER BY p."SortOrder" LIMIT 1);
                """);

            migrationBuilder.DropTable(
                name: "VideoLessonPracticeExams");

            migrationBuilder.CreateIndex(
                name: "IX_VideoLessons_PracticeExamId",
                table: "VideoLessons",
                column: "PracticeExamId");

            migrationBuilder.AddForeignKey(
                name: "FK_VideoLessons_PracticeExam",
                table: "VideoLessons",
                column: "PracticeExamId",
                principalTable: "Exams",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
