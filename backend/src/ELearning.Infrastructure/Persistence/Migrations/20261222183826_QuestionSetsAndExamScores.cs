using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuestionSetsAndExamScores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamQuestions_Score",
                table: "ExamQuestions");

            migrationBuilder.AddColumn<Guid>(
                name: "QuestionSetId",
                table: "Questions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "QuestionSetId",
                table: "ExamPoolRules",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "QuestionSets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    SourceFileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionSets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QuestionSets_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Questions_QuestionSet",
                table: "Questions",
                column: "QuestionSetId",
                filter: "\"QuestionSetId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamQuestions_Score",
                table: "ExamQuestions",
                sql: "\"Score\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ExamPoolRules_QuestionSetId",
                table: "ExamPoolRules",
                column: "QuestionSetId");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionSets_CreatedBy",
                table: "QuestionSets",
                column: "CreatedBy");

            migrationBuilder.AddForeignKey(
                name: "FK_ExamPoolRules_QuestionSet",
                table: "ExamPoolRules",
                column: "QuestionSetId",
                principalTable: "QuestionSets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Questions_QuestionSet",
                table: "Questions",
                column: "QuestionSetId",
                principalTable: "QuestionSets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExamPoolRules_QuestionSet",
                table: "ExamPoolRules");

            migrationBuilder.DropForeignKey(
                name: "FK_Questions_QuestionSet",
                table: "Questions");

            migrationBuilder.DropTable(
                name: "QuestionSets");

            migrationBuilder.DropIndex(
                name: "IX_Questions_QuestionSet",
                table: "Questions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamQuestions_Score",
                table: "ExamQuestions");

            migrationBuilder.DropIndex(
                name: "IX_ExamPoolRules_QuestionSetId",
                table: "ExamPoolRules");

            migrationBuilder.DropColumn(
                name: "QuestionSetId",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "QuestionSetId",
                table: "ExamPoolRules");

            // Câu chưa có điểm (0) chỉ có ở bản nháp và câu tự luận không tính điểm: cho 1 điểm để ràng buộc cũ nhận (D-82)
            migrationBuilder.Sql("UPDATE \"ExamQuestions\" SET \"Score\" = 1 WHERE \"Score\" = 0;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamQuestions_Score",
                table: "ExamQuestions",
                sql: "\"Score\" > 0");
        }
    }
}
