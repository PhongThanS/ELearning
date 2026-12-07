using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ELearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TeacherPayroll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TeacherPayRates",
                columns: table => new
                {
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: false),
                    MainRate = table.Column<decimal>(type: "numeric(12,0)", precision: 12, scale: 0, nullable: false),
                    TcRate = table.Column<decimal>(type: "numeric(12,0)", precision: 12, scale: 0, nullable: false),
                    Title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherPayRates", x => x.TeacherId);
                    table.ForeignKey(
                        name: "FK_TeacherPayRates_Teacher",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherPayRates_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TimesheetEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Sheet = table.Column<string>(type: "character varying(40)", unicode: false, maxLength: 40, nullable: false),
                    Value = table.Column<string>(type: "character varying(10)", unicode: false, maxLength: 10, nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimesheetEntries", x => x.Id);
                    table.CheckConstraint("CK_TimesheetEntries_Sheet", "\"Sheet\" IN ('THCS','THPT','TC')");
                    table.ForeignKey(
                        name: "FK_TimesheetEntries_Teacher",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimesheetEntries_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TimesheetMonths",
                columns: table => new
                {
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    SubstituteShifts = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    Bonus = table.Column<decimal>(type: "numeric(14,0)", precision: 14, scale: 0, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimesheetMonths", x => new { x.TeacherId, x.Year, x.Month });
                    table.CheckConstraint("CK_TimesheetMonths_Month", "\"Month\" BETWEEN 1 AND 12");
                    table.ForeignKey(
                        name: "FK_TimesheetMonths_Teacher",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimesheetMonths_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TimetableSlots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DayOfWeek = table.Column<int>(type: "integer", nullable: false),
                    ShiftCode = table.Column<string>(type: "character varying(30)", unicode: false, maxLength: 30, nullable: false),
                    Level = table.Column<string>(type: "character varying(40)", unicode: false, maxLength: 40, nullable: false),
                    IsTc = table.Column<bool>(type: "boolean", nullable: false),
                    Subject = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ClassName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Room = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    TeacherId = table.Column<Guid>(type: "uuid", nullable: true),
                    Assistant1Id = table.Column<Guid>(type: "uuid", nullable: true),
                    Assistant2Id = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimetableSlots", x => x.Id);
                    table.CheckConstraint("CK_TimetableSlots_DayOfWeek", "\"DayOfWeek\" BETWEEN 1 AND 7");
                    table.CheckConstraint("CK_TimetableSlots_Level", "\"Level\" IN ('THCS','THPT')");
                    table.ForeignKey(
                        name: "FK_TimetableSlots_Assistant1",
                        column: x => x.Assistant1Id,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimetableSlots_Assistant2",
                        column: x => x.Assistant2Id,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimetableSlots_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimetableSlots_Teacher",
                        column: x => x.TeacherId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TimetableSlots_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherPayRates_UpdatedBy",
                table: "TeacherPayRates",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TimesheetEntries_UpdatedBy",
                table: "TimesheetEntries",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TimesheetEntries_WorkDate",
                table: "TimesheetEntries",
                column: "WorkDate");

            migrationBuilder.CreateIndex(
                name: "UQ_TimesheetEntries_Teacher_Date_Sheet",
                table: "TimesheetEntries",
                columns: new[] { "TeacherId", "WorkDate", "Sheet" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TimesheetMonths_Period",
                table: "TimesheetMonths",
                columns: new[] { "Year", "Month" });

            migrationBuilder.CreateIndex(
                name: "IX_TimesheetMonths_UpdatedBy",
                table: "TimesheetMonths",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_Assistant1Id",
                table: "TimetableSlots",
                column: "Assistant1Id");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_Assistant2Id",
                table: "TimetableSlots",
                column: "Assistant2Id");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_CreatedBy",
                table: "TimetableSlots",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_Day_Shift",
                table: "TimetableSlots",
                columns: new[] { "DayOfWeek", "ShiftCode" });

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_TeacherId",
                table: "TimetableSlots",
                column: "TeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_TimetableSlots_UpdatedBy",
                table: "TimetableSlots",
                column: "UpdatedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeacherPayRates");

            migrationBuilder.DropTable(
                name: "TimesheetEntries");

            migrationBuilder.DropTable(
                name: "TimesheetMonths");

            migrationBuilder.DropTable(
                name: "TimetableSlots");
        }
    }
}
