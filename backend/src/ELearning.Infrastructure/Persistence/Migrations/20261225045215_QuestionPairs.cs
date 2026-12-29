using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuestionPairs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddColumn<Guid>(
                name: "VariantGroupId",
                table: "Questions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompareText",
                table: "QuestionFingerprints",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "OutlineHash",
                table: "QuestionFingerprints",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PairsScannedAt",
                table: "QuestionFingerprints",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StampHash",
                table: "QuestionFingerprints",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "VariantGroupId",
                table: "ExamQuestions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "QuestionPairs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LeftQuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RightQuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", unicode: false, maxLength: 40, nullable: false),
                    Similarity = table.Column<int>(type: "integer", nullable: false),
                    ImageCheck = table.Column<string>(type: "character varying(40)", unicode: false, maxLength: 40, nullable: false),
                    IsDetected = table.Column<bool>(type: "boolean", nullable: false),
                    DismissedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DismissedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    LeftStamp = table.Column<Guid>(type: "uuid", nullable: true),
                    RightStamp = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionPairs", x => x.Id);
                    table.CheckConstraint("CK_QuestionPairs_Dismissed", "\"DismissedAt\" IS NULL OR (\"LeftStamp\" IS NOT NULL AND \"RightStamp\" IS NOT NULL)");
                    table.CheckConstraint("CK_QuestionPairs_ImageCheck", "\"ImageCheck\" IN ('NONE','SAME','DIFFERENT','UNKNOWN')");
                    table.CheckConstraint("CK_QuestionPairs_Kind", "\"Kind\" IN ('ANSWER_CONFLICT','EXACT','CASE_ONLY','SAME_FORM','SIMILAR')");
                    table.CheckConstraint("CK_QuestionPairs_Order", "\"LeftQuestionId\" < \"RightQuestionId\"");
                    table.CheckConstraint("CK_QuestionPairs_Similarity", "\"Similarity\" BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_QuestionPairs_DismissedBy",
                        column: x => x.DismissedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuestionPairs_Left",
                        column: x => x.LeftQuestionId,
                        principalTable: "Questions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuestionPairs_Right",
                        column: x => x.RightQuestionId,
                        principalTable: "Questions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Questions_VariantGroup",
                table: "Questions",
                column: "VariantGroupId",
                filter: "\"VariantGroupId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionFingerprints_CompareText",
                table: "QuestionFingerprints",
                column: "CompareText")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "IX_QuestionFingerprints_OutlineHash",
                table: "QuestionFingerprints",
                column: "OutlineHash",
                filter: "\"OutlineHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionFingerprints_WaitingScan",
                table: "QuestionFingerprints",
                column: "PairsScannedAt",
                filter: "\"PairsScannedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionPairs_DismissedBy",
                table: "QuestionPairs",
                column: "DismissedBy");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionPairs_Right",
                table: "QuestionPairs",
                column: "RightQuestionId");

            migrationBuilder.CreateIndex(
                name: "UQ_QuestionPairs_Questions",
                table: "QuestionPairs",
                columns: new[] { "LeftQuestionId", "RightQuestionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QuestionPairs");

            migrationBuilder.DropIndex(
                name: "IX_Questions_VariantGroup",
                table: "Questions");

            migrationBuilder.DropIndex(
                name: "IX_QuestionFingerprints_CompareText",
                table: "QuestionFingerprints");

            migrationBuilder.DropIndex(
                name: "IX_QuestionFingerprints_OutlineHash",
                table: "QuestionFingerprints");

            migrationBuilder.DropIndex(
                name: "IX_QuestionFingerprints_WaitingScan",
                table: "QuestionFingerprints");

            migrationBuilder.DropColumn(
                name: "VariantGroupId",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "CompareText",
                table: "QuestionFingerprints");

            migrationBuilder.DropColumn(
                name: "OutlineHash",
                table: "QuestionFingerprints");

            migrationBuilder.DropColumn(
                name: "PairsScannedAt",
                table: "QuestionFingerprints");

            migrationBuilder.DropColumn(
                name: "StampHash",
                table: "QuestionFingerprints");

            migrationBuilder.DropColumn(
                name: "VariantGroupId",
                table: "ExamQuestions");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
