using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PracticeSectionChildren : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PracticeSections_Name",
                table: "PracticeSections");

            migrationBuilder.AddColumn<Guid>(
                name: "ParentId",
                table: "PracticeSections",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_PracticeSections_Parent_Name",
                table: "PracticeSections",
                columns: new[] { "ParentId", "Name" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "FK_PracticeSections_Parent",
                table: "PracticeSections",
                column: "ParentId",
                principalTable: "PracticeSections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Mục con có sẵn của "Toán 10" (D-52): chỉ tạo khi mục gốc còn tồn tại; quản trị đổi tên / xóa thì không tạo lại
            var children = new[] { "Đề GK1", "Đề CK1", "Đề GK2", "Đề CK2", "Chuyên đề" };
            for (var i = 0; i < children.Length; i++)
            {
                var id = $"0d520000-0000-4000-8000-00000000000{i + 1}";
                migrationBuilder.Sql($"""
                    INSERT INTO "PracticeSections" ("Id", "Name", "SortOrder", "IsActive", "Revision", "CreatedAt", "RowVersion", "ParentId")
                    SELECT '{id}'::uuid, '{children[i]}', {i}, TRUE, 0,
                           TIMESTAMPTZ '2026-12-02 00:00:00+00', decode(replace('{id}', '-', ''), 'hex'), p."Id"
                    FROM "PracticeSections" p
                    WHERE p."Id" = '0d490000-0000-4000-8000-000000000001'::uuid
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DELETE FROM "PracticeSectionExams" WHERE "SectionId" IN (SELECT "Id" FROM "PracticeSections" WHERE "ParentId" IS NOT NULL)""");
            migrationBuilder.Sql("""DELETE FROM "PracticeSections" WHERE "ParentId" IS NOT NULL""");

            migrationBuilder.DropForeignKey(
                name: "FK_PracticeSections_Parent",
                table: "PracticeSections");

            migrationBuilder.DropIndex(
                name: "UX_PracticeSections_Parent_Name",
                table: "PracticeSections");

            migrationBuilder.DropColumn(
                name: "ParentId",
                table: "PracticeSections");

            migrationBuilder.CreateIndex(
                name: "UX_PracticeSections_Name",
                table: "PracticeSections",
                column: "Name",
                unique: true);
        }
    }
}
