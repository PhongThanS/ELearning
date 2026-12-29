using ELearning.Application.Attempts;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>Tín hiệu "đang có nhiều người thi" để job nặng nhường CPU (docs/09-van-hanh.md mục 5.11). Dùng database riêng để đếm đúng.</summary>
public class ExamActivityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Counts_running_attempts_but_not_finished_or_abandoned_ones()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        // Đề luyện không tính giờ: bỏ dở thì lượt vẫn "đang làm" cả năm
        var exam = await kit.CreatePublishedExamAsync(kind: "PRACTICE");
        var (first, _, _) = await kit.CreateStudentAsync();
        var (second, _, _) = await kit.CreateStudentAsync();
        var (third, _, _) = await kit.CreateStudentAsync();
        await AttemptTestKit.StartAsync(first, exam.Id);
        await AttemptTestKit.StartAsync(second, exam.Id);
        var finished = await AttemptTestKit.StartAsync(third, exam.Id);
        await third.PostJsonAsync<object>($"/api/student/attempts/{finished.AttemptId}/submit");

        (await IsBusyAsync(2)).Should().BeTrue();
        (await IsBusyAsync(3)).Should().BeFalse();

        factory.Time.Advance(TimeSpan.FromHours(4));
        (await IsBusyAsync(1)).Should().BeFalse();
    }

    private async Task<bool> IsBusyAsync(int attemptCount)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IExamActivityService>().IsBusyAsync(attemptCount, CancellationToken.None);
    }
}
