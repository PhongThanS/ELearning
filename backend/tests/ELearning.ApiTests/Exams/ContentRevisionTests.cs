using System.Net;
using ELearning.ApiTests.Attempts;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Exams;

/// <summary>Sửa chữ của phiên bản đang dùng bằng bản nháp mới (D-79; AC-205, 224, 226).</summary>
[Collection(ApiCollection.Name)]
public class ContentRevisionTests(ApiFactory factory)
{
    [Fact]
    public async Task Revision_creates_a_draft_and_leaves_the_published_version_untouched()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (submitted, _, _) = await kit.CreateStudentAsync();
        var (running, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(submitted, exam.Id);
        await submitted.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        await AttemptTestKit.StartAsync(running, exam.Id);
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var (_, before) = await kit.Admin.GetJsonAsync<VersionDetail>(url);
        var (_, resultBefore) = await submitted.GetJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/result");
        var questions = before.Data!.Questions.OrderBy(q => q.Order).ToList();

        // Câu 1 đổi đề và phương án C, câu 3 (Đúng / Sai kiểu cũ) đổi đề, câu 4 gửi lại y nguyên
        var (response, draft) = await kit.Admin.PostJsonAsync<VersionDetail>($"{url}/content-revisions", new
        {
            questions = new object[]
            {
                new { examQuestionId = questions[0].Id, content = "Chọn B (đã sửa)", options = new[] { new { optionCode = "c", content = "C mới" } } },
                new { examQuestionId = questions[2].Id, content = "Đúng hay sai? (đã sửa)" },
                new { examQuestionId = questions[3].Id, content = questions[3].Content },
            },
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", draft.Errors.Select(e => e.Message)));
        (draft.Data!.Status, draft.Data.VersionNumber).Should().Be(("DRAFT", 2));
        var revised = draft.Data.Questions.OrderBy(q => q.Order).ToList();
        revised.Select(q => q.Content).Should().Equal(
            "Chọn B (đã sửa)", questions[1].Content, "Đúng hay sai? (đã sửa)", questions[3].Content, questions[4].Content);
        revised[0].Options.OrderBy(o => o.DisplayOrder).Select(o => (o.OptionCode, o.Content, o.IsCorrect))
            .Should().Equal(("A", "A", false), ("B", "B", true), ("C", "C mới", false));
        revised[2].Options.Should().BeEquivalentTo(questions[2].Options);
        revised.Select(q => q.Score).Should().Equal(questions.Select(q => q.Score));

        // Phiên bản đang dùng, bài đã nộp và lượt đang làm giữ chữ cũ
        var (_, after) = await kit.Admin.GetJsonAsync<VersionDetail>(url);
        after.Data.Should().BeEquivalentTo(before.Data);
        var (_, resultAfter) = await submitted.GetJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/result");
        resultAfter.Data.Should().BeEquivalentTo(resultBefore.Data);
        (await AttemptTestKit.StartAsync(running, exam.Id, HttpStatusCode.OK)).Questions.Select(q => q.Content).Should().Contain("Chọn B");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var audits = await db.AuditLogs.AsNoTracking().Where(a => a.Action == "EXAM_VERSION_CREATED").Select(a => a.NewValue!).ToListAsync();
        audits.Should().ContainSingle(v => v.Contains(questions[0].Id.ToString())).Which
            .Should().Contain(questions[2].Id.ToString()).And.NotContain(questions[3].Id.ToString(), "câu không đổi chữ không ghi");

        // Đã có bản nháp thì không ghi đè
        var (conflict, conflictBody) = await ReviseAsync(kit.Admin, url, questions[1].Id, "Lần hai");
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        conflictBody.Errors.Single().Code.Should().Be("DRAFT_VERSION_EXISTS");
    }

    [Fact]
    public async Task Draft_takes_the_answer_key_corrected_just_before()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await QuestionsAsync(kit, url))[0];

        await kit.Admin.PostJsonAsync<object>($"{url}/questions/{question.Id}/answer-key", new { correctOptionCodes = new[] { "A" }, reason = "Sai đáp án" });
        var (_, draft) = await ReviseAsync(kit.Admin, url, question.Id, "Chọn A");

        var revised = draft.Data!.Questions.Single(q => q.Order == question.Order);
        revised.Content.Should().Be("Chọn A");
        revised.Options.Single(o => o.IsCorrect).OptionCode.Should().Be("A");
    }

