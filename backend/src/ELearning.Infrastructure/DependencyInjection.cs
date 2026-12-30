using ELearning.Application.Admin;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Media;
using ELearning.Application.Questions;
using ELearning.Application.Users;
using ELearning.Application.Videos;
using ELearning.Infrastructure.AnswerImages;
using ELearning.Infrastructure.BackgroundJobs;
using ELearning.Infrastructure.Excel;
using ELearning.Infrastructure.Media;
using ELearning.Infrastructure.Persistence;
using ELearning.Infrastructure.Persistence.Seed;
using ELearning.Infrastructure.Queries;
using ELearning.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "DefaultConnection";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddMemoryCache();

        // Đọc connection string khi resolve (không phải lúc đăng ký) để test có thể ghi đè cấu hình.
        services.AddDbContext<ELearningDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Thiếu ConnectionStrings:{ConnectionStringName}. Cấu hình bằng user-secrets hoặc biến môi trường.");
            }

            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.EnableRetryOnFailure(maxRetryCount: 3);
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory");
            });
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<ELearningDbContext>());
        services.AddScoped<ICodeGenerator, CodeGenerator>();
        services.AddScoped<IAttemptLock, AttemptLock>();
        services.AddScoped<IReportQuery, ReportQuery>();
        services.AddSingleton<IResultExporter, ResultExporter>();
        services.AddSingleton<ELearning.Application.Attendance.IAttendanceExporter, AttendanceExporter>();
        services.AddSingleton<ELearning.Application.Classes.IClassScoreExporter, ClassScoreExporter>();
        services.AddSingleton<ELearning.Application.Attendance.IHomeworkReportExporter, HomeworkReportExporter>();
        services.AddSingleton<ELearning.Application.Payroll.IPayrollExporter, PayrollExporter>();
        services.AddSingleton<ELearning.Application.Accounting.IAccountingExporter, AccountingExporter>();
        services.AddSingleton<IQuestionImportWorkbook, QuestionImportWorkbook>();
        services.AddSingleton<IUserImportWorkbook, UserImportWorkbook>();
        services.AddSingleton<IVideoImportWorkbook, VideoImportWorkbook>();
        services.AddSingleton<IMediaStore, FileSystemMediaStore>();
        services.AddSingleton<ELearning.Application.AnswerImages.IAnswerImageStore, FileSystemAnswerImageStore>();
        services.AddHttpClient<IYoutubeMetadataClient, ELearning.Infrastructure.Videos.YoutubeOEmbedClient>(client =>
        {
            client.BaseAddress = new Uri(ELearning.Infrastructure.Videos.YoutubeOEmbedClient.BaseAddress);
            client.Timeout = TimeSpan.FromSeconds(5);
        });
        services.AddHttpClient<ELearning.Application.LiveRooms.IZoomCredentialChecker, ELearning.Infrastructure.Zoom.ZoomCredentialChecker>(client =>
        {
            client.BaseAddress = new Uri(ELearning.Infrastructure.Zoom.ZoomCredentialChecker.BaseAddress);
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHttpClient(ELearning.Infrastructure.Zalo.ZaloTokenProvider.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<ELearning.Infrastructure.Zalo.ZaloTokenProvider>();
        services.AddScoped<ELearning.Infrastructure.Zalo.ZnsZaloSender>();
        services.AddScoped<ELearning.Infrastructure.Zalo.LogZaloSender>();
        services.AddScoped<ELearning.Application.Zalo.IZaloSender>(sp =>
        {
            var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<ELearning.Application.Zalo.ZaloOptions>>().Value;
            return options.IsZns
                ? sp.GetRequiredService<ELearning.Infrastructure.Zalo.ZnsZaloSender>()
                : options.IsEnabled
                    ? sp.GetRequiredService<ELearning.Infrastructure.Zalo.LogZaloSender>()
                    : new ELearning.Infrastructure.Zalo.DisabledZaloSender();
        });
        services.AddScoped<ELearning.Application.Submissions.IEmailSender, ELearning.Infrastructure.Email.SmtpEmailSender>();
        services.AddHostedService<ZaloSendWorker>();
        services.AddHostedService<SubmissionEmailWorker>();
        services.AddHostedService<AttemptExpirationWorker>();
        services.AddHostedService<MonitoringSnapshotWorker>();
        services.AddHostedService<LockedUserCleanupWorker>();
        services.AddHostedService<QuestionFingerprintWorker>();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IPayrollUnlockTokenService, PayrollUnlockTokenService>();
        services.AddScoped<IUserAccessService, UserAccessService>();
        services.AddScoped<IRegistrationSettingService, ELearning.Infrastructure.Services.RegistrationSettingService>();

        services.AddOptions<SeedOptions>().BindConfiguration(SeedOptions.SectionName);
        services.AddScoped<DatabaseSeeder>();
        return services;
    }
}
