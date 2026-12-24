using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ELearning.Infrastructure.Persistence.Configurations;

/// <summary>Ảnh bài làm câu tự luận và email báo bài nộp (D-80, docs/04b-csdl-luot-thi-ket-qua.md).</summary>
internal sealed class AttemptAnswerImageConfiguration : IEntityTypeConfiguration<AttemptAnswerImage>
{
    public void Configure(EntityTypeBuilder<AttemptAnswerImage> builder)
    {
        builder.ConfigureEntity("AttemptAnswerImages");
        builder.Property(i => i.StorageKey).HasMaxLength(AttemptAnswerImage.StorageKeyLength).IsUnicode(false).IsRequired();
        builder.Property(i => i.ContentType).HasMaxLength(50).IsUnicode(false).IsRequired();

        builder.HasOne<AttemptAnswer>().WithMany().HasForeignKey(i => i.AttemptAnswerId)
            .HasConstraintName("FK_AttemptAnswerImages_Answer");
        builder.HasIndex(i => i.AttemptAnswerId).HasDatabaseName("IX_AttemptAnswerImages_Answer");
        builder.HasIndex(i => i.StorageKey).IsUnique().HasDatabaseName("UQ_AttemptAnswerImages_StorageKey");

        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_AttemptAnswerImages_ContentType",
                $"\"ContentType\" IN ({string.Join(",", AttemptAnswerImage.AllowedContentTypes.Select(c => $"'{c}'"))})");
            t.HasCheckConstraint("CK_AttemptAnswerImages_Size", "\"SizeBytes\" > 0");
        });
    }
}

/// <summary>Ảnh bài làm đã chữa (D-95, docs/04b-csdl-luot-thi-ket-qua.md mục 1.1a).</summary>
internal sealed class AttemptAnswerGradedImageConfiguration : IEntityTypeConfiguration<AttemptAnswerGradedImage>
{
    public void Configure(EntityTypeBuilder<AttemptAnswerGradedImage> builder)
    {
        builder.ConfigureEntity("AttemptAnswerGradedImages");
        builder.Property(i => i.StorageKey).HasMaxLength(AttemptAnswerImage.StorageKeyLength).IsUnicode(false).IsRequired();
        builder.Property(i => i.ContentType).HasMaxLength(50).IsUnicode(false).IsRequired();

        builder.HasOne<AttemptAnswer>().WithMany().HasForeignKey(i => i.AttemptAnswerId)
            .HasConstraintName("FK_AttemptAnswerGradedImages_Answer");
        builder.HasUserReference(i => i.CreatedBy, "FK_AttemptAnswerGradedImages_CreatedBy");

        // Không lọc: xóa đề / xóa tài khoản tìm cả ảnh đã bị thay
        builder.HasIndex(i => i.AttemptAnswerId).HasDatabaseName("IX_AttemptAnswerGradedImages_Answer");
        builder.HasIndex(i => new { i.AttemptAnswerId, i.PageNumber }).IsUnique().HasFilter("\"ReplacedAt\" IS NULL")
            .HasDatabaseName("UX_AttemptAnswerGradedImages_Answer_Page");
        builder.HasIndex(i => i.StorageKey).IsUnique().HasDatabaseName("UQ_AttemptAnswerGradedImages_StorageKey");

        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_AttemptAnswerGradedImages_ContentType",
                $"\"ContentType\" IN ({string.Join(",", AttemptAnswerImage.AllowedContentTypes.Select(c => $"'{c}'"))})");
            t.HasCheckConstraint("CK_AttemptAnswerGradedImages_Size", "\"SizeBytes\" > 0");
            t.HasCheckConstraint(
                "CK_AttemptAnswerGradedImages_Page", $"\"PageNumber\" BETWEEN 1 AND {AttemptAnswerImage.MaxPerAnswer}");
        });
    }
}

internal sealed class SubmissionEmailConfiguration : IEntityTypeConfiguration<SubmissionEmail>
{
    public void Configure(EntityTypeBuilder<SubmissionEmail> builder)
    {
        builder.ConfigureEntity("SubmissionEmails");
        builder.Property(e => e.Status).HasMaxLength(20);
        builder.Property(e => e.ErrorCode).HasMaxLength(50).IsUnicode(false);

        builder.HasOne<ExamAttempt>().WithMany().HasForeignKey(e => e.AttemptId).HasConstraintName("FK_SubmissionEmails_Attempt");
        builder.HasUserReference(e => e.RecipientUserId, "FK_SubmissionEmails_Recipient");

        // Kể cả khi không có người nhận (null) cũng chỉ một dòng mỗi lượt thi
        builder.HasIndex(e => new { e.AttemptId, e.RecipientUserId }).IsUnique().AreNullsDistinct(false)
            .HasDatabaseName("UQ_SubmissionEmails_Attempt_Recipient");
        builder.HasIndex(e => e.NextTryAt).HasFilter("\"Status\" IN ('PENDING','SENDING')").HasDatabaseName("IX_SubmissionEmails_Queue");

        builder.ToTable(t => t.HasEnumCheck<SubmissionEmailStatus>("CK_SubmissionEmails_Status", "Status"));
    }
}
