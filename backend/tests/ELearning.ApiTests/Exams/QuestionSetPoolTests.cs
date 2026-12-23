using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Questions;

namespace ELearning.ApiTests.Exams;

public sealed record QuestionSetItem(Guid Id, string Name, string? SourceFileName, int QuestionCount, DateTime CreatedAt, string CreatedByName);

/// <summary>Ngân hàng nhỏ và pool bốc từ file vừa đẩy lên (D-81, docs/02-nghiep-vu.md mục 1.6).</summary>
[Collection(ApiCollection.Name)]
public class QuestionSetPoolTests(ApiFactory factory)
{
    /// <summary>AC-01, AC-02, AC-11.</summary>
    [Fact]
    public async Task Two_hundred_question_file_gives_each_student_ten_random_questions_of_that_file()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(200, "0.05"));
        var (exam, url) = await kit.CreateDraftAsync();

        var (_, added) = await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, drawCount = 10, scorePerQuestion = 1 });

        added.Data!.PoolRules.Should().ContainSingle().Which.CandidateCount.Should().Be(200);
        (added.Data.QuestionCount, added.Data.MaxScore, added.Data.MissingScoreCount).Should().Be((10, 10m, 0));
        added.Data.Questions.Should().OnlyContain(q => q.PoolRuleId != null, "đề không có câu cố định");
        (await BankAsync(kit, $"questionSetId={file.QuestionSetId}")).TotalCount.Should().Be(200);

        await kit.PublishAsync(url);
        var draws = new List<List<string>>();
        for (var i = 0; i < 3; i++)
        {
            var (student, _, _) = await kit.Attempts.CreateStudentAsync();
            var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
            attempt.Questions.Should().HaveCount(10);
            attempt.Questions.Sum(q => q.Score).Should().Be(10m);
            attempt.Questions.Should().OnlyContain(q => q.Content.EndsWith("của file"));
            draws.Add([.. attempt.Questions.Select(q => q.Content).Order()]);

            var json = await student.GetStringAsync(new Uri($"/api/student/attempts/{attempt.AttemptId}", UriKind.Relative));
            AttemptTestKit.AllPropertyNames(json).Should().NotContain(
                ["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "questionSetId", "poolRules"]);
        }

        draws.Select(d => string.Join('|', d)).Distinct().Should().HaveCountGreaterThan(1, "mỗi lượt thi bốc riêng");
    }

    /// <summary>AC-03, AC-04.</summary>
    [Fact]
    public async Task Candidates_come_only_from_active_questions_of_the_file_even_after_refresh()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var (_, category) = await kit.Admin.PostJsonAsync<CategoryItem>(
            "/api/question-categories", new { code = ApiClientExtensions.UniqueName("SET"), name = "Chuyên đề chung" });
        var categoryId = category.Data!.Id;
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(5, "0.2"), categoryId: categoryId);
        await kit.ImportAsync(ExamFileKit.SingleChoice(4, "0.2"), categoryId: categoryId);
        await kit.Admin.PostJsonAsync<object>("/api/questions", new
        {
            content = "Câu soạn tay",
            categoryId,
            questionType = "FILL_IN",
            answerDataType = "NUMBER",
            correctAnswerNumber = 1,
        });
        var (_, url) = await kit.CreateDraftAsync();
        var (_, added) = await kit.AddRuleAsync(
            url, new { categoryIds = new[] { categoryId }, questionSetId = file.QuestionSetId, drawCount = 2, scorePerQuestion = 0.2 });
        added.Data!.PoolRules.Single().CandidateCount.Should().Be(5);

        (await kit.Admin.PostJsonAsync<object>($"/api/questions/{file.Ids[0]}/clone")).Response.IsSuccessStatusCode.Should().BeTrue();
        var (_, question) = await kit.Admin.GetJsonAsync<QuestionDetail>($"/api/questions/{file.Ids[1]}");
        (await kit.Admin.SendJsonAsync<object>(
                HttpMethod.Patch, $"/api/questions/{file.Ids[1]}/status", new { isActive = false, rowVersion = question.Data!.RowVersion }))
            .Response.IsSuccessStatusCode.Should().BeTrue();
        var (_, refreshed) = await kit.Admin.PostJsonAsync<ScoredVersion>($"{url}/pool-rules/{added.Data.PoolRules[0].Id}/refresh");

        refreshed.Data!.PoolRules.Single().CandidateCount.Should().Be(4, "chỉ bớt câu vừa tắt; bản sao và câu ngoài file không vào");
        (await SetAsync(kit, file)).QuestionCount.Should().Be(4);
    }

    /// <summary>AC-05, AC-07.</summary>
    [Fact]
    public async Task Rules_by_type_and_level_do_not_overlap_and_essays_need_an_explicit_type()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.Mixed());
        var questionSetId = file.QuestionSetId;

        var (_, whole) = await kit.CreateDraftAsync();
        var (_, all) = await kit.AddRuleAsync(whole, new { questionSetId, drawCount = 1, scorePerQuestion = 1 });
        all.Data!.PoolRules.Single().CandidateCount.Should().Be(3, "bốc chung bỏ qua câu tự luận");

        var (_, byType) = await kit.CreateDraftAsync();
        await kit.AddRuleAsync(byType, new { questionSetId, questionType = "SINGLE_CHOICE", drawCount = 1, scorePerQuestion = 0.2 });
        await kit.AddRuleAsync(byType, new { questionSetId, questionType = "FILL_IN", drawCount = 1, scorePerQuestion = 0.5 });
        var (_, types) = await kit.AddRuleAsync(byType, new { questionSetId, questionType = "ESSAY", drawCount = 1, scorePerQuestion = 1 });
        types.Data!.PoolRules.Select(r => r.CandidateCount).Should().Equal(2, 1, 1);
        types.Data.MaxScore.Should().Be(1.7m, "đề tính điểm mặc định chấm tay tự luận");
        var (_, ungraded) = await kit.CreateDraftAsync(essayGradingMode: "NONE");
        await kit.AddRuleAsync(ungraded, new { questionSetId, questionType = "SINGLE_CHOICE", drawCount = 1, scorePerQuestion = 0.2 });
        var (_, essays) = await kit.AddRuleAsync(ungraded, new { questionSetId, questionType = "ESSAY", drawCount = 1, scorePerQuestion = 1 });
        essays.Data!.MaxScore.Should().Be(0.2m, "tự luận bốc từ pool mà không chấm thì không tính vào tổng điểm");

        var (_, byLevel) = await kit.CreateDraftAsync();
        await kit.AddRuleAsync(byLevel, new { questionSetId, difficulties = new[] { "LEVEL1" }, drawCount = 1, scorePerQuestion = 0.2 });
        var (levelResponse, levels) = await kit.AddRuleAsync(
            byLevel, new { questionSetId, difficulties = new[] { "LEVEL2" }, drawCount = 1, scorePerQuestion = 0.5 });
        levelResponse.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(levels));
        levels.Data!.PoolRules.Select(r => r.CandidateCount).Should().Equal(2, 1);
    }

    /// <summary>AC-06, AC-26.</summary>
    [Fact]
    public async Task Drawing_more_than_the_file_has_is_rejected_only_for_file_rules()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(3, "0.2"));
        var (_, url) = await kit.CreateDraftAsync();

        var (tooMany, tooManyBody) = await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, drawCount = 4, scorePerQuestion = 1 });
        var (unknown, unknownBody) = await kit.AddRuleAsync(url, new { questionSetId = Guid.NewGuid(), drawCount = 1, scorePerQuestion = 1 });
        var afterErrors = await kit.VersionAsync(url);
        var (plain, plainBody) = await kit.AddRuleAsync(
            url, new { tags = new[] { ApiClientExtensions.UniqueName("khong-co-") }, drawCount = 4, scorePerQuestion = 1 });

        tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        tooManyBody.Errors.Single().Should().Match<EnvelopeError>(e => e.Code == "INSUFFICIENT_POOL_CANDIDATES" && e.Field == "drawCount");
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        unknownBody.Errors.Single().Should().Match<EnvelopeError>(e => e.Code == "QUESTION_SET_NOT_FOUND" && e.Field == "questionSetId");
        afterErrors.PoolRules.Should().BeEmpty();
        plain.StatusCode.Should().Be(HttpStatusCode.OK, "quy tắc thường vẫn chỉ báo thiếu câu lúc phát hành");
        plainBody.Data!.PoolRules.Single().Should().Match<PoolRuleView>(r => r.CandidateCount == 0 && r.QuestionSetId == null && r.QuestionSetName == null);
        var (_, validation) = await kit.Admin.PostJsonAsync<PublishValidation>($"{url}/validate");
        validation.Data!.Issues.Should().Contain(i => i.Code == "POOL_TOO_SMALL");
    }

    /// <summary>AC-08 và mục 3.1 khoản 2: tên ngân hàng nhỏ.</summary>
    [Fact]
    public async Task Every_real_import_is_listed_newest_first_with_a_readable_name()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var title = ApiClientExtensions.UniqueName("Hàm số ");
        var stem = ApiClientExtensions.UniqueName("de-");

        var preview = await kit.ImportAsync(ExamFileKit.SingleChoice(1, "0.2"), dryRun: true);
        var titled = await kit.ImportAsync(ExamFileKit.SingleChoice(2, "0.2", title), $"C:\\de\\{stem}-a.md");
        var fromFile = await kit.ImportAsync(ExamFileKit.SingleChoice(1, "0.2"), $"{stem}-b.md");
        var unnamed = await kit.ImportAsync(ExamFileKit.SingleChoice(1, "0.2"), fileName: null);
        var tooLong = await kit.ImportAsync(ExamFileKit.SingleChoice(1, "0.2", new string('đ', 350)), new string('x', 400) + ".md");

        preview.QuestionSetId.Should().BeNull("xem trước không tạo gì");
        (await SetAsync(kit, titled)).Should().Match<QuestionSetItem>(s => s.Name == title && s.SourceFileName == stem + "-a.md" && s.QuestionCount == 2);
        (await SetAsync(kit, fromFile)).Name.Should().Be(stem + "-b");
        (await SetAsync(kit, unnamed)).Should().Match<QuestionSetItem>(s => s.Name.StartsWith("File nhập ") && s.SourceFileName == null);
        (await SetAsync(kit, tooLong)).Should().Match<QuestionSetItem>(s => s.Name.Length == 300 && s.SourceFileName!.Length == 255);
        var (_, search) = await kit.Admin.GetJsonAsync<Paged<QuestionSetItem>>($"/api/question-sets?keyword={stem}");
        search.Data!.Items.Select(s => s.Id).Should().Equal(fromFile.QuestionSetId!.Value, titled.QuestionSetId!.Value);
    }

    /// <summary>AC-09.</summary>
    [Fact]
    public async Task New_version_and_cloned_exam_keep_drawing_from_the_same_file()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(4, "0.2"));
        await kit.ImportAsync(ExamFileKit.SingleChoice(4, "0.2"));
        var (exam, url) = await kit.CreateDraftAsync();
        await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, drawCount = 2, scorePerQuestion = 0.2 });
        await kit.PublishAsync(url);

        var (versionResponse, _) = await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/versions", new { });
        var (_, detail) = await kit.Admin.GetJsonAsync<ExamDetail>($"/api/exams/{exam.Id}");
        var (cloneResponse, clone) = await kit.Admin.PostJsonAsync<ExamDetail>($"/api/exams/{exam.Id}/clone", new { });

        versionResponse.IsSuccessStatusCode.Should().BeTrue();
        cloneResponse.IsSuccessStatusCode.Should().BeTrue();
        foreach (var copy in new[]
                 {
                     $"/api/exams/{exam.Id}/versions/{detail.Data!.DraftVersionId}",
                     $"/api/exams/{clone.Data!.Id}/versions/{clone.Data.DraftVersionId}",
                 })
        {
            var rule = (await kit.VersionAsync(copy)).PoolRules.Single();
            rule.QuestionSetId.Should().Be(file.QuestionSetId);
            rule.QuestionSetName.Should().Be("btvn");
            var (_, refreshed) = await kit.Admin.PostJsonAsync<ScoredVersion>($"{copy}/pool-rules/{rule.Id}/refresh");
            refreshed.Data!.PoolRules.Single().CandidateCount.Should().Be(4);
        }
    }

    /// <summary>AC-10.</summary>
    [Fact]
    public async Task Practice_exam_draws_again_on_every_attempt()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var file = await kit.ImportAsync(ExamFileKit.SingleChoice(60, "0.2"));
        var (exam, url) = await kit.CreateDraftAsync(kind: "PRACTICE");
        await kit.AddRuleAsync(url, new { questionSetId = file.QuestionSetId, drawCount = 10, scorePerQuestion = 1 });
        await kit.PublishAsync(url);
        var (student, _, _) = await kit.Attempts.CreateStudentAsync();

        var draws = new List<string>();
        for (var round = 0; round < 3; round++)
        {
            var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
            attempt.Questions.Should().HaveCount(10);
            draws.Add(string.Join('|', attempt.Questions.Select(q => q.Content).Order()));
            await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        }

        draws.Distinct().Should().HaveCountGreaterThan(1);
    }

    /// <summary>AC-11: quyền xem ngân hàng nhỏ.</summary>
    [Fact]
    public async Task Students_and_anonymous_users_cannot_list_question_sets()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var (student, _, _) = await kit.Attempts.CreateStudentAsync();

        (await student.GetJsonAsync<object>("/api/question-sets")).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await factory.CreateHttpsClient().GetJsonAsync<object>("/api/question-sets")).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await kit.Admin.GetJsonAsync<object>("/api/question-sets?pageSize=1000")).Body.Data?.ToString().Should().NotContain("\"pageSize\":1000");
    }

    private static async Task<Paged<object>> BankAsync(ExamFileKit kit, string query) =>
        (await kit.Admin.GetJsonAsync<Paged<object>>($"/api/questions?{query}")).Body.Data!;

    private static async Task<QuestionSetItem> SetAsync(ExamFileKit kit, FileImport file)
    {
        var (_, body) = await kit.Admin.GetJsonAsync<Paged<QuestionSetItem>>("/api/question-sets?pageSize=100");
        return body.Data!.Items.Single(s => s.Id == file.QuestionSetId);
    }
}
