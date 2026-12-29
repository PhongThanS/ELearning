using System.Net;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;
using Microsoft.EntityFrameworkCore;

namespace ELearning.ApiTests.Questions;

public sealed record GroupedPoolRule(Guid Id, int CandidateCount, int DistinctCandidateCount, bool VariantGroupsChanged);

public sealed record GroupedVersion(
    Guid Id, int QuestionCount, decimal MaxScore, int PoolVariantShortage, List<GroupedVersionQuestion> Questions, List<GroupedPoolRule> PoolRules);

public sealed record GroupedVersionQuestion(Guid Id, Guid? SourceQuestionId, string Content, Guid? PoolRuleId, Guid? VariantGroupId);

public sealed record GroupedQuestion(Guid Id, string RowVersion, Guid? VariantGroupId, int? VariantGroupSize);

/// <summary>Nhóm biến thể và việc bốc câu theo nhóm (docs/02-nghiep-vu.md mục 1.9 và 4.8, D-105, D-106).</summary>
[Collection(ApiCollection.Name)]
public class VariantGroupTests(ApiFactory factory)
{
    /// <summary>AC-26.</summary>
    [Fact]
    public async Task Groups_are_created_extended_merged_and_dissolved_without_touching_row_versions()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var q = await QuestionsAsync(kit, 5);
        var before = await StatesAsync(kit, q);

        (await kit.GroupAsync(q[0], q[1])).Status.Should().Be(HttpStatusCode.OK);
        (await kit.GroupAsync(q[2], q[0])).Status.Should().Be(HttpStatusCode.OK);
        var first = await kit.GroupOfAsync(q[0]);
        first.Size.Should().Be(3);
        first.Questions.Select(x => x.Id).Should().BeEquivalentTo(q.Take(3));
        await kit.GroupAsync(q[3], q[4]);

        (await kit.GroupAsync(q[1], q[3])).Should().Be((HttpStatusCode.Conflict, "VARIANT_GROUP_MERGE_REQUIRED"));
        (await kit.GroupOfAsync(q[3])).Size.Should().Be(2, "chưa cho phép thì chưa gộp");
        (await kit.GroupAsync(q[1], q[3], merge: true)).Status.Should().Be(HttpStatusCode.OK);
        var merged = await kit.GroupOfAsync(q[4]);
        (merged.GroupId, merged.Size).Should().Be((first.GroupId, 5));
        (await kit.GroupAsync(q[1], q[3])).Status.Should().Be(HttpStatusCode.OK, "đã cùng nhóm thì không làm gì");

        var (_, detail) = await kit.Admin.GetJsonAsync<GroupedQuestion>($"/api/questions/{q[4]}");
        (detail.Data!.VariantGroupId, detail.Data.VariantGroupSize).Should().Be((first.GroupId, 5));

        foreach (var id in q.Take(4))
        {
            (await kit.LeaveGroupAsync(id)).Status.Should().Be(HttpStatusCode.NoContent);
        }

