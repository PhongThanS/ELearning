using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Attendance;
using ELearning.Domain.Audit;
using ELearning.Domain.Classes;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Identity;
using ELearning.Domain.Media;
using ELearning.Domain.Questions;
using ELearning.Domain.Results;
using ELearning.Domain.Videos;
using ELearning.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Infrastructure.Persistence;

public sealed class ELearningDbContext(DbContextOptions<ELearningDbContext> options) : DbContext(options), IAppDbContext
{
    public const string EnumCollation = "Latin1_General_100_BIN2";
    public const string QuestionCodeSequence = "QuestionCodeSequence";

    /// <summary>Mọi enum domain được lưu dạng UPPER_SNAKE_CASE (VARCHAR) kèm CHECK constraint.</summary>
    internal static readonly Type[] DomainEnums =
    [
        typeof(QuestionType), typeof(AnswerDataType), typeof(ContentFormat), typeof(ExamStatus),
        typeof(ExamVersionStatus), typeof(AccessMode), typeof(ExamKind), typeof(RetakeScoringPolicy), typeof(ScoreVisibility),
        typeof(ReviewPolicy), typeof(AttemptStatus), typeof(SubmitReason), typeof(AttemptEventType),
        typeof(RefreshTokenRevokedReason), typeof(AnswerKeyCorrectionType), typeof(QuestionDifficulty),
        typeof(AttendanceStatus), typeof(HomeworkStatus), typeof(ZaloMessageKind), typeof(ZaloMessageStatus),
        typeof(QuestionReportReason), typeof(QuestionReportStatus),
        typeof(TimesheetSheet), typeof(SchoolLevel), typeof(LedgerKind),
        typeof(EssayGradingMode), typeof(SubmissionEmailStatus), typeof(QuestionMatchKind), typeof(QuestionImageCheck),
    ];

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserGroup> UserGroups => Set<UserGroup>();

    public DbSet<UserGroupMember> UserGroupMembers => Set<UserGroupMember>();

    public DbSet<Classroom> Classrooms => Set<Classroom>();

    public DbSet<ClassroomZoomRoom> ClassroomZoomRooms => Set<ClassroomZoomRoom>();

    public DbSet<ClassroomStudent> ClassroomStudents => Set<ClassroomStudent>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<QuestionCategory> QuestionCategories => Set<QuestionCategory>();

    public DbSet<Question> Questions => Set<Question>();

    public DbSet<QuestionSet> QuestionSets => Set<QuestionSet>();

    public DbSet<QuestionFingerprint> QuestionFingerprints => Set<QuestionFingerprint>();

    public DbSet<QuestionPair> QuestionPairs => Set<QuestionPair>();

    public DbSet<Exam> Exams => Set<Exam>();

    public DbSet<ExamVersion> ExamVersions => Set<ExamVersion>();

    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();

    public DbSet<ExamAssignment> ExamAssignments => Set<ExamAssignment>();

    public DbSet<ExamUserOverride> ExamUserOverrides => Set<ExamUserOverride>();

    public DbSet<AnswerKeyCorrection> AnswerKeyCorrections => Set<AnswerKeyCorrection>();

    public DbSet<ExamAttempt> ExamAttempts => Set<ExamAttempt>();

    public DbSet<AttemptQuestion> AttemptQuestions => Set<AttemptQuestion>();

    public DbSet<AttemptAnswer> AttemptAnswers => Set<AttemptAnswer>();

    public DbSet<AttemptEvent> AttemptEvents => Set<AttemptEvent>();

    public DbSet<AttemptAnswerImage> AttemptAnswerImages => Set<AttemptAnswerImage>();

    public DbSet<AttemptAnswerGradedImage> AttemptAnswerGradedImages => Set<AttemptAnswerGradedImage>();

    public DbSet<SubmissionEmail> SubmissionEmails => Set<SubmissionEmail>();

    public DbSet<ExamResult> ExamResults => Set<ExamResult>();

    public DbSet<ExamResultHistory> ExamResultHistory => Set<ExamResultHistory>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<MediaFile> MediaFiles => Set<MediaFile>();

    public DbSet<ELearning.Domain.Payroll.PayrollPassword> PayrollPasswords => Set<ELearning.Domain.Payroll.PayrollPassword>();

    public DbSet<VideoLesson> VideoLessons => Set<VideoLesson>();

    public DbSet<VideoLessonClassroom> VideoLessonClassrooms => Set<VideoLessonClassroom>();

    public DbSet<VideoLessonPracticeExam> VideoLessonPracticeExams => Set<VideoLessonPracticeExam>();

