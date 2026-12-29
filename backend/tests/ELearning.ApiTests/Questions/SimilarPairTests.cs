using System.Net;
using System.Text.Json;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;
using ELearning.Application.Users;
using ELearning.Domain.Questions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Questions;

/// <summary>Màn "Rà câu trùng" (docs/02-nghiep-vu.md mục 1.8, D-105). Database dùng chung nên mỗi test có một từ riêng.</summary>
[Collection(ApiCollection.Name)]
public class SimilarPairTests(ApiFactory factory)
{
    /// <summary>AC-20: đủ năm loại, đúng thứ tự, mỗi cặp một dòng.</summary>
    [Fact]
    public async Task Lists_every_kind_once_in_review_order()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var stem = $"Một vật {word} chuyển động thẳng đều trên đoạn đường dài, hãy tính vận tốc trung bình";
        var origin = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} AA $v=2$", 1));
        var conflict = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} AA $v=2$", 5));
        var exact = await kit.CreateQuestionAsync(SimilarPairKit.Number($"CÂU 3: {stem} AA $v = 2$.", 1));
        var caseOnly = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} Aa $v=2$", 1));
        var otherNumber = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} AA $v=3$", 1));
        var otherFormula = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} AA $\\frac{{s}}{{t}}$", 1));
        var similar = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} của vật AA $v=2$ nhé", 1));

        await kit.ScanAsync();
        var pairs = await kit.FindAsync(word);

        string KindWith(QuestionDetail other) => pairs.Should().ContainSingle(p => p.Joins(origin.Id, other.Id)).Which.Kind;
        KindWith(conflict).Should().Be("ANSWER_CONFLICT");
        KindWith(exact).Should().Be("EXACT");
        KindWith(caseOnly).Should().Be("CASE_ONLY");
        KindWith(otherNumber).Should().Be("SAME_FORM");
        KindWith(otherFormula).Should().Be("SAME_FORM");
        KindWith(similar).Should().Be("SIMILAR");
        string[] order = ["ANSWER_CONFLICT", "EXACT", "CASE_ONLY", "SAME_FORM", "SIMILAR"];
        pairs.Select(p => Array.IndexOf(order, p.Kind)).Should().BeInAscendingOrder();
        pairs.Where(p => p.Kind is "ANSWER_CONFLICT" or "EXACT").Should().OnlyContain(p => p.Similarity == 100);
        pairs.Where(p => p.Kind is not ("ANSWER_CONFLICT" or "EXACT")).Should().OnlyContain(p => p.Similarity >= 1 && p.Similarity <= 99);
        pairs.Select(p => (p.Left.Id, p.Right.Id)).Should().OnlyHaveUniqueItems();
        foreach (var group in pairs.GroupBy(p => p.Kind))
        {
            group.Select(p => p.Similarity).Should().BeInDescendingOrder();
        }
    }

    /// <summary>AC-20: bộ lọc và phân trang.</summary>
    [Fact]
    public async Task Filters_and_pages()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var parent = await kit.CreateCategoryAsync();
        var child = await kit.CreateCategoryAsync(parent);
        var first = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $2+3$", 5, child));
        var second = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $2+3$", 5));
        var third = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $4+3$", 7));
        var (_, file) = await kit.Admin.PostJsonAsync<FileImport>("/api/questions/import-markdown", new
        {
            markdown = $"@format: elearning-exam/1\n\n@question: 1\n@type: NUMBER\n@content: Tính {word} $2+3$\n@answer: 5\n",
            fileName = "ra.md",
            dryRun = false,
        });
        await kit.ScanAsync();

        (await kit.FindAsync(word)).Should().HaveCount(6, "bốn câu, mọi cặp đều giống hoặc cùng dạng");
        (await kit.FindAsync(word, "kind=EXACT")).Should().HaveCount(3).And.OnlyContain(p => p.Kind == "EXACT");
        (await kit.FindAsync(word, "kind=SAME_FORM")).Should().HaveCount(3).And.OnlyContain(p => p.Other(third.Id) != Guid.Empty);
        (await kit.FindAsync(word, $"categoryId={parent}")).Should().HaveCount(3).And.OnlyContain(p => p.Left.Id == first.Id || p.Right.Id == first.Id);
        (await kit.FindAsync(word, $"questionSetId={file.Data!.QuestionSetId}")).Should().HaveCount(3);
        (await kit.FindAsync(word, "questionType=ESSAY")).Should().BeEmpty();
        (await kit.FindAsync(second.Code)).Should().HaveCount(3, "tìm được theo mã câu");

        var pages = new List<PairView>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await kit.ListAsync($"keyword={word}&page={page}&pageSize=2");
            (result.TotalCount, result.Items.Count).Should().Be((6, 2));
            pages.AddRange(result.Items);
        }

        pages.Should().Equal(await kit.FindAsync(word));
        var tooMany = await kit.ListAsync("pageSize=1000");
        tooMany.Items.Count.Should().BeLessThanOrEqualTo(100);
    }

    /// <summary>Chỉ loại SIMILAR có ngưỡng: mặc định từ 80%, kéo xuống được tới 70%.</summary>
    [Fact]
    public async Task Similarity_threshold_applies_to_similar_pairs_only()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Nêu tên con sông {word} dài nhất chảy qua thành phố Huế"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Nêu tên con sông {word} dài nhất chảy qua thành phố Vinh"));
        await kit.ScanAsync();

        var all = await kit.FindAsync(word, "minSimilarity=70");

        var pair = all.Should().ContainSingle().Which;
        pair.Kind.Should().Be("SIMILAR");
        pair.Similarity.Should().BeInRange(70, 99);
        (await kit.FindAsync(word, $"minSimilarity={pair.Similarity}")).Should().ContainSingle();
        (await kit.FindAsync(word, $"minSimilarity={pair.Similarity + 1}")).Should().BeEmpty();
        (await kit.FindAsync(word)).Should().HaveCount(pair.Similarity >= 80 ? 1 : 0);
    }

    /// <summary>AC-21.</summary>
    [Theory]
    [InlineData("$x+1$", "$x-1$")]
    [InlineData("$x<1$", "$x>1$")]
    [InlineData("$(1;2)$", "$[1;2]$")]
    [InlineData("$\\sin x$", "$\\cos x$")]
    public async Task Different_operators_are_never_exact_or_one_hundred_percent(string left, string right)
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var stem = $"Tìm giá trị lớn nhất của biểu thức {word} trên đoạn đã cho biết rằng";
        var a = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} {left}"));
        var b = await kit.CreateQuestionAsync(SimilarPairKit.Number($"{stem} {right}"));
        await kit.ScanAsync();

        // Câu của các dòng dữ liệu khác cũng giống lời văn này
        var pair = (await kit.FindAsync(word, "minSimilarity=0")).Should().ContainSingle(p => p.Joins(a.Id, b.Id)).Which;

        pair.Kind.Should().BeOneOf("SAME_FORM", "SIMILAR");
        pair.Similarity.Should().BeLessThanOrEqualTo(99);
    }

    /// <summary>AC-42: phần trăm giống tính đúng với chữ có dấu, bằng tài khoản quyền tối thiểu của API.</summary>
    [Fact]
    public async Task Similarity_works_with_vietnamese_letters()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);

        async Task<double> SimilarityAsync(string a, string b) =>
            await kit.WithDbAsync(db => db.Database.SqlQuery<double>($"""SELECT similarity({a}, {b})::float8 AS "Value" """).SingleAsync());

        (await SimilarityAsync("đường thẳng đi qua điểm", "đường thẳng đi qua điểm")).Should().Be(1);
        // Nếu chữ có dấu bị coi là ký hiệu thì "ở", "ệ" biến mất và hai chuỗi giống nhau hoàn toàn
        (await SimilarityAsync("ở ệ", "ở ự")).Should().BeLessThan(1).And.BeGreaterThan(0);
        (await SimilarityAsync("bò", "bỏ")).Should().BeLessThan(1);
    }

    /// <summary>AC-22, AC-23.</summary>
    [Fact]
    public async Task Turning_one_question_off_removes_the_pair_but_not_the_snapshots()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var exams = await ExamFileKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var kept = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $1+1$", 2));
        var extra = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} $1+1$", 2));
        await kit.ScanAsync();
        var (_, published) = await exams.CreateDraftAsync();
        await kit.Admin.PostJsonAsync<object>($"{published}/questions", new { questionIds = new[] { extra.Id }, score = 1 });
        await exams.PublishAsync(published);
        var (draftExam, draft) = await exams.CreateDraftAsync();
        await kit.Admin.PostJsonAsync<object>($"{draft}/questions", new { questionIds = new[] { extra.Id }, score = 1 });
        var before = await exams.VersionAsync(draft);

        var pair = await kit.DetailAsync((await kit.FindAsync(word)).Single().Id);
        var (side, other) = pair.Left.Question.Id == extra.Id ? (pair.Left, pair.Right) : (pair.Right, pair.Left);
        var (status, codes) = await kit.DeactivateAsync(pair, extra.Id);

        side.Usage.Should().BeEquivalentTo(new QuestionUsageView([new ExamReferenceView(draftExam.Id, "Bài tập về nhà")], 1, 1));
        other.Usage.Should().BeEquivalentTo(new QuestionUsageView([], 0, 0));
        side.CreatedByName.Should().NotBeNullOrEmpty();
        status.Should().Be(HttpStatusCode.NoContent, codes);
        (await kit.GetQuestionAsync(extra.Id)).IsActive.Should().BeFalse();
        (await kit.GetQuestionAsync(kept.Id)).IsActive.Should().BeTrue();
        (await kit.FindAsync(word)).Should().BeEmpty();
        (await kit.WithDbAsync(db => db.AuditLogs.SingleAsync(a => a.EntityId == extra.Id && a.Action == "QUESTION_STATUS_CHANGED")))
            .NewValue.Should().Contain(kept.Code);
        (await exams.VersionAsync(draft)).Should().BeEquivalentTo(before);
        (await exams.VersionAsync(published)).Questions.Should().ContainSingle().Which.Content.Should().Contain(word);

        // Cặp đã xử lý xong thì báo 409; bật lại câu thì cặp hiện lại, không cần dò lại
        (await kit.DeactivateAsync(pair, kept.Id)).Should().Be((HttpStatusCode.Conflict, "PAIR_ALREADY_RESOLVED"));
        await kit.SetActiveAsync(extra.Id, true);
        (await kit.FindAsync(word)).Should().ContainSingle().Which.Kind.Should().Be("EXACT");
    }

    /// <summary>AC-24.</summary>
    [Fact]
    public async Task Two_people_cannot_turn_off_both_questions_of_a_pair()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var other = await SimilarPairKit.CreateAsync(factory);
        for (var round = 0; round < 5; round++)
        {
            var word = SimilarPairKit.Word();
            await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
            await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
            await kit.ScanAsync();
            var pair = await kit.DetailAsync((await kit.FindAsync(word)).Single().Id);

            var results = await Task.WhenAll(
                kit.DeactivateAsync(pair, pair.Left.Question.Id), kit.DeactivateAsync(pair, pair.Right.Question.Id, other.Admin));

            results.Select(r => r.Status).Should().BeEquivalentTo([HttpStatusCode.NoContent, HttpStatusCode.Conflict]);
            results.Single(r => r.Status == HttpStatusCode.Conflict).Codes.Should().Be("PAIR_ALREADY_RESOLVED");
            (await kit.WithDbAsync(db => db.Questions.CountAsync(q => q.Content.Contains(word) && q.IsActive))).Should().Be(1);
        }
    }

    /// <summary>QA-01: người sau, màn hình còn cũ, không được làm khác hay ghi đè quyết định của người trước.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_decided_pair_cannot_be_decided_again_from_a_stale_screen(bool grouped)
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var other = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.ScanAsync();
        var pair = await kit.DetailAsync((await kit.FindAsync(word)).Single().Id);
        var (left, right) = (pair.Left.Question.Id, pair.Right.Question.Id);
        _ = grouped ? await kit.GroupAsync(left, right) : await kit.DismissAsync(pair.Id);
        var decidedAt = await DismissedAtAsync();
        factory.Time.Advance(TimeSpan.FromMinutes(1));

        var deactivate = await kit.DeactivateAsync(pair, left, other.Admin);
        var dismiss = await kit.SendAsync(HttpMethod.Post, $"{SimilarPairKit.Pairs}/{pair.Id}/not-duplicate", pair.RowVersions, other.Admin);

        deactivate.Should().Be((HttpStatusCode.Conflict, "PAIR_ALREADY_RESOLVED"));
        dismiss.Should().Be((HttpStatusCode.Conflict, "PAIR_ALREADY_RESOLVED"));
        (await kit.GetQuestionAsync(left)).IsActive.Should().BeTrue();
        (await DismissedAtAsync()).Should().Be(decidedAt);

        // Bỏ quyết định thì xử lý lại được
        _ = grouped ? await kit.LeaveGroupAsync(left) : await kit.SendAsync(HttpMethod.Delete, $"{SimilarPairKit.Pairs}/{pair.Id}/not-duplicate");
        (await kit.DeactivateAsync(pair, left)).Status.Should().Be(HttpStatusCode.NoContent);

        Task<DateTime?> DismissedAtAsync() =>
            kit.WithDbAsync(db => db.QuestionPairs.Where(p => p.Id == pair.Id).Select(p => p.DismissedAt).SingleAsync());
    }

    [Fact]
    public async Task Decisions_need_the_current_row_versions_and_an_existing_pair()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var question = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.ScanAsync();
        var pair = await kit.DetailAsync((await kit.FindAsync(word)).Single().Id);
        var url = $"{SimilarPairKit.Pairs}/{pair.Id}";

        // Đổi tag: rowVersion đổi nhưng cặp vẫn còn
        await kit.UpdateAsync(question.Id, $"Tính {word}", tags: ["moi"]);
        await kit.ScanAsync();
        (await kit.DeactivateAsync(pair, question.Id)).Should().Be((HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT"));
        (await kit.SendAsync(HttpMethod.Post, $"{url}/not-duplicate", pair.RowVersions)).Should().Be((HttpStatusCode.Conflict, "CONCURRENCY_CONFLICT"));
        (await kit.SendAsync(HttpMethod.Post, $"{url}/not-duplicate", new { })).Status.Should().Be(HttpStatusCode.BadRequest);
        (await kit.DeactivateAsync(await kit.DetailAsync(pair.Id), Guid.NewGuid())).Status.Should().Be(HttpStatusCode.BadRequest);

        // Sửa đề thành câu khác hẳn: cặp biến mất
        await kit.UpdateAsync(question.Id, $"Nội dung hoàn toàn khác {SimilarPairKit.Word()}");
        foreach (var id in new[] { pair.Id, Guid.NewGuid() })
        {
            (await kit.SendAsync(HttpMethod.Get, $"{SimilarPairKit.Pairs}/{id}")).Should().Be((HttpStatusCode.NotFound, "SIMILAR_PAIR_NOT_FOUND"));
            (await kit.SendAsync(HttpMethod.Post, $"{SimilarPairKit.Pairs}/{id}/not-duplicate", pair.RowVersions))
                .Should().Be((HttpStatusCode.NotFound, "SIMILAR_PAIR_NOT_FOUND"));
            (await kit.SendAsync(HttpMethod.Delete, $"{SimilarPairKit.Pairs}/{id}/not-duplicate")).Should().Be((HttpStatusCode.NotFound, "SIMILAR_PAIR_NOT_FOUND"));
        }
    }

    /// <summary>AC-25.</summary>
    [Fact]
    public async Task Not_duplicate_holds_until_the_content_changes()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var body = SimilarPairKit.Number($"Tính {word} $1+2$", 3);
        var left = await kit.CreateQuestionAsync(body);
        var right = await kit.CreateQuestionAsync(body);
        await kit.ScanAsync();
        var pairId = (await kit.FindAsync(word)).Single().Id;

        (await kit.DismissAsync(pairId)).Status.Should().Be(HttpStatusCode.NoContent);
        (await kit.FindAsync(word)).Should().BeEmpty();
        (await kit.FindAsync(word, "status=NOT_DUPLICATE")).Should().ContainSingle().Which.Id.Should().Be(pairId);
        (await WarningsAsync(kit, body, left.Id)).Should().BeEmpty("đã xác nhận không trùng thì không cảnh báo khi lưu");
        (await WarningsAsync(kit, body, null)).Should().HaveCount(2, "câu mới thì vẫn cảnh báo");

        // Đổi tag, lời giải rồi dò lại: quyết định còn nguyên
        await kit.UpdateAsync(left.Id, $"Tính {word} $1+2$", 3, tags: ["dai-so"], explanation: "Cộng lại");
        await RescanAsync(kit, left.Id, right.Id);
        (await kit.FindAsync(word)).Should().BeEmpty();
        (await kit.FindAsync(word, "status=NOT_DUPLICATE")).Should().ContainSingle();

        // Sửa đề mà vẫn giống: xét lại
        await kit.UpdateAsync(left.Id, $"Tính {word} $1+3$", 4);
        (await kit.FindAsync(word)).Should().BeEmpty("chưa dò lại");
        await kit.ScanAsync();
        (await kit.FindAsync(word)).Should().ContainSingle().Which.Kind.Should().Be("SAME_FORM");
        (await WarningsAsync(kit, SimilarPairKit.Number($"Tính {word} $1+3$", 4), left.Id)).Should().Equal("SAME_FORM");

        // Sửa về như cũ: quyết định có hiệu lực trở lại
        await kit.UpdateAsync(left.Id, $"Tính {word} $1+2$", 3);
        await kit.ScanAsync();
        (await kit.FindAsync(word)).Should().BeEmpty();

        // Bỏ quyết định
        (await kit.SendAsync(HttpMethod.Delete, $"{SimilarPairKit.Pairs}/{pairId}/not-duplicate")).Status.Should().Be(HttpStatusCode.NoContent);
        (await kit.FindAsync(word)).Should().ContainSingle().Which.Kind.Should().Be("EXACT");
        var actions = await kit.WithDbAsync(db => db.AuditLogs.Where(a => a.EntityId == pairId).OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).Select(a => a.Action).ToListAsync());
        actions.Should().Equal("QUESTION_PAIR_DISMISSED", "QUESTION_PAIR_REOPENED");
    }

    /// <summary>AC-49.</summary>
    [Fact]
    public async Task Changing_only_the_case_reopens_a_dismissed_pair()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var left = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Kiểu gen {word} AA"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Kiểu gen {word} aa"));
        await kit.ScanAsync();
        var pair = (await kit.FindAsync(word)).Should().ContainSingle().Which;
        pair.Kind.Should().Be("CASE_ONLY");
        await kit.DismissAsync(pair.Id);

        await kit.UpdateAsync(left.Id, $"Kiểu gen {word} Aa");
        await kit.ScanAsync();

        (await kit.FindAsync(word)).Should().ContainSingle().Which.Kind.Should().Be("CASE_ONLY");
        (await kit.FindAsync(word, "status=NOT_DUPLICATE")).Should().BeEmpty();
    }

    /// <summary>Quy tắc chuẩn hóa đổi phiên bản thì dấu nội dung đổi, nhưng nội dung không đổi nên quyết định phải còn.</summary>
    [Fact]
    public async Task Decisions_survive_a_new_rule_version()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var left = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        var right = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.ScanAsync();
        await kit.DismissAsync((await kit.FindAsync(word)).Single().Id);
        // Như thể hai câu và quyết định được ghi bằng quy tắc cũ, có dấu khác
        var (oldLeft, oldRight) = (Guid.NewGuid(), Guid.NewGuid());
        await kit.WithDbAsync(async db =>
        {
            foreach (var (id, stamp) in new[] { (left.Id, oldLeft), (right.Id, oldRight) })
            {
                await db.QuestionFingerprints.Where(f => f.QuestionId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(f => f.RuleVersion, 0).SetProperty(f => f.StampHash, stamp));
                await db.QuestionPairs.Where(p => p.LeftQuestionId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.LeftStamp, stamp));
                await db.QuestionPairs.Where(p => p.RightQuestionId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.RightStamp, stamp));
            }

            return 0;
        });

        await kit.ScanAsync();

        (await kit.FindAsync(word)).Should().BeEmpty();
        (await kit.FindAsync(word, "status=NOT_DUPLICATE")).Should().ContainSingle();
    }

    /// <summary>Câu có quá nhiều câu giống: ghi 20 cặp; xử lý bớt thì các cặp còn lại được dò ra.</summary>
    [Fact]
    public async Task Each_question_stores_twenty_pairs_and_the_rest_come_up_later()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var ids = new List<Guid>();
        for (var i = 0; i < 26; i++)
        {
            ids.Add((await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} ${i}+1$", i))).Id);
        }

        await kit.ScanAsync();
        // Câu dò sau cùng chỉ ghi 20 cặp của nó; mọi câu đều có cặp
        var pairs = await kit.WithDbAsync(db => db.QuestionPairs.Where(p => ids.Contains(p.LeftQuestionId)).ToListAsync());
        ids.Should().OnlyContain(id => pairs.Any(p => p.LeftQuestionId == id || p.RightQuestionId == id));
        pairs.Count.Should().BeLessThanOrEqualTo(26 * 20).And.BeGreaterThanOrEqualTo(26 * 20 / 2);

        // Tắt dần 23 câu theo mọi thứ tự: ba câu còn lại phải còn đủ ba cặp
        foreach (var id in ids.Take(23))
        {
            await kit.SetActiveAsync(id, false);
            await kit.ScanAsync();
        }

        (await kit.FindAsync(word)).Should().HaveCount(3);
    }

    /// <summary>Hai câu hình khác nhau, chữ giống hệt: cùng dạng (chỉ ở màn rà, không cảnh báo khi lưu).</summary>
    [Fact]
    public async Task Same_words_with_other_pictures_are_the_same_form_on_the_review_screen_only()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        object Body(Guid image) => SimilarPairKit.Number($"Đọc đồ thị {word} ![](media:{image})");
        await kit.CreateQuestionAsync(Body(await UploadAsync(kit)));
        var other = Body(await UploadAsync(kit));
        (await WarningsAsync(kit, other, null)).Should().BeEmpty();
        await kit.CreateQuestionAsync(other);
        await kit.ScanAsync();

        (await kit.FindAsync(word)).Should().ContainSingle().Which.Should().Match<PairView>(p => p.Kind == "SAME_FORM" && p.ImageCheck == "DIFFERENT");
    }

    /// <summary>Dò cả kho lần đầu có thể mất vài giờ: câu vừa sửa không phải xếp hàng sau các câu cũ (AC-25).</summary>
    [Fact]
    public async Task Recently_edited_questions_are_scanned_first()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            ids.Add((await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word} {i}"))).Id);
        }

        await kit.ScanAsync();
        factory.Time.Advance(TimeSpan.FromMinutes(1));
        await kit.UpdateAsync(ids[1], $"Tính nhanh {word}");
        await kit.WithDbAsync(db => db.QuestionFingerprints.ExecuteUpdateAsync(s => s.SetProperty(f => f.PairsScannedAt, (DateTime?)null)));

        await kit.ScanBatchAsync(1);

        (await kit.WithDbAsync(db => db.QuestionFingerprints.Where(f => f.PairsScannedAt != null).Select(f => f.QuestionId).ToListAsync()))
            .Should().Equal(ids[1]);
        await kit.ScanAsync();
    }

    /// <summary>AC-50: đề chụp ảnh, phương án chỉ ghi A, B, C, D thì chữ giống nhau không nói lên điều gì.</summary>
    [Fact]
    public async Task Picture_only_stems_are_paired_only_when_the_picture_is_the_same()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var categoryId = await kit.CreateCategoryAsync();
        var (first, second) = (await UploadAsync(kit), await UploadAsync(kit));
        object Body(string content, int correct) => new
        {
            content,
            questionType = "SINGLE_CHOICE",
            categoryId,
            options = "ABCD".Select((c, i) => new { content = c.ToString(), isCorrect = i == correct }),
        };
        var original = await kit.CreateQuestionAsync(Body($"![](media:{first})", 0));
        var same = await kit.CreateQuestionAsync(Body($"Câu 5: ![](media:{first})", 0));
        var conflict = await kit.CreateQuestionAsync(Body($"![](media:{first})", 1));
        await kit.CreateQuestionAsync(Body($"![](media:{second})", 0));
        await kit.ScanAsync();

        var pairs = (await kit.ListAsync($"categoryId={categoryId}&pageSize=100&minSimilarity=70")).Items;

        pairs.Should().HaveCount(3);
        pairs.Single(p => p.Joins(original.Id, same.Id)).Kind.Should().Be("EXACT");
        pairs.Single(p => p.Joins(original.Id, conflict.Id)).Kind.Should().Be("ANSWER_CONFLICT");
        pairs.Single(p => p.Joins(same.Id, conflict.Id)).Kind.Should().Be("ANSWER_CONFLICT");
    }

    /// <summary>
    /// AC-52: dọn dữ liệu bằng đúng các lệnh ở docs/09-van-hanh.md mục 5.11 khi lùi về bản trước D-104, bản cũ sửa một câu, rồi
    /// lên lại. Quyết định "không trùng" còn hiệu lực với câu không bị sửa.
    /// </summary>
    [Fact]
    public async Task Decisions_survive_a_rollback_unless_the_old_version_edits_the_question()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var (kept, edited, open) = (SimilarPairKit.Word(), SimilarPairKit.Word(), SimilarPairKit.Word());
        var editedIds = new List<Guid>();
        foreach (var word in new[] { kept, edited, open })
        {
            for (var i = 0; i < 2; i++)
            {
                var question = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
                if (word == edited)
                {
                    editedIds.Add(question.Id);
                }
            }
        }

        await kit.ScanAsync();
        await kit.DismissAsync((await kit.FindAsync(kept)).Single().Id);
        await kit.DismissAsync((await kit.FindAsync(edited)).Single().Id);

        var left = await kit.WithDbAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync(RollbackCleanup());
            // Bản cũ sửa câu mà không biết bảng dữ liệu so trùng
            await db.Questions.Where(q => editedIds.Contains(q.Id)).ExecuteUpdateAsync(s => s.SetProperty(q => q.Content, $"Tính nhanh {edited}"));
            return await db.QuestionPairs.Select(p => new { p.DismissedAt, p.DismissedBy }).ToListAsync();
        });
        await kit.ScanAsync();

        left.Should().NotBeEmpty().And.OnlyContain(p => p.DismissedAt != null && p.DismissedBy == null);
        (await kit.FindAsync(kept)).Should().BeEmpty();
        (await kit.FindAsync(kept, "status=NOT_DUPLICATE")).Should().ContainSingle();
        (await kit.FindAsync(edited)).Should().ContainSingle();
        (await kit.FindAsync(open)).Should().ContainSingle();
    }

    /// <summary>Lấy các câu lệnh từ tài liệu, để tài liệu và test không lệch nhau.</summary>
    private static string RollbackCleanup()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "docs", "09-van-hanh.md")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("Không thấy docs/09-van-hanh.md.");
        }

        var section = File.ReadAllText(Path.Combine(folder.FullName, "docs", "09-van-hanh.md"))
            .Split("### 5.11 ")[1].Split("\n## ")[0].Split("```")[1];
        var statements = System.Text.RegularExpressions.Regex.Matches(section, "-c '([^']+)'").Select(m => m.Groups[1].Value).ToList();
        statements.Should().HaveCount(3);
        return string.Join('\n', statements);
    }

    /// <summary>AC-27: xóa câu, xóa song song, xóa chuyên đề khi có cặp, quyết định và nhóm.</summary>
    [Fact]
    public async Task Questions_with_pairs_decisions_and_groups_can_be_deleted()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var categoryId = await kit.CreateCategoryAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            ids.Add((await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}", 1, i >= 6 ? categoryId : null))).Id);
        }

        await kit.ScanAsync();
        await kit.DismissAsync((await kit.FindAsync(word)).Single(p => p.Joins(ids[0], ids[1])).Id);
        await kit.GroupAsync(ids[1], ids[2]);
        await kit.GroupAsync(ids[7], ids[8]);
        await kit.GroupAsync(ids[5], ids[9]);

        var scanning = kit.ScanBatchAsync(50);
        var deleted = await Task.WhenAll(ids.Take(5).Select(id => kit.SendAsync(HttpMethod.Delete, $"/api/questions/{id}")));
        await scanning;
        var forced = await kit.SendAsync(HttpMethod.Delete, $"/api/question-categories/{categoryId}?force=true");

        deleted.Should().OnlyContain(r => r.Status == HttpStatusCode.NoContent);
        forced.Status.Should().Be(HttpStatusCode.NoContent, forced.Codes);
        (await kit.GetQuestionAsync(ids[5])).IsActive.Should().BeTrue();
        (await kit.GroupOfAsync(ids[5])).Should().BeEquivalentTo(new VariantGroupView(null, 0, []), "câu cùng nhóm đã bị xóa theo chuyên đề");
        (await kit.WithDbAsync(db => db.QuestionPairs.CountAsync(p => ids.Contains(p.LeftQuestionId) || ids.Contains(p.RightQuestionId)))).Should().Be(0);
    }

    /// <summary>AC-28.</summary>
    [Fact]
    public async Task Locked_account_that_dismissed_a_pair_is_still_deleted()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var users = await AttemptTestKit.CreateAsync(factory);
        var (_, userId, _) = await users.CreateStudentAsync();
        var word = SimilarPairKit.Word();
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.ScanAsync();
        var pairId = (await kit.FindAsync(word)).Single().Id;
        await kit.DismissAsync(pairId);
        await kit.Admin.PostJsonAsync<object>("/api/users/bulk-status", new { userIds = new[] { userId }, isActive = false, reason = "Nghỉ" });
        await kit.WithDbAsync(async db =>
        {
            await db.QuestionPairs.Where(p => p.Id == pairId).ExecuteUpdateAsync(s => s.SetProperty(p => p.DismissedBy, userId));
            return await db.Database.ExecuteSqlAsync($"""UPDATE "Users" SET "DeactivatedAt" = now() - interval '100 days' WHERE "Id" = {userId}""");
        });

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ILockedUserCleanupService>().DeleteExpiredAsync(CancellationToken.None);
        }

        (await kit.WithDbAsync(db => db.Users.AnyAsync(u => u.Id == userId))).Should().BeFalse();
        (await kit.FindAsync(word, "status=NOT_DUPLICATE")).Should().ContainSingle("quyết định vẫn còn");
    }

    /// <summary>AC-29.</summary>
    [Fact]
    public async Task Viewers_can_look_but_not_decide()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        var word = SimilarPairKit.Word();
        var question = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        var twin = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.ScanAsync();
        var pair = await kit.DetailAsync((await kit.FindAsync(word)).Single().Id);
        var (viewer, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, await AttemptTestKit.CreateAsync(factory), "Question.View");
        var student = factory.CreateHttpsClient();
        await student.LoginAsync(ApiFactory.StudentUserName, ApiFactory.StudentPassword);
        var url = $"{SimilarPairKit.Pairs}/{pair.Id}";

        string[] reads = [SimilarPairKit.Pairs, $"{SimilarPairKit.Pairs}/status", url, $"/api/questions/{question.Id}/variant-group"];
        foreach (var read in reads)
        {
            (await kit.SendAsync(HttpMethod.Get, read, client: viewer)).Status.Should().Be(HttpStatusCode.OK, read);
            (await kit.SendAsync(HttpMethod.Get, read, client: student)).Status.Should().Be(HttpStatusCode.Forbidden, read);
        }

        foreach (var client in new[] { viewer, student })
        {
            (await kit.DeactivateAsync(pair, question.Id, client)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await kit.SendAsync(HttpMethod.Post, $"{url}/not-duplicate", pair.RowVersions, client)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await kit.SendAsync(HttpMethod.Delete, $"{url}/not-duplicate", client: client)).Status.Should().Be(HttpStatusCode.Forbidden);
            (await kit.SendAsync(HttpMethod.Post, SimilarPairKit.Groups, new { questionIds = new[] { question.Id, twin.Id } }, client))
                .Status.Should().Be(HttpStatusCode.Forbidden);
            (await kit.SendAsync(HttpMethod.Delete, $"/api/questions/{question.Id}/variant-group", client: client)).Status.Should().Be(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Status_reports_the_progress_of_the_scan()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        await kit.ScanAsync();
        var word = SimilarPairKit.Word();
        var before = await ProgressAsync(kit);
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));

        var waiting = await ProgressAsync(kit);
        await kit.ScanAsync();
        var after = await ProgressAsync(kit);

        before.ProcessedQuestions.Should().Be(before.TotalQuestions);
        waiting.Should().Be(before with { TotalQuestions = before.TotalQuestions + 2 });
        after.Should().Be(new PairProgressView(before.TotalQuestions + 2, before.TotalQuestions + 2, before.OpenPairs + 1));
        (await kit.ListAsync("pageSize=1")).TotalCount.Should().Be(after.OpenPairs);
    }

    /// <summary>Câu đang bị sửa thì bỏ qua lượt này; câu giống nó cũng để lại, lượt sau dò tiếp chứ không mất cặp.</summary>
    [Fact]
    public async Task Scan_skips_questions_that_are_being_edited_and_retries_later()
    {
        var kit = await SimilarPairKit.CreateAsync(factory);
        await kit.ScanAsync();
        var word = SimilarPairKit.Word();
        var locked = await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));
        await kit.CreateQuestionAsync(SimilarPairKit.Number($"Tính {word}"));

        var processed = await kit.WithDbAsync(db => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Questions" WHERE "Id" = {locked.Id} FOR UPDATE""");
            return await kit.ScanBatchAsync(50);
        }));

        processed.Should().Be(0);
        (await kit.FindAsync(word)).Should().BeEmpty();
        await kit.ScanAsync();
        (await kit.FindAsync(word)).Should().ContainSingle();
    }

    private static async Task<List<string>> WarningsAsync(SimilarPairKit kit, object body, Guid? questionId)
    {
        var (_, result) = await kit.Admin.PostJsonAsync<DuplicateCheckView>(
            questionId is null ? "/api/questions/duplicate-check" : $"/api/questions/{questionId}/duplicate-check", body);
        return result.Data!.Matches.ConvertAll(m => m.Kind);
    }

    private static async Task RescanAsync(SimilarPairKit kit, params Guid[] ids)
    {
        await kit.WithDbAsync(db => db.QuestionFingerprints.Where(f => ids.Contains(f.QuestionId))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.PairsScannedAt, (DateTime?)null)));
        await kit.ScanAsync();
    }

    private static async Task<PairProgressView> ProgressAsync(SimilarPairKit kit) =>
        (await kit.Admin.GetJsonAsync<PairProgressView>($"{SimilarPairKit.Pairs}/status")).Body.Data!;

    private static async Task<Guid> UploadAsync(SimilarPairKit kit)
    {
        using var file = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Guid.NewGuid().ToByteArray()]);
        file.Headers.ContentType = new("image/png");
        using var form = new MultipartFormDataContent { { file, "file", "hinh.png" } };
        using var response = await kit.Admin.PostAsync(new Uri("/api/media", UriKind.Relative), form);
        var body = JsonSerializer.Deserialize<Envelope<JsonElement>>(await response.Content.ReadAsStringAsync(), ApiClientExtensions.Json)!;
        return body.Data.GetProperty("id").GetGuid();
    }
}
