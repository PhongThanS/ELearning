using System.Net;
using ELearning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Questions;

/// <summary>API chạy kèm job tính bù dữ liệu so trùng như ở production; các factory khác tắt job này.</summary>
public sealed class FingerprintWorkerApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("QuestionSimilarity:WorkerEnabled", "true");
        builder.UseSetting("QuestionSimilarity:BatchSize", "2");
        // Đồng hồ giả không tự chạy, nên không nghỉ giữa các lô
        builder.UseSetting("QuestionSimilarity:BatchPauseMs", "0");
    }
}

public class QuestionFingerprintWorkerTests(FingerprintWorkerApiFactory factory) : IClassFixture<FingerprintWorkerApiFactory>
{
    /// <summary>AC-19: câu có từ trước D-104 được API tự tính bù, không cần ai gọi.</summary>
    [Fact]
    public async Task Worker_fills_in_missing_fingerprints_batch_by_batch()
    {
        var admin = factory.CreateHttpsClient();
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        for (var i = 0; i < 5; i++)
        {
            var (created, _) = await admin.PostJsonAsync<object>("/api/questions", new { content = $"Câu cũ {i}", questionType = "ESSAY" });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        (await db.QuestionFingerprints.ExecuteDeleteAsync()).Should().BeGreaterThanOrEqualTo(5);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await db.Questions.AnyAsync(q => q.Fingerprint == null) && DateTime.UtcNow < deadline)
        {
            factory.Time.Advance(TimeSpan.FromSeconds(60));
            await Task.Delay(100);
        }

        (await db.Questions.CountAsync(q => q.Fingerprint == null)).Should().Be(0);
    }

    /// <summary>Câu mới được dò cặp ở lượt sau của job, không cần ai gọi (D-105).</summary>
    [Fact]
    public async Task Worker_finds_similar_pairs_of_new_questions()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while ((await kit.FindAsync(word)).Count == 0 && DateTime.UtcNow < deadline)
        {
            factory.Time.Advance(TimeSpan.FromSeconds(60));
            await Task.Delay(100);
        }

        (await kit.FindAsync(word)).Should().ContainSingle().Which.Kind.Should().Be("EXACT");
    }
}
