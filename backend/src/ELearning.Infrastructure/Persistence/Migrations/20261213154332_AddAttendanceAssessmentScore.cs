using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendanceAssessmentScore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AssessmentScore",
                table: "AttendanceRecords",
                type: "numeric(4,2)",
                precision: 4,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AttendanceRecords_AssessmentScore",
                table: "AttendanceRecords",
                sql: "\"AssessmentScore\" IS NULL OR (\"AssessmentScore\" >= 0 AND \"AssessmentScore\" <= 10)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AttendanceRecords_AssessmentScore",
                table: "AttendanceRecords");

            migrationBuilder.DropColumn(
                name: "AssessmentScore",
                table: "AttendanceRecords");
        }
    }
}
