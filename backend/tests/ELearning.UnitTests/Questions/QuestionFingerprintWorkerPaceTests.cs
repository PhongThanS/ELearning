using System.Collections.Concurrent;
using ELearning.Application.Attempts;
using ELearning.Application.Common.Options;
using ELearning.Application.Questions;
using ELearning.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace ELearning.UnitTests.Questions;

/// <summary>Job so trùng không được giành CPU của PostgreSQL trong lúc học sinh thi (docs/09-van-hanh.md mục 5.11).</summary>
public class QuestionFingerprintWorkerPaceTests
{
    [Theory]
    [InlineData(2_000, 4, 200, 8_000)]
    [InlineData(10, 4, 200, 200)]
    [InlineData(2_000, 0, 200, 200)]
    public void Rest_grows_with_the_batch_and_never_drops_below_the_minimum(int batchMs, int factor, int minimumMs, int expectedMs)
    {
        var options = new QuestionSimilarityOptions { RestFactor = factor, BatchPauseMs = minimumMs };

        options.RestAfter(TimeSpan.FromMilliseconds(batchMs)).Should().Be(TimeSpan.FromMilliseconds(expectedMs));
    }

    /// <summary>Lỗi đã gặp: lô chạy 2 giây mà chỉ nghỉ 0,2 giây nên PostgreSQL một CPU không còn chỗ cho việc lưu bài.</summary>
    [Fact]
    public async Task A_slow_batch_is_followed_by_a_proportional_rest()
    {
        await using var job = new Job(busy: false);

        await job.StartAsync();
        await WaitForAsync(() => job.Batches.Count == 1);
        job.Time.Advance(TimeSpan.FromSeconds(7.9));
        await Task.Delay(100);
        var beforeRestEnds = job.Batches.Count;
        job.Time.Advance(TimeSpan.FromSeconds(0.2));
        await WaitForAsync(() => job.Batches.Count == 2);

        beforeRestEnds.Should().Be(1);
        job.Batches.Should().Equal(20, 20);
    }

    /// <summary>Đang có nhiều người thi: mỗi phút một câu, để câu vừa sửa vẫn được dò mà bài thi không bị chậm.</summary>
    [Fact]
    public async Task During_exams_only_one_question_is_scanned_per_poll()
    {
        await using var job = new Job(busy: true);

        await job.StartAsync();
        await WaitForAsync(() => job.Batches.Count == 1);
        job.Time.Advance(TimeSpan.FromSeconds(50));
        await Task.Delay(100);
        var beforeNextPoll = job.Batches.Count;
        job.Time.Advance(TimeSpan.FromSeconds(10));
        await WaitForAsync(() => job.Batches.Count == 2);

        beforeNextPoll.Should().Be(1);
        job.Batches.Should().Equal(1, 1);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }
    }

    /// <summary>Job thật, bộ dò giả: luôn còn câu chờ, mỗi lô mất 2 giây.</summary>
    private sealed class Job : IAsyncDisposable
    {
        private readonly ServiceProvider _services;
        private readonly QuestionFingerprintWorker _worker;

        public Job(bool busy)
        {
            var activity = Substitute.For<IExamActivityService>();
            activity.IsBusyAsync(30, Arg.Any<CancellationToken>()).Returns(busy);
            var scanner = Substitute.For<IQuestionPairScanner>();
            scanner.ScanAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call =>
            {
                Time.Advance(TimeSpan.FromSeconds(2));
                Batches.Enqueue(call.Arg<int>());
                return 1;
            });
            _services = new ServiceCollection()
                .AddSingleton(activity)
                .AddSingleton(Substitute.For<IQuestionFingerprintService>())
                .AddSingleton(scanner)
                .BuildServiceProvider();
            _worker = new QuestionFingerprintWorker(
                _services.GetRequiredService<IServiceScopeFactory>(),
                Time,
                Options.Create(new QuestionSimilarityOptions { RestFactor = 4 }),
                NullLogger<QuestionFingerprintWorker>.Instance);
        }

        public FakeTimeProvider Time { get; } = new();

        public ConcurrentQueue<int> Batches { get; } = new();

        public Task StartAsync() => _worker.StartAsync(CancellationToken.None);

        public async ValueTask DisposeAsync()
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
            await _services.DisposeAsync();
        }
    }
}
