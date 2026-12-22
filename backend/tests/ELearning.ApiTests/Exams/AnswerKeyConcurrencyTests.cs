using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Exams;

/// <summary>Sửa đáp án / hủy câu chạy chen với nộp bài (D-11, D-21) và chuỗi có ký tự NUL.</summary>
public class AnswerKeyConcurrencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>Nhiều học viên nộp cùng lúc với nhiều lần sửa đáp án: không treo, mọi bài đều theo đáp án cuối cùng.</summary>
    [Fact]
    public async Task Submissions_racing_with_corrections_all_end_on_the_final_key()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!.Questions.Single(q => q.Order == 1);
        var students = new List<(HttpClient Client, AttemptView Attempt)>();
        for (var i = 0; i < 8; i++)
        {
            var (client, _, _) = await kit.CreateStudentAsync();
            var attempt = await AttemptTestKit.StartAsync(client, exam.Id);
            await AttemptTestKit.SaveAsync(client, attempt, [AttemptTestKit.Merge(new { selectedOptions = new[] { "A" } }, attempt.Questions.Single(q => q.Order == 1).Id, 1)]);
            students.Add((client, attempt));
        }

        var submits = students.Select(s => s.Client.PostJsonAsync<object>($"/api/student/attempts/{s.Attempt.AttemptId}/submit")).ToList();
        var corrections = new[] { "A", "B", "A" };
        foreach (var code in corrections)
        {
            var (response, _) = await kit.Admin.PostJsonAsync<object>(
                $"{url}/questions/{question.Id}/answer-key", new { correctOptionCodes = new[] { code }, reason = $"Đổi thành {code}" });
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await Task.WhenAll(submits)).Should().OnlyContain(r => r.Response.StatusCode == HttpStatusCode.OK);
        foreach (var (client, attempt) in students)
        {
            (await client.GetJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/result")).Body.Data!.TotalScore
                .Should().Be(question.Score);
        }
    }

    [Fact]
    public async Task Second_void_of_the_same_question_is_rejected()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!.Questions.Single(q => q.Order == 1);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
            kit.Admin.PostJsonAsync<object>($"{url}/questions/{question.Id}/void", new { reason = $"Lần {i}" })));

        responses.Count(r => r.Response.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Where(r => r.Response.StatusCode != HttpStatusCode.OK).Should()
            .OnlyContain(r => r.Response.StatusCode == HttpStatusCode.UnprocessableEntity && r.Body.Errors[0].Code == "INVALID_STATE_TRANSITION");
    }

    /// <summary>BUG-B06: PostgreSQL không lưu được ký tự NUL; trước đây trả 500.</summary>
    [Fact]
    public async Task Nul_character_is_a_validation_error()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (_, studentId, _) = await kit.CreateStudentAsync();
        var assigned = (await kit.Admin.PostJsonAsync<AssignmentsView>($"/api/exams/{exam.Id}/assignments/users/{studentId}")).Body.Data!;
        var row = assigned.Users.Single(u => u.Id == studentId);
        var version = (await kit.Admin.GetJsonAsync<VersionDetail>($"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}")).Body.Data!;

        var (note, noteBody) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Patch, $"/api/exams/{exam.Id}/assignments/users/{studentId}", new { note = "làm\0bù", rowVersion = row.RowVersion });
        note.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        noteBody.Errors.Should().ContainSingle().Which.Code.Should().Be("VALIDATION_FAILED");

        var (voided, _) = await kit.Admin.PostJsonAsync<object>(
            $"/api/exams/{exam.Id}/versions/{version.Id}/questions/{version.Questions[0].Id}/void", new { reason = "sai\0đề" });
        voided.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var (search, _) = await kit.Admin.GetJsonAsync<object>("/api/exams?keyword=a%00b");
        search.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