    public DbSet<ELearning.Domain.Settings.SystemSetting> SystemSettings => Set<ELearning.Domain.Settings.SystemSetting>();

    public DbSet<AttendanceSession> AttendanceSessions => Set<AttendanceSession>();

    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

    public DbSet<StudentContact> StudentContacts => Set<StudentContact>();

    public DbSet<AttentionFlag> AttentionFlags => Set<AttentionFlag>();

    public DbSet<MonthlyHomeworkScore> MonthlyHomeworkScores => Set<MonthlyHomeworkScore>();

    public DbSet<ELearning.Domain.Zalo.ZaloBroadcast> ZaloBroadcasts => Set<ELearning.Domain.Zalo.ZaloBroadcast>();

    public DbSet<ELearning.Domain.Zalo.ZaloMessage> ZaloMessages => Set<ELearning.Domain.Zalo.ZaloMessage>();

    public DbSet<ELearning.Domain.Exams.QuestionReport> QuestionReports => Set<ELearning.Domain.Exams.QuestionReport>();

    public DbSet<ELearning.Domain.Payroll.TeacherPayRate> TeacherPayRates => Set<ELearning.Domain.Payroll.TeacherPayRate>();

    public DbSet<ELearning.Domain.Payroll.TimesheetEntry> TimesheetEntries => Set<ELearning.Domain.Payroll.TimesheetEntry>();

    public DbSet<ELearning.Domain.Payroll.TimesheetMonth> TimesheetMonths => Set<ELearning.Domain.Payroll.TimesheetMonth>();

    public DbSet<ELearning.Domain.Accounting.TuitionProfile> TuitionProfiles => Set<ELearning.Domain.Accounting.TuitionProfile>();

    public DbSet<ELearning.Domain.Accounting.TuitionPayment> TuitionPayments => Set<ELearning.Domain.Accounting.TuitionPayment>();

    public DbSet<ELearning.Domain.Accounting.LedgerEntry> LedgerEntries => Set<ELearning.Domain.Accounting.LedgerEntry>();

    public DbSet<ELearning.Domain.Payroll.TimetableSlot> TimetableSlots => Set<ELearning.Domain.Payroll.TimetableSlot>();

    public DbSet<PracticeSection> PracticeSections => Set<PracticeSection>();

    public DbSet<PracticeSectionExam> PracticeSectionExams => Set<PracticeSectionExam>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // UTC cho mọi DateTime (docs/10-bay-ky-thuat.md mục 1)
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>()
            .HaveColumnType("timestamp with time zone");
        configurationBuilder.Properties<DateTime?>()
            .HaveConversion<NullableUtcDateTimeConverter>()
            .HaveColumnType("timestamp with time zone");

        // Điểm mặc định DECIMAL(10,2); số đáp án / phần trăm được ghi đè trong từng configuration
        configurationBuilder.Properties<decimal>().HavePrecision(10, 2);

        // Enum → UPPER_SNAKE_CASE (docs/10-bay-ky-thuat.md mục 2).
        foreach (var enumType in DomainEnums)
        {
            var converter = typeof(SnakeCaseEnumConverter<>).MakeGenericType(enumType);
            configurationBuilder.Properties(enumType)
                .HaveConversion(converter).HaveMaxLength(40).AreUnicode(false);
            configurationBuilder.Properties(typeof(Nullable<>).MakeGenericType(enumType))
                .HaveConversion(converter).HaveMaxLength(40).AreUnicode(false);
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ELearningDbContext).Assembly);
        modelBuilder.HasSequence<long>(QuestionCodeSequence).StartsAt(1).IncrementsBy(1);
        // Đo độ giống của hai câu hỏi (D-105). Migration chạy bằng tài khoản quản trị nên tạo được extension (D-101)
        modelBuilder.HasPostgresExtension("pg_trgm");

        // Không cascade ở DB: hệ thống xóa mềm và tránh "multiple cascade paths" (D-16, docs/10-bay-ky-thuat.md mục 9).
        // Ngoại lệ: ClientCascade (DB vẫn NO ACTION) cho bảng con thuần túy như option của câu hỏi,
        // để EF xóa được dòng con khi thay danh sách option.
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            if (foreignKey.DeleteBehavior != DeleteBehavior.ClientCascade)
            {
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        UpdateRowVersions();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        UpdateRowVersions();
        return base.SaveChanges();
    }

    private void UpdateRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries<ELearning.Domain.Common.IHasRowVersion>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Property(nameof(ELearning.Domain.Common.IHasRowVersion.RowVersion)).CurrentValue = Guid.NewGuid().ToByteArray();
            }
        }
    }
}
