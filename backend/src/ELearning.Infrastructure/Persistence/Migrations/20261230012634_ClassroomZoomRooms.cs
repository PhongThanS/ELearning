using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClassroomZoomRooms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ClassroomZoomRooms",
                columns: table => new
                {
                    ClassroomId = table.Column<Guid>(type: "uuid", nullable: false),
                    MeetingNumber = table.Column<string>(type: "character varying(11)", unicode: false, maxLength: 11, nullable: false),
                    Passcode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    LinkToken = table.Column<string>(type: "character varying(200)", unicode: false, maxLength: 200, nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassroomZoomRooms", x => x.ClassroomId);
                    table.CheckConstraint("CK_ClassroomZoomRooms_MeetingNumber", "\"MeetingNumber\" ~ '^[0-9]{9,11}$'");
                    table.ForeignKey(
                        name: "FK_ClassroomZoomRooms_Classroom",
                        column: x => x.ClassroomId,
                        principalTable: "Classrooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassroomZoomRooms_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomZoomRooms_UpdatedBy",
                table: "ClassroomZoomRooms",
                column: "UpdatedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClassroomZoomRooms");
        }
    }
}
