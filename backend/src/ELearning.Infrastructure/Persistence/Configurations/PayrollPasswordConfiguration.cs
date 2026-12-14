using ELearning.Domain.Identity;
using ELearning.Domain.Payroll;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ELearning.Infrastructure.Persistence.Configurations;

internal sealed class PayrollPasswordConfiguration : IEntityTypeConfiguration<PayrollPassword>
{
    public void Configure(EntityTypeBuilder<PayrollPassword> builder)
    {
        builder.ToTable("PayrollPasswords");
        builder.HasKey(p => p.UserId).HasName("PK_PayrollPasswords");
        builder.Property(p => p.UserId).ValueGeneratedNever();
        builder.Property(p => p.PasswordHash).HasMaxLength(500).IsUnicode(false).IsRequired();
        builder.HasOne<User>().WithOne().HasForeignKey<PayrollPassword>(p => p.UserId)
            .HasConstraintName("FK_PayrollPasswords_User").OnDelete(DeleteBehavior.Restrict);
    }
}
