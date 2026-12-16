using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttemptQuestionTimeSpent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TimeSpentSeconds",
                table: "AttemptQuestions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AttemptQuestions_TimeSpent",
                table: "AttemptQuestions",
                sql: "\"TimeSpentSeconds\" IS NULL OR \"TimeSpentSeconds\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AttemptQuestions_TimeSpent",
                table: "AttemptQuestions");

            migrationBuilder.DropColumn(
                name: "TimeSpentSeconds",
                table: "AttemptQuestions");
        }
    }
}
