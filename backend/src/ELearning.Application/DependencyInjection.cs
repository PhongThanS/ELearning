using ELearning.Application.Admin;
using ELearning.Application.AnswerImages;
using ELearning.Application.Attempts;
using ELearning.Application.Audit;
using ELearning.Application.Auth;
using ELearning.Application.Classes;
using ELearning.Application.Exams;
using ELearning.Application.Grading;
using ELearning.Application.Groups;
using ELearning.Application.Media;
using ELearning.Application.Monitoring;
using ELearning.Application.PracticeRoom;
using ELearning.Application.Questions;
using ELearning.Application.Roles;
using ELearning.Application.Users;
using ELearning.Application.Videos;
using ELearning.Domain.Grading;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ILockedUserCleanupService, LockedUserCleanupService>();
        services.AddScoped<IGroupService, GroupService>();
        services.AddScoped<IClassroomService, ClassroomService>();
        services.AddScoped<IClassScoreReportService, ClassScoreReportService>();
        services.AddSingleton<ELearning.Application.Common.SecretProtector>();
        services.AddScoped<ELearning.Application.LiveRooms.IZoomSettingService, ELearning.Application.LiveRooms.ZoomSettingService>();
        services.AddScoped<ELearning.Application.LiveRooms.ILiveRoomService, ELearning.Application.LiveRooms.LiveRoomService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IQuestionService, QuestionService>();
        services.AddScoped<IQuestionSetService, QuestionSetService>();
        services.AddScoped<IQuestionDuplicateService, QuestionDuplicateService>();
        services.AddScoped<IQuestionFingerprintService, QuestionDuplicateService>();
        services.AddScoped<IQuestionPairScanner, QuestionPairScanner>();
        services.AddScoped<IQuestionPairService, QuestionPairService>();
        services.AddScoped<IVariantGroupService, VariantGroupService>();
        services.AddScoped<IQuestionImportService, QuestionImportService>();
        services.AddScoped<IUserImportService, UserImportService>();
        services.AddScoped<IVideoImportService, VideoImportService>();
        services.AddScoped<IExamMarkdownImportService, ExamMarkdownImportService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<IExamAssignmentService, ExamAssignmentService>();
        services.AddScoped<IExamVersionService, ExamVersionService>();
        services.AddScoped<IPracticeRoomService, PracticeRoomService>();
        services.AddScoped<IVideoService, VideoService>();
        services.AddScoped<IVideoPracticeService, VideoPracticeService>();
        services.AddScoped<ELearning.Application.Attendance.IAttendanceService, ELearning.Application.Attendance.AttendanceService>();
        services.AddScoped<ELearning.Application.Attendance.IHomeworkReportService, ELearning.Application.Attendance.HomeworkReportService>();

        services.AddSingleton<ELearning.Application.Zalo.ZaloMessageComposer>();
        services.AddScoped<ELearning.Application.Zalo.IZaloBroadcastService, ELearning.Application.Zalo.ZaloBroadcastService>();
        services.AddScoped<ELearning.Application.Questions.IQuestionReportService, ELearning.Application.Questions.QuestionReportService>();
        services.AddScoped<ELearning.Application.Accounting.IAccountingService, ELearning.Application.Accounting.AccountingService>();
        services.AddScoped<ELearning.Application.Payroll.IPayrollService, ELearning.Application.Payroll.PayrollService>();
        services.AddScoped<ELearning.Application.Payroll.IPayrollLockService, ELearning.Application.Payroll.PayrollLockService>();
        services.AddScoped<ELearning.Application.Payroll.ITimetableService, ELearning.Application.Payroll.TimetableService>();
        services.AddScoped<ELearning.Application.Zalo.IZaloDispatchService, ELearning.Application.Zalo.ZaloDispatchService>();

        services.AddSingleton(GradingEngine.Default);
        services.AddScoped<IGradingService, GradingService>();
        services.AddScoped<IAttemptFinalizer, AttemptFinalizer>();
        services.AddScoped<IAttemptService, AttemptService>();
        services.AddScoped<IPersonalPracticeService, PersonalPracticeService>();
        services.AddScoped<AttemptExpirationService>();
        services.AddScoped<IAttemptExpirationService>(sp => sp.GetRequiredService<AttemptExpirationService>());
        services.AddScoped<IExamAttemptCloser>(sp => sp.GetRequiredService<AttemptExpirationService>());
        services.AddScoped<IAdminAttemptService, AdminAttemptService>();
        services.AddScoped<IExamActivityService, ExamActivityService>();
        services.AddScoped<IResultAdminService, ResultAdminService>();
        services.AddScoped<IAnswerKeyService, AnswerKeyService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IDashboardInsightsService, DashboardInsightsService>();
        services.AddScoped<ELearning.Application.Students.IStudentInsightsService, ELearning.Application.Students.StudentInsightsService>();
        services.AddScoped<IManualGradingService, ManualGradingService>();
        services.AddScoped<ELearning.Application.EssayPackages.IEssayPackageService, ELearning.Application.EssayPackages.EssayPackageService>();
        services.AddScoped<ELearning.Application.EssayPackages.IEssayImportService, ELearning.Application.EssayPackages.EssayImportService>();

        services.AddSingleton<MediaLinks>();
        services.AddScoped<IMediaService, MediaService>();
        services.AddSingleton<AnswerImageLinks>();
        services.AddScoped<IAnswerImageService, AnswerImageService>();
        services.AddScoped<ELearning.Application.Submissions.SubmissionLoader>();
        services.AddScoped<ELearning.Application.Submissions.SubmissionEmailComposer>();
        services.AddScoped<ELearning.Application.Submissions.ISubmissionFileService, ELearning.Application.Submissions.SubmissionFileService>();
        services.AddScoped<ELearning.Application.Submissions.ISubmissionEmailService, ELearning.Application.Submissions.SubmissionEmailService>();

        // IMeterFactory do host đăng ký (AddMetrics)
        services.AddSingleton<OperationalMetrics>();
        services.AddScoped<IAttemptBacklogQuery, AttemptBacklogQuery>();
        return services;
    }
}
