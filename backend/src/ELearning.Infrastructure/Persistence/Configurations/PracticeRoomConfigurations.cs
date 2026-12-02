using ELearning.Domain.Exams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ELearning.Infrastructure.Persistence.Configurations;

internal sealed class PracticeSectionConfiguration : IEntityTypeConfiguration<PracticeSection>
{
    public void Configure(EntityTypeBuilder<PracticeSection> builder)
    {
        builder.ConfigureEntity("PracticeSections");
        builder.Property(s => s.Name).HasMaxLength(PracticeSection.MaxNameLength).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(PracticeSection.MaxDescriptionLength);
        // Tên không trùng trong cùng mục cha (mục gốc coi null là một nhóm: NULLS NOT DISTINCT)
        builder.HasIndex(s => new { s.ParentId, s.Name }).IsUnique().AreNullsDistinct(false).HasDatabaseName("UX_PracticeSections_Parent_Name");
        builder.HasOne<PracticeSection>().WithMany().HasForeignKey(s => s.ParentId).HasConstraintName("FK_PracticeSections_Parent").OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Exams)
            .WithOne()
            .HasForeignKey(e => e.SectionId)
            .HasConstraintName("FK_PracticeSectionExams_Section")
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.HasUserReference(s => s.CreatedBy, "FK_PracticeSections_CreatedBy");
        builder.HasUserReference(s => s.UpdatedBy, "FK_PracticeSections_UpdatedBy");
    }
}

internal sealed class PracticeSectionExamConfiguration : IEntityTypeConfiguration<PracticeSectionExam>
{
    public void Configure(EntityTypeBuilder<PracticeSectionExam> builder)
    {
        builder.ToTable("PracticeSectionExams");
        builder.HasKey(e => new { e.SectionId, e.ExamId }).HasName("PK_PracticeSectionExams");
        builder.HasOne<Exam>().WithMany().HasForeignKey(e => e.ExamId).HasConstraintName("FK_PracticeSectionExams_Exam");
        builder.HasUserReference(e => e.AddedBy, "FK_PracticeSectionExams_AddedBy");
        // Danh sách đề của mục theo thứ tự; tra đề đang nằm ở những mục nào
        builder.HasIndex(e => new { e.SectionId, e.SortOrder }).HasDatabaseName("IX_PracticeSectionExams_Section_SortOrder");
        builder.HasIndex(e => e.ExamId).HasDatabaseName("IX_PracticeSectionExams_ExamId");
    }
}
