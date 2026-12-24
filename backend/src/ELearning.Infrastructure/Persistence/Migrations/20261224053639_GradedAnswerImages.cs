using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GradedAnswerImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttemptAnswerGradedImages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptAnswerId = table.Column<Guid>(type: "uuid", nullable: false),
                    PageNumber = table.Column<int>(type: "integer", nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(32)", unicode: false, maxLength: 32, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", unicode: false, maxLength: 50, nullable: false),
                    SizeBytes = table.Column<int>(type: "integer", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReplacedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttemptAnswerGradedImages", x => x.Id);
                    table.CheckConstraint("CK_AttemptAnswerGradedImages_ContentType", "\"ContentType\" IN ('image/jpeg','image/png')");
                    table.CheckConstraint("CK_AttemptAnswerGradedImages_Page", "\"PageNumber\" BETWEEN 1 AND 10");
                    table.CheckConstraint("CK_AttemptAnswerGradedImages_Size", "\"SizeBytes\" > 0");
                    table.ForeignKey(
                        name: "FK_AttemptAnswerGradedImages_Answer",
                        column: x => x.AttemptAnswerId,
                        principalTable: "AttemptAnswers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttemptAnswerGradedImages_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswerGradedImages_Answer",
                table: "AttemptAnswerGradedImages",
                column: "AttemptAnswerId");

            migrationBuilder.CreateIndex(
                name: "IX_AttemptAnswerGradedImages_CreatedBy",
                table: "AttemptAnswerGradedImages",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "UQ_AttemptAnswerGradedImages_StorageKey",
                table: "AttemptAnswerGradedImages",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_AttemptAnswerGradedImages_Answer_Page",
                table: "AttemptAnswerGradedImages",
                columns: new[] { "AttemptAnswerId", "PageNumber" },
                unique: true,
                filter: "\"ReplacedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttemptAnswerGradedImages");
        }
    }
}
