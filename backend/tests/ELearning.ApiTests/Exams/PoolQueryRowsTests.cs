using System.Net;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Infrastructure;

namespace ELearning.ApiTests.Exams;

/// <summary>
/// CS-102: nạp đề bốc ngẫu nhiên không được nhân số câu × số phương án × số quy tắc. Đo bằng số dòng của truy vấn lớn nhất,
/// không đo thời gian.
/// </summary>
public class PoolQueryRowsTests(ProbedApiFactory factory) : IClassFixture<ProbedApiFactory>
{
    private const int Rules = 6;
    private const int QuestionsPerRule = 10;

    /// <summary>Truy vấn lớn nhất trả mỗi phương án một dòng (mỗi câu của file có 2 phương án).</summary>
    private const int OptionRows = Rules * QuestionsPerRule * 2;

    [Fact]
    public async Task Opening_autosaving_and_starting_a_pool_exam_read_each_option_once()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var (exam, url) = await CreatePoolDraftAsync(kit);

        factory.Rows.Reset();
        var opened = (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!;
        opened.Questions.Should().HaveCount(Rules * QuestionsPerRule);
        opened.Questions.Should().OnlyContain(q => q.Options.Count == 2);
        factory.Rows.Max.Should().Be(OptionRows, "mở phiên bản đề; bằng đúng nghĩa là đầu dò có đếm truy vấn phương án");

        factory.Rows.Reset();
        var (saved, savedBody) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            durationMinutes = 45,
            passPercentage = 50,
            scoreVisibility = "IMMEDIATE",
            reviewPolicy = "NEVER",
            rowVersion = opened.RowVersion,
        });
        saved.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(savedBody));
        factory.Rows.Max.Should().BeLessThanOrEqualTo(OptionRows, "tự lưu cấu hình đề");

        await kit.PublishAsync(url);
        var (student, _, _) = await kit.Attempts.CreateStudentAsync();
        factory.Rows.Reset();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        attempt.Questions.Should().HaveCount(Rules);
        attempt.Questions.Should().OnlyContain(q => q.Options.Count == 2);
        factory.Rows.Max.Should().BeLessThanOrEqualTo(OptionRows, "bắt đầu thi");
    }

    [Fact]
    public async Task Cloning_and_deleting_a_pool_exam_read_each_option_once()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var (exam, _) = await CreatePoolDraftAsync(kit);
        var students = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            students.Add((await kit.Attempts.CreateStudentAsync()).UserId);
        }

        (await kit.Admin.SendJsonAsync<object>(
                HttpMethod.Put, $"/api/exams/{exam.Id}/assignments", new { userIds = students, accessMode = "ASSIGNED" }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);

        factory.Rows.Reset();
        var (cloned, clone) = await kit.Admin.PostJsonAsync<ExamDetail>($"/api/exams/{exam.Id}/clone", new { });
        cloned.IsSuccessStatusCode.Should().BeTrue(ExamFileKit.Codes(clone));
        factory.Rows.Max.Should().BeLessThanOrEqualTo(OptionRows, "nhân bản đề");
        var copy = await kit.VersionAsync($"/api/exams/{clone.Data!.Id}/versions/{clone.Data.DraftVersionId}");
        copy.PoolRules.Should().HaveCount(Rules);
        copy.Questions.Should().HaveCount(Rules * QuestionsPerRule);

        factory.Rows.Reset();
        var (deleted, deletedBody) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}");
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent, ExamFileKit.Codes(deletedBody));
        factory.Rows.Max.Should().BeLessThanOrEqualTo(OptionRows, "xóa đề, kể cả khi gán cho nhiều người");
    }

    private static async Task<(ExamDetail Exam, string Url)> CreatePoolDraftAsync(ExamFileKit kit)
    {
        var (exam, url) = await kit.CreateDraftAsync();
        for (var i = 0; i < Rules; i++)
        {
            var file = await kit.ImportAsync(ExamFileKit.SingleChoice(QuestionsPerRule, "0.2"));
            var (response, body) = await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, drawCount = 1, scorePerQuestion = 1 });
            response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(body));
        }

        return (exam, url);
    }
}
