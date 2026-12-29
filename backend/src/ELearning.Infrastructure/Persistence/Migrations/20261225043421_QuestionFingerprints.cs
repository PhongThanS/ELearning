using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuestionFingerprints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "QuestionFingerprints",
                columns: table => new
                {
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleVersion = table.Column<int>(type: "integer", nullable: false),
                    StemHash = table.Column<Guid>(type: "uuid", nullable: false),
                    FormHash = table.Column<Guid>(type: "uuid", nullable: false),
                    TextHash = table.Column<Guid>(type: "uuid", nullable: false),
                    FoldedTextHash = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentHash = table.Column<Guid>(type: "uuid", nullable: false),
                    AnswerHash = table.Column<Guid>(type: "uuid", nullable: false),
                    ImageHash = table.Column<Guid>(type: "uuid", nullable: true),
                    ImageCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionFingerprints", x => x.QuestionId);
                    table.ForeignKey(
                        name: "FK_QuestionFingerprints_Question",
                        column: x => x.QuestionId,
                        principalTable: "Questions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuestionFingerprints_FoldedTextHash",
                table: "QuestionFingerprints",
                column: "FoldedTextHash");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionFingerprints_FormHash",
                table: "QuestionFingerprints",
                column: "FormHash");

            migrationBuilder.CreateIndex(
                name: "IX_QuestionFingerprints_TextHash",
                table: "QuestionFingerprints",
                column: "TextHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QuestionFingerprints");
        }
    }
}