    [Fact]
    public async Task Invalid_text_is_rejected_without_creating_a_draft()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var other = await kit.CreatePublishedExamAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var questions = await QuestionsAsync(kit, url);
        var foreign = (await QuestionsAsync(kit, $"/api/exams/{other.Id}/versions/{other.PublishedVersionId}"))[0];
        var first = questions[0];
        object[][] invalid =
        [
            [],
            [Item(first.Id, first.Content)],
            [Item(first.Id, "   ")],
            [Item(first.Id, null)],
            [Item(first.Id, new string('a', 10_001))],
            [Item(first.Id, "Mới", ("Z", "x"))],
            [Item(first.Id, "Mới", ("A", " "))],
            [Item(first.Id, "Mới", ("A", "x"), ("a", "y"))],
            [Item(first.Id, "Mới"), Item(first.Id, "Mới hơn")],
            [Item(foreign.Id, "Câu của đề khác")],
            [Item(questions[2].Id, "Mới", ("TRUE", "Có"))],
        ];

        foreach (var items in invalid)
        {
            var (response, body) = await kit.Admin.PostJsonAsync<object>($"{url}/content-revisions", new { questions = items });
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            body.Errors.Should().OnlyContain(e => e.Code == "VALIDATION_FAILED" && e.Field!.StartsWith("questions"));
        }

        (await kit.Admin.GetJsonAsync<ExamDetail>($"/api/exams/{exam.Id}")).Body.Data!.DraftVersionId.Should().BeNull();
    }

    [Fact]
    public async Task Only_the_current_version_with_a_fixed_layout_can_be_revised()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await QuestionsAsync(kit, url))[0];

        var (forbidden, _) = await ReviseAsync(student, url, question.Id, "Học viên sửa");
        var (missing, _) = await ReviseAsync(kit.Admin, $"/api/exams/{exam.Id}/versions/{Guid.NewGuid()}", question.Id, "Không có");
        await SetShuffleAsync(exam.PublishedVersionId!.Value, true);
        var (shuffled, shuffledBody) = await ReviseAsync(kit.Admin, url, question.Id, "Có xáo đáp án");
        await SetShuffleAsync(exam.PublishedVersionId.Value, false);
        var (_, draft) = await ReviseAsync(kit.Admin, url, question.Id, "Bản 2");
        var draftUrl = $"/api/exams/{exam.Id}/versions/{draft.Data!.Id}";
        var (onDraft, onDraftBody) = await ReviseAsync(kit.Admin, draftUrl, draft.Data.Questions[0].Id, "Sửa nháp");
        (await kit.Admin.PostJsonAsync<object>($"{draftUrl}/publish")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var (archived, archivedBody) = await ReviseAsync(kit.Admin, url, question.Id, "Bản cũ");

        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        shuffled.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        shuffledBody.Errors.Single().Code.Should().Be("VALIDATION_FAILED");
        onDraftBody.Errors.Single().Code.Should().Be("INVALID_STATE_TRANSITION");
        archivedBody.Errors.Single().Code.Should().Be("INVALID_STATE_TRANSITION");
        archived.StatusCode.Should().Be(onDraft.StatusCode).And.Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Concurrent_revisions_create_one_draft()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await QuestionsAsync(kit, url))[0];

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => ReviseAsync(kit.Admin, url, question.Id, $"Bản {i}")));

        responses.Count(r => r.Response.StatusCode == HttpStatusCode.Created).Should().Be(1);
        responses.Where(r => r.Response.StatusCode != HttpStatusCode.Created).Should()
            .OnlyContain(r => r.Response.StatusCode == HttpStatusCode.Conflict && r.Body.Errors.Single().Code == "DRAFT_VERSION_EXISTS");
    }

    private static object Item(Guid examQuestionId, string? content, params (string Code, string Content)[] options) =>
        new { examQuestionId, content, options = options.Select(o => new { optionCode = o.Code, content = o.Content }).ToList() };

    private static Task<(HttpResponseMessage Response, Envelope<VersionDetail> Body)> ReviseAsync(
        HttpClient client, string versionUrl, Guid questionId, string content) =>
        client.PostJsonAsync<VersionDetail>($"{versionUrl}/content-revisions", new { questions = new[] { Item(questionId, content) } });

    private static async Task<List<VersionQuestion>> QuestionsAsync(AttemptTestKit kit, string versionUrl) =>
        [.. (await kit.Admin.GetJsonAsync<VersionDetail>(versionUrl)).Body.Data!.Questions.OrderBy(q => q.Order)];

    private async Task SetShuffleAsync(Guid versionId, bool shuffle)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        await db.ExamVersions.Where(v => v.Id == versionId).ExecuteUpdateAsync(s => s.SetProperty(v => v.ShuffleOptions, shuffle));
    }
}
