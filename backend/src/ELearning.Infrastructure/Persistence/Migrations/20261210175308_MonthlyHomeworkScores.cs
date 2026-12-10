using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MonthlyHomeworkScores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonthlyHomeworkScores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassroomId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    FinalScore = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonthlyHomeworkScores", x => x.Id);
                    table.CheckConstraint("CK_MonthlyHomeworkScores_Month", "\"Month\" BETWEEN 1 AND 12");
                    table.CheckConstraint("CK_MonthlyHomeworkScores_Score", "\"FinalScore\" IS NULL OR (\"FinalScore\" >= 0 AND \"FinalScore\" <= 10)");
                    table.ForeignKey(
                        name: "FK_MonthlyHomeworkScores_Classroom",
                        column: x => x.ClassroomId,
                        principalTable: "Classrooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlyHomeworkScores_Student",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MonthlyHomeworkScores_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyHomeworkScores_StudentId",
                table: "MonthlyHomeworkScores",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_MonthlyHomeworkScores_UpdatedBy",
                table: "MonthlyHomeworkScores",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "UQ_MonthlyHomeworkScores_Class_Month_Student",
                table: "MonthlyHomeworkScores",
                columns: new[] { "ClassroomId", "Year", "Month", "StudentId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonthlyHomeworkScores");
        }
    }
}
