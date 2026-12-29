using ELearning.Application.Attempts;
using ELearning.Application.Common.Options;
using ELearning.Application.Questions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ELearning.Infrastructure.BackgroundJobs;

/// <summary>
/// Tính dữ liệu so trùng cho các câu có từ trước D-104 và tính lại khi quy tắc chuẩn hóa đổi phiên bản, rồi dò cặp câu giống
/// nhau cho câu mới và câu vừa sửa (D-105). Mỗi lô một transaction ngắn nên dừng giữa chừng rồi chạy lại vẫn đủ.
/// </summary>
internal sealed class QuestionFingerprintWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider time,
    IOptions<QuestionSimilarityOptions> options,
    ILogger<QuestionFingerprintWorker> logger) : BackgroundService
{
    /// <summary>
    /// Số câu dò cặp mỗi lượt khi đang có nhiều người thi: một câu tốn cỡ một lần nộp bài, đủ cho câu giáo viên vừa sửa. Đo với
    /// 5 câu thì PostgreSQL một CPU vẫn có lúc bị dồn việc.
    /// </summary>
    private const int BusyPairBatchSize = 1;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.WorkerEnabled)
        {
            return;
        }

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.PollSeconds), time);
            do
            {
                await SweepAsync(settings, "tính dữ liệu so trùng", (_, ct) => RunFingerprintBatchAsync(settings, ct), stoppingToken);
                await SweepAsync(settings, "dò cặp câu giống nhau", (busy, ct) => RunPairBatchAsync(settings, busy, ct), stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Dừng ứng dụng
        }
    }

    private async Task SweepAsync(
        QuestionSimilarityOptions settings, string work, Func<bool, CancellationToken, Task<int>> runBatch, CancellationToken ct)
    {
        var total = 0;
        try
        {
            while (true)
            {
                var busy = await IsExamTimeAsync(settings, ct);
                var started = time.GetTimestamp();
                var processed = await runBatch(busy, ct);
                total += processed;
                if (processed == 0 || busy)
                {
                    break;
                }

                // Nghỉ theo thời gian lô vừa chạy: nghỉ cố định thì PostgreSQL chỉ có một CPU bị job chiếm gần hết, bài thi chậm hẳn
                await Task.Delay(settings.RestAfter(time.GetElapsedTime(started)), time, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Lỗi khi {Work}, sẽ thử lại sau {Seconds} giây", work, settings.PollSeconds);
        }

        if (total > 0)
        {
            logger.LogInformation("Đã {Work} cho {Count} câu hỏi", work, total);
        }
    }

    private async Task<bool> IsExamTimeAsync(QuestionSimilarityOptions settings, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IExamActivityService>().IsBusyAsync(settings.BusyAttemptCount, ct);
    }

    private async Task<int> RunFingerprintBatchAsync(QuestionSimilarityOptions settings, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IQuestionFingerprintService>().BackfillAsync(settings.BatchSize, ct);
    }

    private async Task<int> RunPairBatchAsync(QuestionSimilarityOptions settings, bool busy, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IQuestionPairScanner>()
            .ScanAsync(busy ? BusyPairBatchSize : settings.PairBatchSize, ct);
    }
}
