using ELearning.Domain.Attempts;
using ELearning.Domain.Audit;
using ELearning.Domain.Classes;
using ELearning.Domain.Exams;
using ELearning.Domain.Identity;
using ELearning.Domain.Media;
using ELearning.Domain.Questions;
using ELearning.Domain.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ELearning.Application.Common.Abstractions;

/// <summary>
/// DbContext nhìn từ tầng Application (quyết định D-23: application service làm việc trực tiếp với DbSet;
/// repository riêng chỉ dành cho thao tác đặc biệt như khóa dòng).
/// </summary>
public interface IAppDbContext
{
    DbSet<User> Users { get; }

    DbSet<Role> Roles { get; }

    DbSet<Permission> Permissions { get; }

    DbSet<UserRole> UserRoles { get; }

    DbSet<RolePermission> RolePermissions { get; }

    DbSet<UserGroup> UserGroups { get; }

    DbSet<UserGroupMember> UserGroupMembers { get; }

    DbSet<Classroom> Classrooms { get; }

    DbSet<ClassroomZoomRoom> ClassroomZoomRooms { get; }

    DbSet<ClassroomStudent> ClassroomStudents { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<QuestionCategory> QuestionCategories { get; }

    DbSet<Question> Questions { get; }

    DbSet<QuestionSet> QuestionSets { get; }

    DbSet<QuestionFingerprint> QuestionFingerprints { get; }

    DbSet<QuestionPair> QuestionPairs { get; }

    DbSet<Exam> Exams { get; }

    DbSet<ExamVersion> ExamVersions { get; }

    DbSet<ExamQuestion> ExamQuestions { get; }

    DbSet<ExamAssignment> ExamAssignments { get; }

    DbSet<ExamUserOverride> ExamUserOverrides { get; }

    DbSet<AnswerKeyCorrection> AnswerKeyCorrections { get; }

    DbSet<ExamAttempt> ExamAttempts { get; }

    DbSet<AttemptQuestion> AttemptQuestions { get; }

    DbSet<AttemptAnswer> AttemptAnswers { get; }

    DbSet<AttemptEvent> AttemptEvents { get; }

    DbSet<AttemptAnswerImage> AttemptAnswerImages { get; }

    DbSet<AttemptAnswerGradedImage> AttemptAnswerGradedImages { get; }

    DbSet<SubmissionEmail> SubmissionEmails { get; }

    DbSet<ExamResult> ExamResults { get; }

    DbSet<ExamResultHistory> ExamResultHistory { get; }

    DbSet<AuditLog> AuditLogs { get; }

    DbSet<MediaFile> MediaFiles { get; }

    DbSet<ELearning.Domain.Videos.VideoLesson> VideoLessons { get; }

    DbSet<ELearning.Domain.Videos.VideoLessonClassroom> VideoLessonClassrooms { get; }

    DbSet<ELearning.Domain.Videos.VideoLessonPracticeExam> VideoLessonPracticeExams { get; }

    DbSet<ELearning.Domain.Settings.SystemSetting> SystemSettings { get; }

    DbSet<ELearning.Domain.Attendance.AttendanceSession> AttendanceSessions { get; }

    DbSet<ELearning.Domain.Attendance.AttendanceRecord> AttendanceRecords { get; }

    DbSet<ELearning.Domain.Attendance.StudentContact> StudentContacts { get; }

    DbSet<ELearning.Domain.Attendance.MonthlyHomeworkScore> MonthlyHomeworkScores { get; }

    DbSet<ELearning.Domain.Attendance.AttentionFlag> AttentionFlags { get; }

    DbSet<ELearning.Domain.Zalo.ZaloBroadcast> ZaloBroadcasts { get; }

    DbSet<ELearning.Domain.Zalo.ZaloMessage> ZaloMessages { get; }

    DbSet<ELearning.Domain.Exams.QuestionReport> QuestionReports { get; }

    DbSet<ELearning.Domain.Payroll.TeacherPayRate> TeacherPayRates { get; }

    DbSet<ELearning.Domain.Payroll.PayrollPassword> PayrollPasswords { get; }

    DbSet<ELearning.Domain.Payroll.TimesheetEntry> TimesheetEntries { get; }

    DbSet<ELearning.Domain.Payroll.TimesheetMonth> TimesheetMonths { get; }

    DbSet<ELearning.Domain.Accounting.TuitionProfile> TuitionProfiles { get; }

    DbSet<ELearning.Domain.Accounting.TuitionPayment> TuitionPayments { get; }

    DbSet<ELearning.Domain.Accounting.LedgerEntry> LedgerEntries { get; }

    DbSet<ELearning.Domain.Payroll.TimetableSlot> TimetableSlots { get; }

    DbSet<PracticeSection> PracticeSections { get; }

    DbSet<PracticeSectionExam> PracticeSectionExams { get; }

    DatabaseFacade Database { get; }

    ChangeTracker ChangeTracker { get; }

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
