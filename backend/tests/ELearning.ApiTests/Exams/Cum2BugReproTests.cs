using System.Net;
using System.Text.Json;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ELearning.ApiTests.Exams;

/// <summary>Test tái hiện lỗi cụm 2 do TESTER-2 viết: HỎNG khi lỗi còn, đạt khi đã sửa. Xem 03-kiem-thu-cum2.md mục 6.</summary>
public class Cum2BugReproTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>BUG-B01: học viên nộp đúng lúc quản trị sửa đáp án thì giữ điểm theo đáp án cũ, không được chấm lại.</summary>
    [Fact]
    public async Task Bug_B01_submit_in_flight_during_key_correction_keeps_the_old_score()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!.Questions.Single(q => q.Order == 1);
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await AttemptTestKit.SaveAsync(student, attempt, [AttemptTestKit.Merge(new { selectedOptions = new[] { "A" } }, attempt.Questions.Single(q => q.Order == 1).Id, 1)]);

        // Giữ lần nộp ở đúng khoảng giữa "đã chấm theo đáp án cũ" và "đã lưu kết quả"
        Task<(HttpResponseMessage Response, Envelope<object> Body)> submit, correct;
        await using (var connection = await OpenAsync())
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await using (var command = new NpgsqlCommand("LOCK TABLE \"ExamResults\" IN SHARE MODE", connection, transaction))
            {
                await command.ExecuteNonQueryAsync();
            }

            submit = student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
            await Task.Delay(1500);
            correct = kit.Admin.PostJsonAsync<object>($"{url}/questions/{question.Id}/answer-key", new { correctOptionCodes = new[] { "A" }, reason = "Đáp án gốc bị sai" });
            // Bản đã sửa có thể chờ lần nộp xong nên không bắt buộc phải xong ở đây
            try
            {
                await correct.WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (TimeoutException)
            {
                // Đang chờ khóa: đúng ý của bản đã sửa
            }

            await transaction.RollbackAsync();
        }

        (await submit).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await correct).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await student.GetJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/result")).Body.Data!.TotalScore
            .Should().Be(question.Score, "đáp án đúng nay là A, học viên chọn A");
    }

    /// <summary>BUG-B02: nhiều người cùng hủy một câu thì mỗi người đều được ghi là đã hủy và chấm lại.</summary>
    [Fact]
    public async Task Bug_B02_concurrent_voids_are_recorded_more_than_once()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!.Questions.Single(q => q.Order == 1);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(i =>
            kit.Admin.PostJsonAsync<object>($"{url}/questions/{question.Id}/void", new { reason = $"Người {i}" })));

        responses.Should().NotContain(r => (int)r.Response.StatusCode >= 500);
        (await kit.Admin.GetJsonAsync<List<CorrectionRow>>($"/api/exams/{exam.Id}/answer-key-corrections")).Body.Data!
            .Should().HaveCount(1, "một câu chỉ hủy một lần");
    }

    /// <summary>BUG-B03: phần tử null trong danh sách câu / phương án gây lỗi 500.</summary>
    [Theory]
    [InlineData("""{"questions":[null]}""")]
    [InlineData("""{"questions":[{"examQuestionId":"QID","content":"Mới","options":[null]}]}""")]
    public async Task Bug_B03_null_items_in_content_revisions_return_500(string body)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!.Questions[0];

        var (response, _) = await kit.Admin.PostJsonAsync<object>(
            $"{url}/content-revisions", JsonSerializer.Deserialize<JsonElement>(body.Replace("QID", question.Id.ToString(), StringComparison.Ordinal)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var connection = new NpgsqlConnection(scope.ServiceProvider.GetRequiredService<ELearningDbContext>().Database.GetConnectionString());
        await connection.OpenAsync();
        return connection;
    }
}
