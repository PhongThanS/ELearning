using ELearning.Application.Submissions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ELearning.Infrastructure.BackgroundJobs;

/// <summary>Tìm các lượt thi vừa nộp và gửi email cho giáo viên chủ nhiệm (D-80); chế độ OFF thì không chạy.</summary>
internal sealed class SubmissionEmailWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider time,
    IOptions<EmailOptions> options,
    ILogger<SubmissionEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var mode = settings.EffectiveMode(out var problem);
        if (problem is not null)
        {
            logger.LogWarning("EMAIL_MODE=SMTP nhưng cấu hình chưa đúng ({Problem}): không gửi email bài nộp", problem);
        }

        if (mode == EmailMode.Off || !settings.WorkerEnabled)
        {
            return;
        }

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, settings.PollSeconds)), time);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var processed = await scope.ServiceProvider.GetRequiredService<ISubmissionEmailService>().RunOnceAsync(stoppingToken);
                    if (processed > 0)
                    {
                        logger.LogInformation("Đã xử lý {Count} email bài nộp", processed);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Không xử lý được lượt email bài nộp");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dừng ứng dụng
        }
    }
}
