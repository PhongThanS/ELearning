using ELearning.Domain.Classes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ELearning.Infrastructure.Persistence.Configurations;

internal sealed class ClassroomConfiguration : IEntityTypeConfiguration<Classroom>
{
    public void Configure(EntityTypeBuilder<Classroom> builder)
    {
        builder.ConfigureEntity("Classrooms");
        builder.Property(c => c.Code).IsCode(Classroom.MaxCodeLength);
        builder.Property(c => c.Name).HasMaxLength(Classroom.MaxNameLength).IsRequired();
        builder.Property(c => c.SchoolYear).HasMaxLength(Classroom.MaxSchoolYearLength);
        builder.Property(c => c.Description).HasMaxLength(Classroom.MaxDescriptionLength);
        builder.HasIndex(c => c.Code).IsUnique().HasDatabaseName("UQ_Classrooms_Code");
        builder.HasUserReference(c => c.CreatedBy, "FK_Classrooms_CreatedBy");
        builder.HasUserReference(c => c.UpdatedBy, "FK_Classrooms_UpdatedBy");
        builder.HasUserReference(c => c.HomeroomTeacherId, "FK_Classrooms_HomeroomTeacher");

        builder.HasMany(c => c.Students).WithOne().HasForeignKey(s => s.ClassroomId)
            .HasConstraintName("FK_ClassroomStudents_Classroom");

        builder.ToTable(t => t.HasCheckConstraint("CK_Classrooms_Dates", "\"EndDate\" IS NULL OR \"StartDate\" IS NULL OR \"EndDate\" >= \"StartDate\""));
    }
}

/// <summary>Phòng Zoom của lớp (D-109), tối đa một dòng mỗi lớp.</summary>
internal sealed class ClassroomZoomRoomConfiguration : IEntityTypeConfiguration<ClassroomZoomRoom>
{
    public void Configure(EntityTypeBuilder<ClassroomZoomRoom> builder)
    {
        builder.ToTable("ClassroomZoomRooms", t => t.HasCheckConstraint("CK_ClassroomZoomRooms_MeetingNumber", "\"MeetingNumber\" ~ '^[0-9]{9,11}$'"));
        builder.HasKey(r => r.ClassroomId).HasName("PK_ClassroomZoomRooms");
        builder.Property(r => r.MeetingNumber).HasMaxLength(ClassroomZoomRoom.MaxMeetingNumberLength).IsUnicode(false).IsRequired();
        builder.Property(r => r.Passcode).HasMaxLength(ClassroomZoomRoom.MaxPasscodeLength);
        builder.Property(r => r.LinkToken).HasMaxLength(ClassroomZoomRoom.MaxLinkTokenLength).IsUnicode(false);
        builder.Ignore(r => r.JoinUrl);
        builder.Ignore(r => r.JoinPasscode);
        builder.HasOne<Classroom>().WithOne().HasForeignKey<ClassroomZoomRoom>(r => r.ClassroomId).HasConstraintName("FK_ClassroomZoomRooms_Classroom");
        builder.HasUserReference(r => r.UpdatedBy, "FK_ClassroomZoomRooms_UpdatedBy");
    }
}

/// <summary>Bảng nối nhiều-nhiều học viên ↔ lớp (D-28).</summary>
internal sealed class ClassroomStudentConfiguration : IEntityTypeConfiguration<ClassroomStudent>
{
    public void Configure(EntityTypeBuilder<ClassroomStudent> builder)
    {
        builder.ToTable("ClassroomStudents");
        builder.HasKey(s => new { s.ClassroomId, s.UserId }).HasName("PK_ClassroomStudents");
        builder.HasUserReference(s => s.UserId, "FK_ClassroomStudents_User");
        // Tra "lớp của học viên" (trang Lớp của tôi, quyền xem đề) theo UserId
        builder.HasIndex(s => s.UserId).HasDatabaseName("IX_ClassroomStudents_User");
    }
}
