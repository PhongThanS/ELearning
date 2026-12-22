using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExamAssignmentSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamAssignments_ReviewPolicyClassroom",
                table: "ExamAssignments");

            migrationBuilder.AddColumn<DateTime>(
                name: "CloseAt",
                table: "ExamAssignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "ExamAssignments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "ExamAssignments",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0]);

            // Dòng cũ cần RowVersion khác rỗng: API từ chối rowVersion rỗng nên nếu không sẽ không bao giờ sửa được dòng đó
            migrationBuilder.Sql("""UPDATE "ExamAssignments" SET "RowVersion" = uuid_send("Id");""");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamAssignments_GroupSettings",
                table: "ExamAssignments",
                sql: "\"GroupId\" IS NULL OR (\"CloseAt\" IS NULL AND \"ReviewPolicy\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamAssignments_NoteUser",
                table: "ExamAssignments",
                sql: "\"Note\" IS NULL OR \"UserId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamAssignments_GroupSettings",
                table: "ExamAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExamAssignments_NoteUser",
                table: "ExamAssignments");

            // Bản cũ chỉ cho dòng gán lớp có chính sách xem lại riêng
            migrationBuilder.Sql("""UPDATE "ExamAssignments" SET "ReviewPolicy" = NULL WHERE "ClassroomId" IS NULL;""");

            migrationBuilder.DropColumn(
                name: "CloseAt",
                table: "ExamAssignments");

            migrationBuilder.DropColumn(
                name: "Note",
                table: "ExamAssignments");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "ExamAssignments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExamAssignments_ReviewPolicyClassroom",
                table: "ExamAssignments",
                sql: "\"ReviewPolicy\" IS NULL OR \"ClassroomId\" IS NOT NULL");
        }
    }
}
