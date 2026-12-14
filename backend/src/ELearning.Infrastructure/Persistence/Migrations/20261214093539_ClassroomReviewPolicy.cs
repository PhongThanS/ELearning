using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClassroomReviewPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReviewPolicy",
                table: "ExamAssignments",
                type: "character varying(40)",
                unicode: false,
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamAssignments_ReviewPolicy",
                table: "ExamAssignments",
                sql: "\"ReviewPolicy\" IN ('NEVER','AFTER_SUBMIT','AFTER_EXAM_END','AFTER_LAST_ATTEMPT')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamAssignments_ReviewPolicyClassroom",
                table: "ExamAssignments",
                sql: "\"ReviewPolicy\" IS NULL OR \"ClassroomId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamAssignments_ReviewPolicy",
                table: "ExamAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamAssignments_ReviewPolicyClassroom",
                table: "ExamAssignments");

            migrationBuilder.DropColumn(
                name: "ReviewPolicy",
                table: "ExamAssignments");
        }
    }
}