        (await kit.GroupOfAsync(q[4])).Should().BeEquivalentTo(new VariantGroupView(null, 0, []), "còn một câu thì giải tán");
        (await kit.LeaveGroupAsync(q[4])).Status.Should().Be(HttpStatusCode.NoContent);
        (await StatesAsync(kit, q)).Should().BeEquivalentTo(before);
        (await kit.WithDbAsync(db => db.AuditLogs.CountAsync(a => a.EntityId == first.GroupId && a.Action == "QUESTION_VARIANT_GROUP_CHANGED")))
            .Should().Be(7, "hai lần gắn, một lần gộp, bốn lần bỏ ra");
    }

    [Fact]
    public async Task Invalid_group_requests_are_rejected()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var q = await QuestionsAsync(kit, 3);

        (await kit.GroupAsync(q[0], q[0])).Should().Be((HttpStatusCode.BadRequest, "VALIDATION_FAILED"));
        (await kit.SendAsync(HttpMethod.Post, SimilarPairKit.Groups, new { questionIds = q })).Should().Be((HttpStatusCode.BadRequest, "VALIDATION_FAILED"));
        (await kit.SendAsync(HttpMethod.Post, SimilarPairKit.Groups, new { })).Should().Be((HttpStatusCode.BadRequest, "VALIDATION_FAILED"));
        (await kit.GroupAsync(q[0], Guid.NewGuid())).Should().Be((HttpStatusCode.NotFound, "QUESTION_NOT_FOUND"));
        (await kit.LeaveGroupAsync(Guid.NewGuid())).Should().Be((HttpStatusCode.NotFound, "QUESTION_NOT_FOUND"));

        // Nhóm 100 câu là đầy; dựng thẳng trong database cho nhanh
        await kit.GroupAsync(q[0], q[1]);
        var groupId = (await kit.GroupOfAsync(q[0])).GroupId;
        var fillers = await QuestionsAsync(kit, 98);
        await kit.WithDbAsync(db => db.Questions.Where(x => fillers.Contains(x.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantGroupId, groupId)));
        (await kit.GroupAsync(q[2], q[0])).Should().Be((HttpStatusCode.BadRequest, "VARIANT_GROUP_TOO_LARGE"));
        (await kit.GroupOfAsync(q[2])).Size.Should().Be(0);
    }

    /// <summary>Hai người cùng gắn các câu chồng nhau: không kẹt khóa, không để lại nhóm một câu.</summary>
    [Fact]
    public async Task Parallel_grouping_and_leaving_never_leaves_a_group_of_one()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var q = await QuestionsAsync(kit, 6);
        var random = new Random(3);

        for (var round = 0; round < 5; round++)
        {
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            {
                var (a, b) = (random.Next(6), random.Next(5));
                return i % 3 == 0 ? kit.LeaveGroupAsync(q[a]) : kit.GroupAsync(q[a], q[b >= a ? b + 1 : b], merge: true);
            }));
            results.Should().OnlyContain(r => r.Status == HttpStatusCode.OK || r.Status == HttpStatusCode.NoContent);
        }

        var groups = await kit.WithDbAsync(db => db.Questions.Where(x => q.Contains(x.Id) && x.VariantGroupId != null).Select(x => x.VariantGroupId).ToListAsync());
        groups.GroupBy(g => g).Should().OnlyContain(g => g.Count() >= 2);
    }

    /// <summary>Cùng nhóm thì là cặp đã xử lý: rời danh sách, không cảnh báo khi lưu; bỏ khỏi nhóm thì hiện lại.</summary>
    [Fact]
    public async Task Grouped_questions_are_settled_pairs()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var a = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $1+1$", 2));
        var b = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $2+1$", 3));
        await kit.ScanAsync();
        (await kit.FindAsync(word)).Should().ContainSingle();

        await kit.GroupAsync(a.Id, b.Id);

        (await kit.FindAsync(word)).Should().BeEmpty();
        (await kit.FindAsync(word, "status=SAME_GROUP")).Should().ContainSingle();
        var (_, check) = await kit.Admin.PostJsonAsync<DuplicateCheckView>(
            $"/api/questions/{a.Id}/duplicate-check", SimilarPairKit.Number($"Tính {word} $1+1$", 2));
        check.Data!.Matches.Should().BeEmpty();
        await kit.LeaveGroupAsync(a.Id);
        await kit.ScanAsync();
        (await kit.FindAsync(word)).Should().ContainSingle();
    }

    /// <summary>AC-30, AC-39: bắt đầu thi nhiều lần qua API, hai quy tắc chồng nhóm và một câu cố định.</summary>
    [Fact]
    public async Task Attempts_never_contain_two_questions_of_one_group()
    {
        var setup = await OverlappingExamAsync();
        await setup.Exams.PublishAsync(setup.Url);
        var draws = new HashSet<string>();

        for (var i = 0; i < 12; i++)
        {
            var (student, _, _) = await setup.Exams.Attempts.CreateStudentAsync();
            var attempt = await AttemptTestKit.StartAsync(student, setup.ExamId);

            attempt.Questions.Should().HaveCount(4);
            attempt.Questions.Sum(x => x.Score).Should().Be(4m);
            var groups = attempt.Questions.Select(x => setup.GroupOfContent[x.Content]).ToList();
            groups.OfType<string>().Should().OnlyHaveUniqueItems();
            draws.Add(string.Join('|', attempt.Questions.Select(x => x.Content).Order()));

            await AssertNoGroupFieldsAsync(student, $"/api/student/attempts/{attempt.AttemptId}");
            await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
            await AssertNoGroupFieldsAsync(student, $"/api/student/attempts/{attempt.AttemptId}/result");
            await AssertNoGroupFieldsAsync(student, $"/api/student/exams/{setup.ExamId}");
        }

        draws.Should().HaveCountGreaterThan(1);
    }

    /// <summary>AC-33, AC-36.</summary>
    [Fact]
    public async Task Grouping_after_the_rule_was_added_needs_a_refresh_and_can_block_publishing()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var exams = await ExamFileKit.CreateAsync(factory);
        var category = await kit.CreateCategoryAsync();
        var q = await QuestionsAsync(kit, 4, category);
        var anchor = (await QuestionsAsync(kit, 1))[0];
        var (_, url) = await exams.CreateDraftAsync();
        await kit.Admin.PostJsonAsync<object>($"{url}/questions", new { questionIds = new[] { anchor }, score = 1 });
        var (added, _) = await exams.AddRuleAsync(url, new { categoryIds = new[] { category }, drawCount = 3, scorePerQuestion = 1 });
        added.StatusCode.Should().Be(HttpStatusCode.OK);

        await kit.GroupAsync(q[0], q[1]);
        await kit.GroupAsync(q[2], anchor);
        var stale = await VersionAsync(kit, url);
        (await kit.SendAsync(HttpMethod.Post, $"{url}/pool-rules/{stale.PoolRules[0].Id}/refresh")).Status.Should().Be(HttpStatusCode.OK);
        var fresh = await VersionAsync(kit, url);
        var (_, validation) = await kit.Admin.PostJsonAsync<PublishValidation>($"{url}/validate");
        var publish = await kit.SendAsync(HttpMethod.Post, $"{url}/publish");

        (stale.PoolVariantShortage, stale.PoolRules[0].DistinctCandidateCount, stale.PoolRules[0].VariantGroupsChanged).Should().Be((0, 4, true));
        (fresh.PoolVariantShortage, fresh.PoolRules[0].DistinctCandidateCount, fresh.PoolRules[0].VariantGroupsChanged).Should().Be((1, 2, false));
        fresh.PoolRules[0].CandidateCount.Should().Be(4);
        var issue = validation.Data!.Issues.Should().ContainSingle().Which;
        (issue.Code, issue.Field).Should().Be(("POOL_VARIANT_SHORTAGE", $"poolRules[{fresh.PoolRules[0].Id}]"));
        issue.Message.Should().Contain("thiếu 1 câu");
        publish.Status.Should().Be(HttpStatusCode.UnprocessableEntity, publish.Codes);

        // Bỏ nhóm trong kho, làm mới: phát hành được
        await kit.LeaveGroupAsync(anchor);
        await kit.SendAsync(HttpMethod.Post, $"{url}/pool-rules/{fresh.PoolRules[0].Id}/refresh");
        (await VersionAsync(kit, url)).PoolVariantShortage.Should().Be(0);
        await exams.PublishAsync(url);
    }

    /// <summary>AC-34, AC-35, AC-37: phiên bản đã phát hành không đổi theo kho; thiếu nhóm vẫn vào thi đủ câu; bản sao giữ mã nhóm.</summary>
    [Fact]
    public async Task Published_versions_do_not_follow_the_bank_and_copies_keep_groups()
    {
        var setup = await OverlappingExamAsync();
        await setup.Exams.PublishAsync(setup.Url);
        var kit = setup.Kit;
        var before = await SnapshotAsync(kit, setup.Url);

        // Gom mọi câu của kho về một nhóm sau khi phát hành
        foreach (var id in setup.Questions.Skip(1))
        {
            await kit.GroupAsync(setup.Questions[0], id, merge: true);
        }

        (await SnapshotAsync(kit, setup.Url)).Should().Be(before);
        var published = await VersionAsync(kit, setup.Url);
        published.PoolRules.Should().OnlyContain(r => !r.VariantGroupsChanged, "chỉ bản nháp mới có lời nhắc");
        var (student, _, _) = await setup.Exams.Attempts.CreateStudentAsync();
        (await AttemptTestKit.StartAsync(student, setup.ExamId)).Questions.Should().HaveCount(4);

        var (_, version) = await kit.Admin.PostJsonAsync<GroupedVersion>($"/api/exams/{setup.ExamId}/versions", new { });
        var (_, clone) = await kit.Admin.PostJsonAsync<ExamDetail>($"/api/exams/{setup.ExamId}/clone", new { });
        var expected = published.Questions.Select(x => (x.SourceQuestionId, x.VariantGroupId));
        (await VersionAsync(kit, $"/api/exams/{setup.ExamId}/versions/{version.Data!.Id}")).Questions.Select(x => (x.SourceQuestionId, x.VariantGroupId)).Should().Equal(expected);
        (await VersionAsync(kit, $"/api/exams/{clone.Data!.Id}/versions/{clone.Data.DraftVersionId}")).Questions.Select(x => (x.SourceQuestionId, x.VariantGroupId)).Should().Equal(expected);

        // Phiên bản phát hành từ trước mà mọi câu ứng viên cùng một nhóm
        var versionId = published.Id;
        var shared = Guid.NewGuid();
        await kit.WithDbAsync(db => db.ExamQuestions.Where(x => x.ExamVersionId == versionId).ExecuteUpdateAsync(s => s.SetProperty(x => x.VariantGroupId, shared)));
        var (late, _, _) = await setup.Exams.Attempts.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(late, setup.ExamId);
        attempt.Questions.Should().HaveCount(4);
        attempt.Questions.Select(x => x.Content).Should().OnlyHaveUniqueItems();
        attempt.Questions.Sum(x => x.Score).Should().Be(4m);
    }

    /// <summary>AC-32.</summary>
    [Fact]
    public async Task Fixed_matrix_draw_takes_one_question_per_group_or_nothing()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var exams = await ExamFileKit.CreateAsync(factory);
        var (first, second) = (await kit.CreateCategoryAsync(), await kit.CreateCategoryAsync());
        var easy = await QuestionsAsync(kit, 3, first, "LEVEL1");
        var hard = await QuestionsAsync(kit, 2, first, "LEVEL2");
        var other = await QuestionsAsync(kit, 2, second, "LEVEL1");
        // Nhóm chung giữa hai mức và giữa hai chuyên đề
        await kit.GroupAsync(easy[0], hard[0]);
        await kit.GroupAsync(easy[1], other[0]);
        object Matrix(int a1, int a2, int b1) => new
        {
            mode = "STATIC",
            scorePerQuestion = 1,
            topics = new[]
            {
                new { categoryId = first, level1Count = a1, level2Count = a2, level3Count = 0 },
                new { categoryId = second, level1Count = b1, level2Count = 0, level3Count = 0 },
            },
        };

        for (var i = 0; i < 15; i++)
        {
            var (_, url) = await exams.CreateDraftAsync();
            var (response, body) = await kit.Admin.PostJsonAsync<GroupedVersion>($"{url}/matrix-draw", Matrix(2, 1, 1));
            response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(body));
            body.Data!.Questions.Should().HaveCount(4);
            body.Data.Questions.Select(x => x.VariantGroupId).OfType<Guid>().Should().OnlyHaveUniqueItems();
        }

        // Ba câu mức 1, hai câu mức 2, một câu chuyên đề kia: chỉ có 5 nhóm cho 6 chỗ
        var (_, draft) = await exams.CreateDraftAsync();
        var (rejected, rejectedBody) = await kit.Admin.PostJsonAsync<GroupedVersion>($"{draft}/matrix-draw", Matrix(3, 2, 1));
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = rejectedBody.Errors.Should().ContainSingle().Which;
        error.Code.Should().Be("INSUFFICIENT_VARIANT_GROUPS");
        error.Message.Should().Contain("thiếu 1 câu");
        (await VersionAsync(kit, draft)).Questions.Should().BeEmpty();

        // Thiếu câu trong kho vẫn báo mã cũ
        var (_, missing) = await kit.Admin.PostJsonAsync<GroupedVersion>($"{draft}/matrix-draw", Matrix(4, 0, 0));
        missing.Errors.Should().ContainSingle().Which.Code.Should().Be("INSUFFICIENT_LEVEL1_QUESTIONS");
    }

    /// <summary>AC-38.</summary>
    [Fact]
    public async Task Personal_practice_still_uses_questions_of_one_group()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var attempts = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await attempts.CreateStudentAsync();
        var tag = ApiClientExtensions.UniqueName("dang-");
        var exam = await attempts.CreatePublishedExamAsync(
            kind: "PRACTICE", questions: [SimilarPairKit.Number("Câu gốc", tags: [tag], difficulty: "LEVEL1")]);
        var ids = new List<Guid>();
        for (var i = 1; i <= 5; i++)
        {
            ids.Add((await kit.CreateQuestionAsync(SimilarPairKit.Number($"Cùng nhóm {i}", tags: [tag], difficulty: "LEVEL1"))).Id);
        }

        foreach (var id in ids.Skip(1))
        {
            await kit.GroupAsync(ids[0], id);
        }

        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var (_, created) = await student.PostJsonAsync<PersonalPractice>($"/api/student/attempts/{attempt.AttemptId}/practice");
        created.Data!.QuestionCount.Should().Be(5);
        (await AttemptTestKit.StartAsync(student, created.Data.ExamId)).Questions.Should().HaveCount(5);
    }

    private sealed record OverlapSetup(
        SimilarPairKit Kit, ExamFileKit Exams, Guid ExamId, string Url, List<Guid> Questions, Dictionary<string, string?> GroupOfContent);

    /// <summary>Bản nháp: câu cố định nhóm C; quy tắc 1 bốc 2 trong {A, A, B, C, lẻ}; quy tắc 2 bốc 1 trong {A, B}.</summary>
    private async Task<OverlapSetup> OverlappingExamAsync()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var exams = await ExamFileKit.CreateAsync(factory);
        var (first, second) = (await kit.CreateCategoryAsync(), await kit.CreateCategoryAsync());
        var pool = await QuestionsAsync(kit, 5, first);
        var narrow = await QuestionsAsync(kit, 2, second);
        var anchor = (await QuestionsAsync(kit, 1))[0];
        string?[] names = ["A", "A", "B", "C", null, "A", "B", "C"];
        List<Guid> all = [.. pool, .. narrow, anchor];
        foreach (var name in new[] { "A", "B", "C" })
        {
            var members = all.Where((_, i) => names[i] == name).ToList();
            foreach (var id in members.Skip(1))
            {
                (await kit.GroupAsync(members[0], id)).Status.Should().Be(HttpStatusCode.OK);
            }
        }

        var (exam, url) = await exams.CreateDraftAsync();
        await kit.Admin.PostJsonAsync<object>($"{url}/questions", new { questionIds = new[] { anchor }, score = 1 });
        await exams.AddRuleAsync(url, new { categoryIds = new[] { first }, drawCount = 2, scorePerQuestion = 1 });
        await exams.AddRuleAsync(url, new { categoryIds = new[] { second }, drawCount = 1, scorePerQuestion = 1 });
        var contents = await kit.WithDbAsync(db => db.Questions.Where(x => all.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Content));
        return new OverlapSetup(kit, exams, exam.Id, url, all, all.Select((id, i) => (contents[id], names[i])).ToDictionary(x => x.Item1, x => x.Item2));
    }

    private static async Task<List<Guid>> QuestionsAsync(SimilarPairKit kit, int count, Guid? categoryId = null, string? difficulty = null)
    {
        var word = SimilarPairKit.Word();
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            ids.Add((await kit.CreateQuestionAsync(SimilarPairKit.Number($"{word} {i}", i, categoryId, difficulty))).Id);
        }

        return ids;
    }

    private static async Task<GroupedVersion> VersionAsync(SimilarPairKit kit, string url) =>
        (await kit.Admin.GetJsonAsync<GroupedVersion>(url)).Body.Data!;

    private static Task<List<QuestionStamp>> StatesAsync(SimilarPairKit kit, List<Guid> ids) =>
        kit.WithDbAsync(db => db.Questions.Where(q => ids.Contains(q.Id))
            .Select(q => new QuestionStamp(q.Id, Convert.ToBase64String(q.RowVersion), q.UpdatedAt)).ToListAsync());

    private sealed record QuestionStamp(Guid Id, string RowVersion, DateTime? UpdatedAt);

    /// <summary>Toàn bộ dòng của phiên bản và câu trong phiên bản, dạng JSON để so từng cột.</summary>
    private static async Task<string> SnapshotAsync(SimilarPairKit kit, string versionUrl)
    {
        var versionId = Guid.Parse(versionUrl[(versionUrl.LastIndexOf('/') + 1)..]);
        return await kit.WithDbAsync(db => db.Database.SqlQuery<string>($"""
            SELECT (SELECT to_jsonb(v)::text FROM "ExamVersions" v WHERE v."Id" = {versionId})
                || (SELECT jsonb_agg(to_jsonb(q) ORDER BY q."Id")::text FROM "ExamQuestions" q WHERE q."ExamVersionId" = {versionId}) AS "Value"
            """).SingleAsync());
    }

    private static async Task AssertNoGroupFieldsAsync(HttpClient student, string url)
    {
        var json = await student.GetStringAsync(new Uri(url, UriKind.Relative));
        AttemptTestKit.AllPropertyNames(json).Should().NotContain(
        [
            "variantGroupId", "variantGroupSize", "variantGroupsChanged", "distinctCandidateCount", "poolVariantShortage", "poolRules", "duplicates",
            "similarity", "isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation",
        ]);
    }
}
