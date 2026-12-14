using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersonalPracticeExams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerUserId",
                table: "Exams",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceExamQuestionId",
                table: "Exams",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exams_Owner",
                table: "Exams",
                columns: new[] { "OwnerUserId", "SourceExamQuestionId" },
                filter: "\"OwnerUserId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Exams_OwnerUserId",
                table: "Exams",
                column: "OwnerUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Exams_OwnerUserId",
                table: "Exams");

            migrationBuilder.DropIndex(
                name: "IX_Exams_Owner",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "Exams");

            migrationBuilder.DropColumn(
                name: "SourceExamQuestionId",
                table: "Exams");
        }
    }
}
