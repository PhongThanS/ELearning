using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TimetableWeeks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TimetableSlots_Day_Shift",
                table: "TimetableSlots");

            migrationBuilder.AddColumn<DateOnly>(
                name: "WeekStart",
                table: "TimetableSlots",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // Lịch cũ (một tuần lặp lại) chuyển thành lịch của tuần hiện tại
            migrationBuilder.Sql(
                "UPDATE \"TimetableSlots\" SET \"WeekStart\" = date_trunc('week', now() AT TIME ZONE 'Asia/Ho_Chi_Minh')::date;");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_Week_Day_Shift",
                table: "TimetableSlots",
                columns: new[] { "WeekStart", "DayOfWeek", "ShiftCode" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TimetableSlots_WeekStart_Monday",
                table: "TimetableSlots",
                sql: "EXTRACT(ISODOW FROM \"WeekStart\") = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TimetableSlots_Week_Day_Shift",
                table: "TimetableSlots");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TimetableSlots_WeekStart_Monday",
                table: "TimetableSlots");

            migrationBuilder.DropColumn(
                name: "WeekStart",
                table: "TimetableSlots");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_Day_Shift",
                table: "TimetableSlots",
                columns: new[] { "DayOfWeek", "ShiftCode" });
        }
    }
}
