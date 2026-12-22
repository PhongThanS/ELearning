using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowUntimedExamVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamVersions_Duration",
                table: "ExamVersions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamVersions_Duration",
                table: "ExamVersions",
                sql: "\"DurationMinutes\" BETWEEN 0 AND 600");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamVersions_Duration",
                table: "ExamVersions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamVersions_Duration",
                table: "ExamVersions",
                sql: "\"DurationMinutes\" BETWEEN 1 AND 600");
        }
    }
}
