using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Domain.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ELearning.Infrastructure.Persistence.Configurations;

/// <summary>Chấm công & lương giáo viên, thời khóa biểu (D-57, docs/04b-csdl-luot-thi-ket-qua.md mục 3d).</summary>
internal sealed class TeacherPayRateConfiguration : IEntityTypeConfiguration<TeacherPayRate>
{
    public void Configure(EntityTypeBuilder<TeacherPayRate> builder)
    {
        builder.ToTable("TeacherPayRates");
        builder.HasKey(r => r.TeacherId);
        builder.Property(r => r.MainRate).HasPrecision(12, 0);
        builder.Property(r => r.TcRate).HasPrecision(12, 0);
        builder.Property(r => r.BaseSalary).HasPrecision(12, 0).HasDefaultValue(0m);
        builder.Property(r => r.Title).HasMaxLength(TeacherPayRate.MaxTitleLength);
        builder.Property(r => r.Note).HasMaxLength(TeacherPayRate.MaxNoteLength);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.TeacherId).HasConstraintName("FK_TeacherPayRates_Teacher");
        builder.HasUserReference(r => r.UpdatedBy, "FK_TeacherPayRates_UpdatedBy");
    }
}

internal sealed class TimesheetEntryConfiguration : IEntityTypeConfiguration<TimesheetEntry>
{
    public void Configure(EntityTypeBuilder<TimesheetEntry> builder)
    {
        builder.ConfigureEntity("TimesheetEntries");
        builder.Property(e => e.Value).HasMaxLength(10).IsUnicode(false);
        builder.Ignore(e => e.Shifts);
        builder.HasUserReference(e => e.TeacherId, "FK_TimesheetEntries_Teacher");
        builder.HasUserReference(e => e.UpdatedBy, "FK_TimesheetEntries_UpdatedBy");

        // Một ô mỗi giáo viên × ngày × bảng; cũng là index tra theo tháng của một giáo viên
        builder.HasIndex(e => new { e.TeacherId, e.WorkDate, e.Sheet }).IsUnique().HasDatabaseName("UQ_TimesheetEntries_Teacher_Date_Sheet");
        builder.HasIndex(e => e.WorkDate).HasDatabaseName("IX_TimesheetEntries_WorkDate");
        builder.ToTable(t => t.HasEnumCheck<TimesheetSheet>("CK_TimesheetEntries_Sheet", "Sheet"));
    }
}

internal sealed class TimesheetMonthConfiguration : IEntityTypeConfiguration<TimesheetMonth>
{
    public void Configure(EntityTypeBuilder<TimesheetMonth> builder)
    {
        builder.ToTable("TimesheetMonths");
        builder.HasKey(m => new { m.TeacherId, m.Year, m.Month });
        builder.Property(m => m.SubstituteShifts).HasPrecision(6, 2);
        builder.Property(m => m.Bonus).HasPrecision(14, 0);
        builder.Property(m => m.Note).HasMaxLength(TimesheetMonth.MaxNoteLength);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.TeacherId).HasConstraintName("FK_TimesheetMonths_Teacher");
        builder.HasUserReference(m => m.UpdatedBy, "FK_TimesheetMonths_UpdatedBy");
        builder.HasIndex(m => new { m.Year, m.Month }).HasDatabaseName("IX_TimesheetMonths_Period");
        builder.ToTable(t => t.HasCheckConstraint("CK_TimesheetMonths_Month", "\"Month\" BETWEEN 1 AND 12"));
    }
}

internal sealed class TimetableSlotConfiguration : IEntityTypeConfiguration<TimetableSlot>
{
    public void Configure(EntityTypeBuilder<TimetableSlot> builder)
    {
        builder.ConfigureEntity("TimetableSlots");
        builder.Property(s => s.ShiftCode).HasMaxLength(TimetableSlot.MaxShiftCodeLength).IsUnicode(false);
        builder.Property(s => s.Subject).HasMaxLength(TimetableSlot.MaxTextLength);
        builder.Property(s => s.ClassName).HasMaxLength(TimetableSlot.MaxTextLength);
        builder.Property(s => s.Room).HasMaxLength(TimetableSlot.MaxRoomLength);
        builder.Ignore(s => s.StaffIds);
        builder.HasUserReference(s => s.TeacherId, "FK_TimetableSlots_Teacher");
        builder.HasUserReference(s => s.Assistant1Id, "FK_TimetableSlots_Assistant1");
        builder.HasUserReference(s => s.Assistant2Id, "FK_TimetableSlots_Assistant2");
        builder.HasUserReference(s => s.CreatedBy, "FK_TimetableSlots_CreatedBy");
        builder.HasUserReference(s => s.UpdatedBy, "FK_TimetableSlots_UpdatedBy");
        builder.HasIndex(s => new { s.WeekStart, s.DayOfWeek, s.ShiftCode }).HasDatabaseName("IX_TimetableSlots_Week_Day_Shift");
        builder.ToTable(t =>
        {
            t.HasEnumCheck<SchoolLevel>("CK_TimetableSlots_Level", "Level");
            t.HasCheckConstraint("CK_TimetableSlots_DayOfWeek", "\"DayOfWeek\" BETWEEN 1 AND 7");
            t.HasCheckConstraint("CK_TimetableSlots_WeekStart_Monday", "EXTRACT(ISODOW FROM \"WeekStart\") = 1");
        });
    }
}
