using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TeacherGradesEssays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // D-90: vai trò Giáo viên được chấm tự luận của lớp mình chủ nhiệm. Quyền mặc định chỉ được seed khi permission vừa tạo
            // (DatabaseSeeder), nên database đã có Attempt.Grade phải cấp ở đây; chạy đúng một lần nên quản trị bỏ đi thì không cấp lại.
            migrationBuilder.Sql(
                """
                INSERT INTO "RolePermissions" ("RoleId", "PermissionId")
                SELECT r."Id", p."Id"
                FROM "Roles" r CROSS JOIN "Permissions" p
                WHERE r."Code" = 'TEACHER' AND p."Code" = 'Attempt.Grade'
                ON CONFLICT DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bản cũ không giới hạn theo lớp: phải gỡ quyền, nếu không giáo viên chấm được bài của mọi lớp
            migrationBuilder.Sql(
                """
                DELETE FROM "RolePermissions"
                WHERE "RoleId" IN (SELECT "Id" FROM "Roles" WHERE "Code" = 'TEACHER')
                  AND "PermissionId" IN (SELECT "Id" FROM "Permissions" WHERE "Code" = 'Attempt.Grade');
                """);
        }
    }
}
