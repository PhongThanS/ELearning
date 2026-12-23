using System.Net;
using ELearning.ApiTests.Attempts;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Exams;

/// <summary>Điểm thuộc về đề, ngân hàng câu hỏi không có điểm (D-82, docs/02-nghiep-vu.md mục 4.8).</summary>
[Collection(ApiCollection.Name)]
public class ExamScoringTests(ApiFactory factory)
{
    /// <summary>AC-12: đề 50 câu, mỗi câu 0,2 từng bị chặn vì hệ thống chỉ nhận bội số của 0,25.</summary>
    [Fact]
    public async Task Fifty_questions_of_a_fifth_point_total_ten_and_forty_five_correct_score_nine()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(50, "0.2"));
        file.TotalScore.Should().Be(10m);
        var (exam, url) = await kit.CreateDraftAsync();

        var version = await kit.AddItemsAsync(url, file);
        version.Questions.Should().OnlyContain(q => q.Score == 0.2m);
        (version.MaxScore, version.MissingScoreCount).Should().Be((10m, 0));
        await kit.PublishAsync(url);

        var (student, _, _) = await kit.Attempts.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var answers = attempt.Questions.Select((q, i) =>
            AttemptTestKit.Merge(new { selectedOptions = new[] { q.Options.Single(o => o.Content == (i < 45 ? "Đúng" : "Sai")).Code } }, q.Id, 1));
        await AttemptTestKit.SaveAsync(student, attempt, answers);
        var (_, result) = await student.PostJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/submit");
        (result.Data!.TotalScore, result.Data.MaxScore).Should().Be((9m, 10m));
    }

    /// <summary>AC-13: từng câu giữ đúng điểm và thứ tự ghi trong file.</summary>
    [Fact]
    public async Task Each_question_keeps_the_score_written_in_the_file()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var quarter = await kit.ImportAsync(ExamFileKit.SingleChoice(40, "0.25"));
        var mixed = await kit.ImportAsync(ExamFileKit.SingleChoice(["0.2", "0,5", "0.2", "1"]));
        var (_, quarterUrl) = await kit.CreateDraftAsync();
        var (_, mixedUrl) = await kit.CreateDraftAsync();

        (await kit.AddItemsAsync(quarterUrl, quarter)).MaxScore.Should().Be(10m);
        var version = await kit.AddItemsAsync(mixedUrl, mixed);

        version.Questions.OrderBy(q => q.Order).Select(q => (q.SourceQuestionId!.Value, q.Score))
            .Should().Equal(mixed.Ids.Zip([0.2m, 0.5m, 0.2m, 1m]));
    }

    /// <summary>AC-14, AC-18: thiếu điểm vẫn nhập được, chỉ chặn lúc phát hành và chỉ báo một lỗi.</summary>
    [Fact]
    public async Task Missing_scores_block_publishing_with_a_single_issue_until_they_are_set()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(12, score: null));
        file.Questions.Should().OnlyContain(q => q.Score == null && q.Issues.Count == 0);
        var (_, url) = await kit.CreateDraftAsync();

        var version = await kit.AddItemsAsync(url, file);
        var (_, validation) = await kit.Admin.PostJsonAsync<PublishValidation>($"{url}/validate");
        var (publish, publishBody) = await kit.Admin.PostJsonAsync<object>($"{url}/publish");

        version.MissingScoreCount.Should().Be(12);
        version.Questions.Should().OnlyContain(q => q.Score == 0m);
        var issue = validation.Data!.Issues.Should().ContainSingle().Subject;
        (issue.Code, issue.Field).Should().Be(("SCORE_MISSING", "questions"));
        issue.Message.Should().Contain("12 câu").And.Contain("1, 2, 3, 4, 5, 6, 7, 8, 9, 10…").And.NotContain("11");
        publish.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        publishBody.Errors.Select(e => e.Code).Should().Contain("SCORE_MISSING");

        var (set, setBody) = await PutScoresAsync(kit, url, new { questions = version.Questions.ConvertAll(q => new { examQuestionId = q.Id, score = 0.2 }) });
        set.StatusCode.Should().Be(HttpStatusCode.OK);
        (setBody.Data!.MissingScoreCount, setBody.Data.MaxScore).Should().Be((0, 2.4m));
        await kit.PublishAsync(url);
    }

    /// <summary>AC-18: cả hai dạng thêm câu, và hai dạng không trộn được.</summary>
    [Fact]
    public async Task Adding_from_the_bank_takes_the_group_score_or_leaves_it_empty()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(6, "0.5"));
        var (_, url) = await kit.CreateDraftAsync();
        var questions = $"{url}/questions";

        await kit.Admin.PostJsonAsync<object>(questions, new { questionIds = file.Ids.Take(2) });
        await kit.Admin.PostJsonAsync<object>(questions, new { questionIds = file.Ids.Skip(2).Take(2), score = 0.2 });
        var version = await kit.VersionAsync(url);
        version.Questions.OrderBy(q => q.Order).Select(q => q.Score).Should().Equal([0m, 0m, 0.2m, 0.2m], "điểm 0,5 trong file không theo câu vào kho");
        version.MissingScoreCount.Should().Be(2);

        var item = new ScoredQuestionItem(file.Ids[4], 0.2m);
        (object Body, string Error)[] invalid =
        [
            (new { }, "QUESTION_IDS_REQUIRED"),
            (new { items = Array.Empty<object>() }, "QUESTION_IDS_REQUIRED"),
            (new { questionIds = new[] { file.Ids[5] }, items = new[] { item } }, "VALIDATION_FAILED"),
            (new { items = new[] { item }, score = 0.2 }, "VALIDATION_FAILED"),
            (new { items = new[] { item, item } }, "VALIDATION_FAILED"),
            (new { items = new ScoredQuestionItem?[] { null } }, "VALIDATION_FAILED"),
        ];
        foreach (var (body, error) in invalid)
        {
            var (response, envelope) = await kit.Admin.PostJsonAsync<object>(questions, body);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            envelope.Errors.Select(e => e.Code).Should().Equal(error);
        }

        (await kit.VersionAsync(url)).Questions.Should().HaveCount(4);
    }

    [Theory]
    [InlineData(0.01, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(0.005, false)]
    [InlineData(100.01, false)]
    public async Task Every_entry_point_accepts_the_same_scores(double value, bool accepted)
    {
        // AC-21
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(5, "0.2"));
        var (_, url) = await kit.CreateDraftAsync();
        var (_, added) = await kit.Admin.PostJsonAsync<ScoredVersion>($"{url}/questions", new { questionIds = file.Ids.Take(1), score = 1 });
        var fixedId = added.Data!.Questions.Single().Id;
        var expected = accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest;

        async Task CheckAsync(HttpMethod method, string path, object body, string? field, HttpStatusCode? rejected = null)
        {
            var (response, envelope) = await kit.Admin.SendJsonAsync<object>(method, $"{url}/{path}", body);
            response.StatusCode.Should().Be(accepted ? HttpStatusCode.OK : rejected ?? expected, $"{path}: {ExamFileKit.Codes(envelope)}");
            if (!accepted && field is not null)
            {
                envelope.Errors.Should().ContainSingle(e => e.Code == "SCORE_INVALID" && e.Field == field);
            }
        }

        await CheckAsync(HttpMethod.Post, "questions", new { questionIds = new[] { file.Ids[1] }, score = value }, "score");
        await CheckAsync(HttpMethod.Post, "questions", new { items = new[] { new { questionId = file.Ids[2], score = value } } }, "items[0].score");
        await CheckAsync(HttpMethod.Put, "scores", new { questions = new[] { new { examQuestionId = fixedId, score = value } } }, "questions[0].score");
        await CheckAsync(HttpMethod.Patch, $"questions/{fixedId}", new { score = value }, null, HttpStatusCode.UnprocessableEntity);
        await CheckAsync(HttpMethod.Post, "pool-rules",
            new { questionSetId = file.QuestionSetId, drawCount = 1, scorePerQuestion = value }, null, HttpStatusCode.UnprocessableEntity);

        var (_, matrixUrl) = await kit.CreateDraftAsync();
        var (matrix, matrixBody) = await kit.Admin.PostJsonAsync<object>(
            $"{matrixUrl}/matrix-draw", new { level1Count = 1, scorePerQuestion = value, mode = "POOL" });
        (matrixBody.Errors.Any(e => e.Code == "SCORE_INVALID") || !matrix.IsSuccessStatusCode && !accepted).Should().Be(!accepted);
    }

    /// <summary>AC-20.</summary>
    [Fact]
    public async Task Scores_are_saved_all_or_nothing_and_pool_candidates_follow_their_rule()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(6, "0.2"));
        var (exam, url) = await kit.CreateDraftAsync();
        await kit.Admin.PostJsonAsync<object>($"{url}/questions", new { questionIds = file.Ids.Take(2), score = 1 });
        var (_, withRule) = await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, drawCount = 3, scorePerQuestion = 1 });
        var ids = withRule.Data!.Questions.OrderBy(q => q.Order).Select(q => q.Id).ToList();
        var poolRuleId = withRule.Data.PoolRules.Single().Id;
        withRule.Data.PoolRules[0].CandidateCount.Should().Be(4, "câu cố định không vào pool");
        var candidateId = await QueryAsync(db => db.ExamQuestions.Where(q => q.PoolRuleId == poolRuleId).Select(q => q.Id).FirstAsync());

        (object Body, string Code)[] invalid =
        [
            (new { questions = new[] { new { examQuestionId = ids[0], score = 0.5 }, new { examQuestionId = ids[1], score = 0.125 } } }, "SCORE_INVALID"),
            (new { questions = new[] { new { examQuestionId = ids[0], score = (double?)null } } }, "SCORE_INVALID"),
            (new { questions = new[] { new { examQuestionId = ids[0], score = 0.5 } }, poolRules = new[] { new { poolRuleId, scorePerQuestion = 0 } } }, "SCORE_INVALID"),
            (new { }, "VALIDATION_FAILED"),
            (new { questions = new[] { new { examQuestionId = ids[0], score = 0.5 }, new { examQuestionId = ids[0], score = 0.6 } } }, "VALIDATION_FAILED"),
            (new { questions = new[] { new { examQuestionId = ids[0], score = 0.5 }, new { examQuestionId = Guid.NewGuid(), score = 0.5 } } }, "VALIDATION_FAILED"),
            (new { questions = new[] { new { examQuestionId = candidateId, score = 0.5 } } }, "VALIDATION_FAILED"),
            (new { questions = new[] { new { examQuestionId = ids[0], score = 0.5 } }, poolRules = new[] { new { poolRuleId = Guid.NewGuid(), scorePerQuestion = 1 } } }, "VALIDATION_FAILED"),
        ];
        foreach (var (body, code) in invalid)
        {
            var (response, envelope) = await PutScoresAsync(kit, url, body);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            envelope.Errors.Select(e => e.Code).Should().Equal(code);
        }

        (await kit.VersionAsync(url)).Questions.Should().OnlyContain(q => q.Score == 1m, "có một điểm sai thì không câu nào đổi");

        var (saved, savedBody) = await PutScoresAsync(kit, url, new
        {
            questions = new[] { new { examQuestionId = ids[0], score = 0.34 } },
            poolRules = new[] { new { poolRuleId, scorePerQuestion = 0.33 } },
        });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        savedBody.Data!.MaxScore.Should().Be(0.34m + 1m + (3 * 0.33m));
        (await QueryAsync(db => db.ExamQuestions.Where(q => q.PoolRuleId == poolRuleId).Select(q => q.Score).ToListAsync()))
            .Should().HaveCount(4).And.OnlyContain(s => s == 0.33m);
        (await QueryAsync(db => db.AuditLogs.CountAsync(l => l.Action == "EXAM_UPDATED" && l.EntityId == savedBody.Data.Id))).Should().BePositive();

        (await PutScoresAsync(kit, $"/api/exams/{exam.Id}/versions/{Guid.NewGuid()}", new { questions = new[] { new { examQuestionId = ids[0], score = 1 } } }))
            .Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await kit.PublishAsync(url);
        var (published, publishedBody) = await PutScoresAsync(kit, url, new { questions = new[] { new { examQuestionId = ids[0], score = 1 } } });
        published.StatusCode.Should().Be(HttpStatusCode.Conflict);
        publishedBody.Errors.Single().Code.Should().Be("VERSION_IMMUTABLE");
        var (student, _, _) = await kit.Attempts.CreateStudentAsync();
        (await PutScoresAsync(new ExamFileKit(new AttemptTestKit(factory, student)), url, new { })).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>AC-20: hai người cân đối cùng lúc thì đề giữ trọn một bộ điểm, người kia nhận 409 (hoặc ghi đè trọn bộ).</summary>
    [Fact]
    public async Task Concurrent_score_changes_never_mix()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(20, "0.2"));
        var (_, url) = await kit.CreateDraftAsync();
        var ids = (await kit.AddItemsAsync(url, file)).Questions.ConvertAll(q => q.Id);
        var original = Enumerable.Repeat(0.2m, 20).ToArray();
        // Mỗi bộ giữ nguyên một nửa điểm gốc: nửa đó không sinh UPDATE nên là chỗ dễ bị trộn nhất
        decimal[] first = [.. Enumerable.Repeat(0.2m, 10), .. Enumerable.Repeat(0.8m, 10)];
        decimal[] second = [.. Enumerable.Repeat(0.6m, 10), .. Enumerable.Repeat(0.2m, 10)];

        object Body(decimal[] scores) => new { questions = ids.Select((id, i) => new { examQuestionId = id, score = scores[i] }) };
        for (var round = 0; round < 5; round++)
        {
            (await PutScoresAsync(kit, url, Body(original))).Response.StatusCode.Should().Be(HttpStatusCode.OK);
            var results = await Task.WhenAll(PutScoresAsync(kit, url, Body(first)), PutScoresAsync(kit, url, Body(second)));

            results.Select(r => r.Response.StatusCode).Should().Contain(HttpStatusCode.OK).And.OnlyContain(s => s == HttpStatusCode.OK || s == HttpStatusCode.Conflict);
            var scores = (await kit.VersionAsync(url)).Questions.OrderBy(q => ids.IndexOf(q.Id)).Select(q => q.Score).ToArray();
            (scores.SequenceEqual(first) || scores.SequenceEqual(second)).Should().BeTrue($"điểm bị trộn: {string.Join(' ', scores)}");
        }
    }

    /// <summary>AC-18: ma trận bốc cố định không nhập điểm thì để trống; bốc pool vẫn bắt buộc có điểm.</summary>
    [Fact]
    public async Task Static_matrix_without_a_score_leaves_questions_unscored()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        await kit.ImportAsync(ExamFileKit.Mixed());
        var (_, url) = await kit.CreateDraftAsync();

        var (fixedDraw, fixedBody) = await kit.Admin.PostJsonAsync<object>($"{url}/matrix-draw", new { level1Count = 1, mode = "STATIC" });
        var (pool, poolBody) = await kit.Admin.PostJsonAsync<object>($"{url}/matrix-draw", new { level1Count = 1, mode = "POOL" });

        fixedDraw.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(fixedBody));
        (await kit.VersionAsync(url)).MissingScoreCount.Should().Be(1);
        pool.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        poolBody.Errors.Should().Contain(e => e.Code == "SCORE_REQUIRED_FOR_POOL");
    }

    /// <summary>AC-24: tự luận không tính điểm thì không cần điểm, và vẫn sửa chữ được sau khi phát hành (D-79).</summary>
    [Fact]
    public async Task Ungraded_essay_needs_no_score_to_publish_or_to_fix_its_text()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.Mixed());
        var (exam, url) = await kit.CreateDraftAsync(essayGradingMode: "NONE");
        var version = await kit.AddItemsAsync(url, file);
        (version.MissingScoreCount, version.MaxScore).Should().Be((0, 0.9m));
        await kit.PublishAsync(url);

        var essay = version.Questions.Single(q => q.QuestionType == "ESSAY");
        var (revision, revisionBody) = await kit.Admin.PostJsonAsync<object>(
            $"{url}/content-revisions", new { questions = new[] { new { examQuestionId = essay.Id, content = "Trình bày lời giải (đã sửa chữ)" } } });
        revision.IsSuccessStatusCode.Should().BeTrue(ExamFileKit.Codes(revisionBody));

        var (_, manualUrl) = await kit.CreateDraftAsync(essayGradingMode: "MANUAL");
        (await kit.AddItemsAsync(manualUrl, file)).MissingScoreCount.Should().Be(1, "tự luận chấm tay thì phải có điểm");
        exam.Id.Should().NotBeEmpty();
    }

    private static Task<(HttpResponseMessage Response, Envelope<ScoredVersion> Body)> PutScoresAsync(ExamFileKit kit, string url, object body) =>
        kit.Admin.SendJsonAsync<ScoredVersion>(HttpMethod.Put, $"{url}/scores", body);

    private async Task<T> QueryAsync<T>(Func<ELearningDbContext, Task<T>> query)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ELearningDbContext>());
    }
}
