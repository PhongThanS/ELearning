using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PracticeRoomSections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PracticeSections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeSections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PracticeSections_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PracticeSections_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PracticeSectionExams",
                columns: table => new
                {
                    SectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExamId = table.Column<Guid>(type: "uuid", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    AddedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    AddedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeSectionExams", x => new { x.SectionId, x.ExamId });
                    table.ForeignKey(
                        name: "FK_PracticeSectionExams_AddedBy",
                        column: x => x.AddedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PracticeSectionExams_Exam",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PracticeSectionExams_Section",
                        column: x => x.SectionId,
                        principalTable: "PracticeSections",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeSectionExams_AddedBy",
                table: "PracticeSectionExams",
                column: "AddedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeSectionExams_ExamId",
                table: "PracticeSectionExams",
                column: "ExamId");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeSectionExams_Section_SortOrder",
                table: "PracticeSectionExams",
                columns: new[] { "SectionId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeSections_CreatedBy",
                table: "PracticeSections",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeSections_UpdatedBy",
                table: "PracticeSections",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "UX_PracticeSections_Name",
                table: "PracticeSections",
                column: "Name",
                unique: true);

            // Các mục có sẵn của Phòng luyện (D-49): chỉ tạo một lần; quản trị đổi tên / xóa thì không tạo lại
            InsertSection(migrationBuilder, new Guid("0d490000-0000-4000-8000-000000000001"), "Toán 10", 0);
            InsertSection(migrationBuilder, new Guid("0d490000-0000-4000-8000-000000000002"), "Toán 11", 1);
            InsertSection(migrationBuilder, new Guid("0d490000-0000-4000-8000-000000000003"), "Toán 12", 2);
            InsertSection(migrationBuilder, new Guid("0d490000-0000-4000-8000-000000000004"), "HSA", 3);
            InsertSection(migrationBuilder, new Guid("0d490000-0000-4000-8000-000000000005"), "Đề thi THPT Quốc gia", 4);
        }

        private static void InsertSection(MigrationBuilder migrationBuilder, Guid id, string name, int sortOrder) =>
            migrationBuilder.InsertData(
                table: "PracticeSections",
                columns: new[] { "Id", "Name", "SortOrder", "IsActive", "Revision", "CreatedAt", "RowVersion" },
                columnTypes: new[] { "uuid", "character varying(100)", "integer", "boolean", "integer", "timestamp with time zone", "bytea" },
                values: new object[] { id, name, sortOrder, true, 0, new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc), id.ToByteArray() });

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PracticeSectionExams");

            migrationBuilder.DropTable(
                name: "PracticeSections");
        }
    }
}
