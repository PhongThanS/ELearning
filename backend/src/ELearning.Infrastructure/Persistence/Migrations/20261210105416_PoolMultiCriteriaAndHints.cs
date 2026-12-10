using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PoolMultiCriteriaAndHints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExamPoolRules_Category",
                table: "ExamPoolRules");

            migrationBuilder.DropIndex(
                name: "IX_ExamPoolRules_CategoryId",
                table: "ExamPoolRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamPoolRules_Difficulty",
                table: "ExamPoolRules");

            migrationBuilder.AddColumn<bool>(
                name: "HintsEnabled",
                table: "ExamVersions",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxHints",
                table: "ExamVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "CategoryIds",
                table: "ExamPoolRules",
                type: "uuid[]",
                nullable: false,
                defaultValue: new Guid[0]);

            migrationBuilder.AddColumn<string[]>(
                name: "Difficulties",
                table: "ExamPoolRules",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<DateTime>(
                name: "HintOpenedAt",
                table: "AttemptQuestions",
                type: "timestamp with time zone",
                nullable: true);

            // Quy tắc pool cũ: giữ nguyên tiêu chí bằng cách chuyển sang mảng một phần tử
            migrationBuilder.Sql(
                """
                UPDATE "ExamPoolRules"
                SET "CategoryIds" = CASE WHEN "CategoryId" IS NULL THEN '{}'::uuid[] ELSE ARRAY["CategoryId"] END,
                    "Difficulties" = CASE WHEN "Difficulty" IS NULL THEN '{}'::text[] ELSE ARRAY["Difficulty"::text] END;
                """);

            migrationBuilder.DropColumn(
                name: "CategoryId",
                table: "ExamPoolRules");

            migrationBuilder.DropColumn(
                name: "Difficulty",
                table: "ExamPoolRules");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamPoolRules_Difficulties",
                table: "ExamPoolRules",
                sql: "\"Difficulties\" <@ ARRAY['LEVEL1','LEVEL2','LEVEL3','LEVEL4','LEVEL5','LEVEL6','LEVEL7','LEVEL8','LEVEL9','LEVEL10']::text[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamPoolRules_Difficulties",
                table: "ExamPoolRules");

            migrationBuilder.DropColumn(
                name: "HintsEnabled",
                table: "ExamVersions");

            migrationBuilder.DropColumn(
                name: "MaxHints",
                table: "ExamVersions");

            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                table: "ExamPoolRules",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Difficulty",
                table: "ExamPoolRules",
                type: "character varying(40)",
                unicode: false,
                maxLength: 40,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "ExamPoolRules" SET "CategoryId" = "CategoryIds"[1], "Difficulty" = "Difficulties"[1];
                """);

            migrationBuilder.DropColumn(
                name: "CategoryIds",
                table: "ExamPoolRules");

            migrationBuilder.DropColumn(
                name: "Difficulties",
                table: "ExamPoolRules");

            migrationBuilder.DropColumn(
                name: "HintOpenedAt",
                table: "AttemptQuestions");

            migrationBuilder.CreateIndex(
                name: "IX_ExamPoolRules_CategoryId",
                table: "ExamPoolRules",
                column: "CategoryId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamPoolRules_Difficulty",
                table: "ExamPoolRules",
                sql: "\"Difficulty\" IN ('LEVEL1','LEVEL2','LEVEL3','LEVEL4','LEVEL5','LEVEL6','LEVEL7','LEVEL8','LEVEL9','LEVEL10')");

            migrationBuilder.AddForeignKey(
                name: "FK_ExamPoolRules_Category",
                table: "ExamPoolRules",
                column: "CategoryId",
                principalTable: "QuestionCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
