using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <summary>Quy tắc pool lọc theo nhiều tag: cột Tag (một tag) thành mảng Tags, chuyển tag cũ sang.</summary>
    public partial class PoolRuleMultipleTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "Tags",
                table: "ExamPoolRules",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.Sql("UPDATE \"ExamPoolRules\" SET \"Tags\" = ARRAY[\"Tag\"] WHERE \"Tag\" IS NOT NULL AND btrim(\"Tag\") <> ''");

            migrationBuilder.DropColumn(
                name: "Tag",
                table: "ExamPoolRules");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Tag",
                table: "ExamPoolRules",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            // Chỉ giữ được một tag: lấy tag đầu tiên
            migrationBuilder.Sql("UPDATE \"ExamPoolRules\" SET \"Tag\" = \"Tags\"[1] WHERE cardinality(\"Tags\") > 0");

            migrationBuilder.DropColumn(
                name: "Tags",
                table: "ExamPoolRules");
        }
    }
}
