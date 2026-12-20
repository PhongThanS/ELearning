using ELearning.Domain.Accounting;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ELearning.Infrastructure.Persistence.Configurations;

/// <summary>Kế toán: học phí và sổ thu – chi (D-72, docs/04b-csdl-luot-thi-ket-qua.md mục 3e).</summary>
internal sealed class TuitionProfileConfiguration : IEntityTypeConfiguration<TuitionProfile>
{
    public void Configure(EntityTypeBuilder<TuitionProfile> builder)
    {
        builder.ToTable("TuitionProfiles");
        builder.HasKey(p => p.StudentId);
        builder.Property(p => p.Note).HasMaxLength(TuitionProfile.MaxNoteLength);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.StudentId).HasConstraintName("FK_TuitionProfiles_Student");
        builder.HasUserReference(p => p.UpdatedBy, "FK_TuitionProfiles_UpdatedBy");
        builder.ToTable(t => t.HasCheckConstraint("CK_TuitionProfiles_Level", "\"DiscountLevel\" BETWEEN 0 AND 3"));
    }
}

internal sealed class TuitionPaymentConfiguration : IEntityTypeConfiguration<TuitionPayment>
{
    public void Configure(EntityTypeBuilder<TuitionPayment> builder)
    {
        builder.ConfigureEntity("TuitionPayments");
        builder.Property(p => p.FeeOverride).HasPrecision(12, 0);
        builder.Property(p => p.Method).HasMaxLength(TuitionPayment.MaxMethodLength);
        builder.Property(p => p.Note).HasMaxLength(TuitionPayment.MaxNoteLength);
        builder.HasUserReference(p => p.StudentId, "FK_TuitionPayments_Student");
        builder.HasUserReference(p => p.RecordedBy, "FK_TuitionPayments_RecordedBy");
        builder.HasIndex(p => new { p.StudentId, p.Year, p.Month }).IsUnique().HasDatabaseName("UQ_TuitionPayments_Student_Period");
        builder.HasIndex(p => new { p.Year, p.Month }).HasDatabaseName("IX_TuitionPayments_Period");
        builder.ToTable(t => t.HasCheckConstraint("CK_TuitionPayments_Month", "\"Month\" BETWEEN 1 AND 12"));
    }
}

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ConfigureEntity("LedgerEntries");
        builder.Property(e => e.Content).HasMaxLength(LedgerEntry.MaxContentLength);
        builder.Property(e => e.Amount).HasPrecision(14, 0);
        builder.HasUserReference(e => e.CreatedBy, "FK_LedgerEntries_CreatedBy");
        builder.HasIndex(e => e.EntryDate).HasDatabaseName("IX_LedgerEntries_EntryDate");
        builder.ToTable(t => t.HasEnumCheck<LedgerKind>("CK_LedgerEntries_Kind", "Kind"));
    }
}
