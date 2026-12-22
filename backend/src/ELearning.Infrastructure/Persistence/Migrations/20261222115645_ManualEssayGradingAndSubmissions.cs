using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManualEssayGradingAndSubmissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EssayGradingMode",
                table: "ExamVersions",
                type: "character varying(20)",
                unicode: false,
                maxLength: 20,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<int>(
                name: "ImageCount",
                table: "AttemptAnswers",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AttemptAnswerImages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptAnswerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(32)", unicode: false, maxLength: 32, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: false),
                    SizeBytes = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttemptAnswerImages", x => x.Id);
                    table.CheckConstraint("CK_AttemptAnswerImages_ContentType", "\"ContentType\" IN ('image/jpeg','image/png')");
                    table.CheckConstraint("CK_AttemptAnswerImages_Size", "\"SizeBytes\" > 0");
                    table.ForeignKey(
                        name: "FK_AttemptAnswerImages_Answer",
                        column: x => x.AttemptAnswerId,
                        principalTable: "AttemptAnswers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubmissionEmails",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", unicode: false, maxLength: 20, nullable: false),
                    Tries = table.Column<int>(type: "integer", nullable: false),
                    NextTryAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ErrorCode = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubmissionEmails", x => x.Id);
                    table.CheckConstraint("CK_SubmissionEmails_Status", "\"Status\" IN ('PENDING','SENDING','SENT','FAILED','SKIPPED')");
                    table.ForeignKey(
                        name: "FK_SubmissionEmails_Attempt",
                        column: x => x.AttemptId,
                        principalTable: "ExamAttempts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubmissionEmails_Recipient",
                        column: x => x.RecipientUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamVersions_EssayGradingMode",
                table: "ExamVersions",
                sql: "\"EssayGradingMode\" IN ('NONE','MANUAL')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AttemptAnswers_ImageCount",
                table: "AttemptAnswers",
                sql: "\"ImageCount\" BETWEEN 0 AND 10");

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswerImages_Answer",
                table: "AttemptAnswerImages",
                column: "AttemptAnswerId");

            migrationBuilder.CreateIndex(
                name: "UQ_AttemptAnswerImages_StorageKey",
                table: "AttemptAnswerImages",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubmissionEmails_Queue",
                table: "SubmissionEmails",
                column: "NextTryAt",
                filter: "\"Status\" IN ('PENDING','SENDING')");

            migrationBuilder.CreateIndex(
                name: "IX_SubmissionEmails_RecipientUserId",
                table: "SubmissionEmails",
                column: "RecipientUserId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubmissionEmails_Attempt_Recipient",
                table: "SubmissionEmails",
                columns: new[] { "AttemptId", "RecipientUserId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttemptAnswerImages");

            migrationBuilder.DropTable(
                name: "SubmissionEmails");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamVersions_EssayGradingMode",
                table: "ExamVersions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AttemptAnswers_ImageCount",
                table: "AttemptAnswers");

            migrationBuilder.DropColumn(
                name: "EssayGradingMode",
                table: "ExamVersions");

            migrationBuilder.DropColumn(
                name: "ImageCount",
                table: "AttemptAnswers");
        }
    }
}
