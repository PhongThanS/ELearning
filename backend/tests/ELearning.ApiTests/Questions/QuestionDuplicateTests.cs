using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using ClosedXML.Excel;
using ELearning.ApiTests.Exams;
using ELearning.Application.Questions;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Questions;

public sealed record MatchView(string Source, Guid? QuestionId, string? Code, bool? IsActive, int? FileIndex, string Kind, string ImageCheck);

public sealed record DuplicateCheckView(bool Ready, int Total, List<MatchView> Matches);

public sealed record DuplicateMdQuestion(int Index, List<MdIssue> Issues, List<MatchView> Duplicates, int DuplicateTotal);

public sealed record DuplicateMdResult(
    bool Imported, int ValidQuestions, List<DuplicateMdQuestion> Questions, List<string> MissingImages, bool? DuplicateCheckReady, int DuplicateCount);

public sealed record DuplicateRow(int RowNumber, List<MdIssue> Issues, List<MatchView> Duplicates, int DuplicateTotal);

public sealed record DuplicateExcelResult(
    bool Imported, int ValidRows, int ImportedCount, List<DuplicateRow> Rows, bool? DuplicateCheckReady, int DuplicateCount);

/// <summary>
/// Cảnh báo câu trùng khi thêm câu (docs/02-nghiep-vu.md mục 1.7, D-104). Database dùng chung với các test khác nên mỗi test có
/// lời văn riêng (<see cref="Unique"/>).
/// </summary>
[Collection(ApiCollection.Name)]
public class QuestionDuplicateTests(ApiFactory factory)
{
    private const string Check = "/api/questions/duplicate-check";
    private const string ImportMarkdown = "/api/questions/import-markdown";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>AC-02, AC-03, AC-10, AC-11 (phần API).</summary>
    [Fact]
    public async Task Checks_a_new_question_against_the_bank_without_saving()
    {
        var admin = await AdminAsync();
        var stem = Unique("Thủ đô nước nào là Hà Nội?");
        var saved = await CreateAsync(admin, Choice(stem, ("Việt Nam", true), ("Lào", false), ("Thái Lan", false)));

        var exact = await CheckAsync(admin, Choice($"CÂU 7:  {stem}.", ("Thái Lan", false), ("Lào", false), ("Việt Nam.", true)));
        var conflict = await CheckAsync(admin, Choice(stem, ("Việt Nam", false), ("Lào", true), ("Thái Lan", false)));
        var otherOptions = await CheckAsync(admin, Choice(stem, ("Một", true), ("Hai", false)));
        var invalid = await CheckAsync(admin, Choice(stem, ("Việt Nam", true), ("Lào", true)));

        exact.Ready.Should().BeTrue();
        exact.Total.Should().Be(1);
        exact.Matches.Should().Equal(new MatchView("BANK", saved.Id, saved.Code, true, null, "EXACT", "NONE"));
        conflict.Matches.Should().ContainSingle().Which.Kind.Should().Be("ANSWER_CONFLICT");
        otherOptions.Matches.Should().BeEmpty();
        invalid.Should().BeEquivalentTo(new DuplicateCheckView(true, 0, []), "nội dung chưa hợp lệ để API lưu báo lỗi");
        var (_, list) = await admin.GetJsonAsync<Admin.Paged<object>>($"/api/questions?keyword={Uri.EscapeDataString(stem)}");
        list.Data!.TotalCount.Should().Be(1, "kiểm tra không tạo câu");

        // Cảnh báo không chặn: lưu câu trùng vẫn được
        await CreateAsync(admin, Choice(stem, ("Việt Nam", true), ("Lào", false), ("Thái Lan", false)));
    }

    /// <summary>AC-09.</summary>
    [Fact]
    public async Task Reports_same_form_and_puts_exact_and_active_questions_first()
    {
        var admin = await AdminAsync();
        var word = Unique("Giải phương trình");
        var sameForm = new List<QuestionDetail>();
        for (var i = 2; i <= 7; i++)
        {
            sameForm.Add(await CreateAsync(admin, Number($"{word} $x^2-{i}x+1=0$", i)));
        }

        var exact = await CreateAsync(admin, Number($"{word} $x^2+5x-6=0$", 1));
        await admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/questions/{exact.Id}/status", new { isActive = false });
        await admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/questions/{sameForm[0].Id}/status", new { isActive = false });

        var result = await CheckAsync(admin, Number($"{word} $x^{{2}} + 5x - 6 = 0$", 1));

        result.Total.Should().Be(7);
        result.Matches.Should().HaveCount(5, "nêu tối đa 5 câu kèm tổng số");
        result.Matches[0].Should().Be(new MatchView("BANK", exact.Id, exact.Code, false, null, "EXACT", "NONE"), "câu trùng hẳn đứng đầu dù đang tắt");
        result.Matches.Skip(1).Should().OnlyContain(m => m.Kind == "SAME_FORM" && m.IsActive == true);
    }

    /// <summary>AC-44, AC-45, AC-46 khi soạn tay.</summary>
    [Fact]
    public async Task Case_differences_are_reported_as_their_own_kind()
    {
        var admin = await AdminAsync();
        var word = Unique("Tỉ lệ kiểu gen");
        var genotype = await CreateAsync(admin, Choice($"{word} AA là", ("Một phần tư", true), ("Một phần hai", false)));
        var options = await CreateAsync(admin, Choice($"{word} trội", ("AA", true), ("Aa", false), ("aa", false), ("AO", false)));

        var sameAnswer = await CheckAsync(admin, Choice($"{word} Aa là", ("Một phần hai", false), ("Một phần tư", true)));
        var otherAnswer = await CheckAsync(admin, Choice($"{word} Aa là", ("Một phần tư", false), ("Một phần hai", true)));
        var conflict = await CheckAsync(admin, Choice($"{word} trội", ("AA", false), ("Aa", true), ("aa", false), ("AO", false)));

        sameAnswer.Matches.Should().Equal(new MatchView("BANK", genotype.Id, genotype.Code, true, null, "CASE_ONLY", "NONE"));
        otherAnswer.Matches.Should().Equal(sameAnswer.Matches);
        conflict.Matches.Should().ContainSingle().Which.Should().Match<MatchView>(m => m.QuestionId == options.Id && m.Kind == "ANSWER_CONFLICT");
    }

    /// <summary>AC-44 khi nhập file: so với kho, so trong file, và thứ tự giữa các loại.</summary>
    [Fact]
    public async Task Imports_report_case_differences_in_the_bank_and_in_the_file()
    {
        var admin = await AdminAsync();
        var word = Unique("Khối lượng mol của");
        var saved = await CreateAsync(admin, Number($"{word} Co", 59));
        var markdown = Markdown(("NUMBER", $"{word} CO", "28"), ("NUMBER", $"{word} co", "28"), ("NUMBER", $"{word} CO", "29"));

        var (_, preview) = await admin.PostJsonAsync<DuplicateMdResult>(ImportMarkdown, new { markdown, dryRun = true });
        var excel = await ImportExcelAsync(admin, Sheet(["FILL_IN", $"{word} CO", "NUMBER", "28"], ["FILL_IN", $"{word} co", "NUMBER", "28"]), dryRun: true);

        var bank = new MatchView("BANK", saved.Id, saved.Code, true, null, "CASE_ONLY", "NONE");
        preview.Data!.DuplicateCount.Should().Be(3);
        preview.Data.Questions[0].Duplicates.Should().Equal(bank);
        preview.Data.Questions[1].Duplicates.Should().Equal(bank, new MatchView("FILE", null, null, null, 1, "CASE_ONLY", "NONE"));
        preview.Data.Questions[2].Duplicates.Should().Equal(
            new MatchView("FILE", null, null, null, 1, "ANSWER_CONFLICT", "NONE"), bank, new MatchView("FILE", null, null, null, 2, "CASE_ONLY", "NONE"));
        excel.DuplicateCount.Should().Be(2);
        excel.Rows[1].Duplicates.Should().Equal(bank, new MatchView("FILE", null, null, null, 2, "CASE_ONLY", "NONE"));
    }

    /// <summary>AC-47.</summary>
    [Fact]
    public async Task Case_differences_need_the_same_or_an_unknown_image()
    {
        var admin = await AdminAsync();
        var word = Unique("Phả hệ của người mang gen");
        var bytes = UniquePng();
        var (stored, other) = (await UploadAsync(admin, bytes), await UploadAsync(admin, UniquePng()));
        await CreateAsync(admin, Number($"{word} AA ![](media:{stored})", 1));

        var same = await CheckAsync(admin, Number($"{word} Aa ![](media:{stored})", 1));
        var different = await CheckAsync(admin, Number($"{word} Aa ![](media:{other})", 1));
        var (_, pending) = await admin.PostJsonAsync<DuplicateMdResult>(ImportMarkdown, new
        {
            markdown = Markdown(("NUMBER", $"{word} Aa ![](media:pending-1)", "1"), ("NUMBER", $"{word} aa ![](media:pending-2)", "1")),
            dryRun = true,
        });

        same.Matches.Should().ContainSingle().Which.Should().Match<MatchView>(m => m.Kind == "CASE_ONLY" && m.ImageCheck == "SAME");
        different.Matches.Should().BeEmpty();
        pending.Data!.Questions[0].Duplicates.Should().ContainSingle().Which.Should().Match<MatchView>(m => m.Kind == "CASE_ONLY" && m.ImageCheck == "UNKNOWN");
        pending.Data.Questions[1].Duplicates.Should().HaveCount(2).And.OnlyContain(m => m.Kind == "CASE_ONLY" && m.ImageCheck == "UNKNOWN");
    }

    /// <summary>AC-48: dữ liệu theo quy tắc cũ không được dùng để báo, và được tính lại.</summary>
    [Fact]
    public async Task Fingerprints_of_an_older_rule_are_ignored_until_recomputed()
    {
        var admin = await AdminAsync();
        var word = Unique("Quy tắc cũ");
        var upper = await CreateAsync(admin, Number($"{word} AA", 1));
        var ids = new List<Guid> { upper.Id };
        var before = await SnapshotAsync(ids);
        // Như quy tắc 1: "Aa" và "AA" có cùng mã băm nên từng bị báo giống hệt
        var keys = Domain.Questions.QuestionContentKeys.Compute(new Domain.Questions.QuestionData(
            null, $"{word} Aa", Domain.Enums.ContentFormat.Markdown, Domain.Enums.QuestionType.FillIn, Domain.Enums.AnswerDataType.Number, 1, 0,
            false, false, null, [], []));
        await WithDbAsync(db => db.QuestionFingerprints.Where(f => f.QuestionId == upper.Id).ExecuteUpdateAsync(s => s
            .SetProperty(f => f.RuleVersion, 1).SetProperty(f => f.TextHash, keys.TextHash).SetProperty(f => f.ContentHash, keys.ContentHash)));

        var stale = await CheckAsync(admin, Number($"{word} Aa", 1));
        while (await BackfillAsync(100) > 0)
        {
        }

        var fresh = await CheckAsync(admin, Number($"{word} Aa", 1));
        stale.Should().BeEquivalentTo(new DuplicateCheckView(false, 0, []));
        fresh.Ready.Should().BeTrue();
        fresh.Matches.Should().ContainSingle().Which.Kind.Should().Be("CASE_ONLY");
        (await SnapshotAsync(ids)).Should().BeEquivalentTo(before);
    }

    /// <summary>AC-16 và phần "bỏ qua chính câu đang sửa".</summary>
    [Fact]
    public async Task Editing_ignores_the_question_itself_but_reports_the_source_of_a_clone()
    {
        var admin = await AdminAsync();
        var body = Number(Unique("Hai cộng hai bằng"), 4);
        var source = await CreateAsync(admin, body);

        (await CheckAsync(admin, body, source.Id)).Matches.Should().BeEmpty();
        var (_, clone) = await admin.PostJsonAsync<QuestionDetail>($"/api/questions/{source.Id}/clone");

        (await CheckAsync(admin, body, clone.Data!.Id)).Matches.Should().ContainSingle().Which.Code.Should().Be(source.Code);
        var (missing, missingBody) = await admin.PostJsonAsync<DuplicateCheckView>($"/api/questions/{Guid.NewGuid()}/duplicate-check", body);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingBody.Errors.Should().ContainSingle(e => e.Code == "QUESTION_NOT_FOUND");
    }

    /// <summary>AC-07, AC-08.</summary>
    [Fact]
    public async Task Compares_stored_images_by_id()
    {
        var admin = await AdminAsync();
        var stem = Unique("Cho đồ thị như hình vẽ");
        var bytes = UniquePng();
        var (first, again, other) = (await UploadAsync(admin, bytes), await UploadAsync(admin, bytes), await UploadAsync(admin, UniquePng()));
        await CreateAsync(admin, Number($"{stem} ![đồ thị](media:{first}) Số cực trị là", 2));

        var resaved = await CheckAsync(admin, Number($"{stem}  Số cực trị là\n\n![](media:{again})", 2));
        var otherImage = await CheckAsync(admin, Number($"{stem} Số cực trị là ![](media:{other})", 2));
        var noImage = await CheckAsync(admin, Number($"{stem} Số cực trị là", 2));

        resaved.Matches.Should().ContainSingle().Which.Should().Match<MatchView>(m => m.Kind == "EXACT" && m.ImageCheck == "SAME");
        otherImage.Matches.Should().BeEmpty();
        noImage.Matches.Should().BeEmpty();
    }

    /// <summary>AC-17.</summary>
    [Fact]
    public async Task Requires_permission_and_never_returns_question_content()
    {
        var admin = await AdminAsync();
        var body = Choice(Unique("Nội dung kín"), ("Phương án kín", true), ("Khác", false));
        var saved = await CreateAsync(admin, body);
        var student = factory.CreateHttpsClient();
        await student.LoginAsync(ApiFactory.StudentUserName, ApiFactory.StudentPassword);

        (await student.PostJsonAsync<object>(Check, body)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await student.PostJsonAsync<object>($"/api/questions/{saved.Id}/duplicate-check", body)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var (_, raw) = await admin.PostJsonAsync<JsonElement>(Check, body);
        var match = raw.Data.GetProperty("matches")[0];
        match.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("source", "questionId", "code", "isActive", "fileIndex", "kind", "imageCheck");
        raw.Data.GetRawText().Should().NotContain("kín");
    }

    /// <summary>AC-13.</summary>
    [Fact]
    public async Task Markdown_dry_run_warns_about_the_bank_and_the_file_and_still_imports()
    {
        var admin = await AdminAsync();
        var word = Unique("Tính tổng");
        var saved = await CreateAsync(admin, Number($"{word} $1+2$", 3));
        var markdown = Markdown(
            ("NUMBER", $"{word} $1 + 2$", "3"), ("NUMBER", $"{word} $4+5$", "9"), ("NUMBER", $"{word} $4+5$.", "10"), ("NUMBER", Unique("Câu riêng"), "1"));

        var (_, preview) = await admin.PostJsonAsync<DuplicateMdResult>(ImportMarkdown, new { markdown, dryRun = true });
        var (_, imported) = await admin.PostJsonAsync<DuplicateMdResult>(ImportMarkdown, new { markdown, dryRun = false });

        preview.Data!.DuplicateCheckReady.Should().BeTrue();
        preview.Data.ValidQuestions.Should().Be(4);
        preview.Data.Questions.Should().OnlyContain(q => q.Issues.Count == 0, "cảnh báo không phải lỗi");
        preview.Data.DuplicateCount.Should().Be(2, "câu chỉ cùng dạng không tính");
        preview.Data.Questions[0].Duplicates.Should().Equal(new MatchView("BANK", saved.Id, saved.Code, true, null, "EXACT", "NONE"));
        preview.Data.Questions[1].Duplicates.Should().Equal(
            new MatchView("BANK", saved.Id, saved.Code, true, null, "SAME_FORM", "NONE"), new MatchView("FILE", null, null, null, 1, "SAME_FORM", "NONE"));
        preview.Data.Questions[2].Duplicates[0].Should().Be(new MatchView("FILE", null, null, null, 2, "ANSWER_CONFLICT", "NONE"));
        preview.Data.Questions[2].DuplicateTotal.Should().Be(3);
        preview.Data.Questions[3].Duplicates.Should().BeEmpty();

        imported.Data!.Imported.Should().BeTrue();
        imported.Data.Questions.Should().HaveCount(4).And.OnlyContain(q => q.Duplicates.Count == 0 && q.DuplicateTotal == 0);
        imported.Data.DuplicateCheckReady.Should().BeNull("chỉ bản kiểm tra mới so trùng");
    }

    /// <summary>AC-14.</summary>
    [Fact]
    public async Task Markdown_dry_run_compares_pending_images_by_hash()
    {
        var admin = await AdminAsync();
        var stem = Unique("Quan sát hình vẽ");
        var bytes = UniquePng();
        var stored = await UploadAsync(admin, bytes);
        await CreateAsync(admin, Number($"{stem}\n\n![](media:{stored})", 5));
        var markdown = Markdown(("NUMBER", $"{stem} ![Hình](media:pending-Ab12)", "5"));
        var notAttached = Markdown(("NUMBER", $"{stem} ![Hình](hinh-p1-c1.png)", "5"));

        async Task<DuplicateMdQuestion> PreviewAsync(string text, object? hashes) =>
            (await admin.PostJsonAsync<DuplicateMdResult>(ImportMarkdown, new { markdown = text, dryRun = true, pendingImageHashes = hashes }))
                .Body.Data!.Questions.Single();

        var known = await PreviewAsync(markdown, new Dictionary<string, string> { ["pending-Ab12"] = Convert.ToHexString(SHA256.HashData(bytes)) });
        var unseen = await PreviewAsync(markdown, new Dictionary<string, string> { ["pending-Ab12"] = Convert.ToHexString(SHA256.HashData(UniquePng())) });
        var malformed = await PreviewAsync(markdown, new Dictionary<string, string> { ["pending-Ab12"] = "không phải mã băm" });

        known.Duplicates.Should().ContainSingle().Which.Should().Match<MatchView>(m => m.Kind == "EXACT" && m.ImageCheck == "SAME");
        unseen.Duplicates.Should().BeEmpty("ảnh chưa có trong kho thì chắc chắn khác hình");
        foreach (var unknown in new[] { malformed, await PreviewAsync(markdown, null), await PreviewAsync(notAttached, null) })
        {
            unknown.Duplicates.Should().ContainSingle().Which.Should().Match<MatchView>(m => m.Kind == "EXACT" && m.ImageCheck == "UNKNOWN");
        }
    }

    [Fact]
    public async Task Images_inside_one_file_are_compared_by_name_or_hash()
    {
        var admin = await AdminAsync();
        var stem = Unique("Hàm số có đồ thị");
        var markdown = Markdown(
            ("NUMBER", $"{stem} ![](media:pending-1)", "1"),
            ("NUMBER", $"{stem} ![](media:pending-1)", "1"),
            ("NUMBER", $"{stem} ![](media:pending-2)", "1"));
        var (a, b) = (Convert.ToHexStringLower(SHA256.HashData(UniquePng())), Convert.ToHexStringLower(SHA256.HashData(UniquePng())));

        var (_, withoutHashes) = await admin.PostJsonAsync<DuplicateMdResult>(ImportMarkdown, new { markdown, dryRun = true });
        var (_, withHashes) = await admin.PostJsonAsync<DuplicateMdResult>(
            ImportMarkdown, new { markdown, dryRun = true, pendingImageHashes = new Dictionary<string, string> { ["pending-1"] = a, ["pending-2"] = b } });

        withoutHashes.Data!.Questions[1].Duplicates.Should().Equal(new MatchView("FILE", null, null, null, 1, "EXACT", "SAME"));
        withoutHashes.Data.Questions[2].Duplicates.Should().HaveCount(2).And.OnlyContain(m => m.Kind == "EXACT" && m.ImageCheck == "UNKNOWN");
        withHashes.Data!.Questions[1].Duplicates.Should().ContainSingle().Which.ImageCheck.Should().Be("SAME");
        withHashes.Data.Questions[2].Duplicates.Should().BeEmpty();
    }

    /// <summary>AC-15 (phần API): cảnh báo có cả khi mọi dòng hợp lệ; dòng còn lỗi thì chưa so.</summary>
    [Fact]
    public async Task Excel_dry_run_reports_duplicates_by_row_number()
    {
        var admin = await AdminAsync();
        var stem = Unique("Số chẵn nhỏ nhất");
        var saved = await CreateAsync(admin, Number(stem, 2));
        var file = Sheet(["FILL_IN", stem, "NUMBER", "2"], ["FILL_IN", stem + ".", "NUMBER", "2,0"], ["FILL_IN", stem, "NUMBER", "hai"]);
        var valid = Sheet(["FILL_IN", stem, "NUMBER", "2"], ["FILL_IN", Unique("Khác"), "NUMBER", "2"]);

        var withError = await ImportExcelAsync(admin, file, dryRun: true);
        var allValid = await ImportExcelAsync(admin, valid, dryRun: true);
        var imported = await ImportExcelAsync(admin, valid, dryRun: false);

        withError.DuplicateCount.Should().Be(2);
        withError.Rows[1].RowNumber.Should().Be(3);
        withError.Rows[1].Duplicates.Should().Equal(
            new MatchView("BANK", saved.Id, saved.Code, true, null, "EXACT", "NONE"), new MatchView("FILE", null, null, null, 2, "EXACT", "NONE"));
        withError.Rows[2].Issues.Should().NotBeEmpty();
        withError.Rows[2].Duplicates.Should().BeEmpty();
        allValid.Should().Match<DuplicateExcelResult>(r => r.ValidRows == 2 && r.DuplicateCount == 1 && r.DuplicateCheckReady == true);
        imported.Should().Match<DuplicateExcelResult>(r => r.Imported && r.ImportedCount == 2 && r.DuplicateCount == 0 && r.DuplicateCheckReady == null);
    }

    /// <summary>AC-18: tạo, sửa, nhân bản, nhập Markdown, nhập Excel; các câu của seed cũng nằm trong lần đếm cuối.</summary>
    [Fact]
    public async Task Every_way_to_write_a_question_stores_its_fingerprint()
    {
        var admin = await AdminAsync();
        var word = Unique("Đường ghi");
        var created = await CreateAsync(admin, Number($"{word} tạo", 1));
        var (_, clone) = await admin.PostJsonAsync<QuestionDetail>($"/api/questions/{created.Id}/clone");
        await UpdateAsync(admin, clone.Data!, $"{word} sửa");
        await admin.PostJsonAsync<object>(ImportMarkdown, new { markdown = Markdown(("NUMBER", $"{word} markdown", "1")), dryRun = false });
        await ImportExcelAsync(admin, Sheet(["FILL_IN", $"{word} excel", "NUMBER", "1"]), dryRun: false);

        foreach (var way in new[] { "tạo", "sửa", "markdown", "excel" })
        {
            (await CheckAsync(admin, Number($"{word} {way}", 1))).Matches.Should().ContainSingle(way).Which.Kind.Should().Be("EXACT");
        }

        (await WithDbAsync(db => db.Questions.CountAsync(q => q.Fingerprint == null))).Should().Be(0);
    }

    /// <summary>AC-19: câu có từ trước D-104 được tính bù mà không báo nhầm "Câu gốc đã thay đổi" ở bản nháp.</summary>
    [Fact]
    public async Task Backfill_leaves_questions_and_drafts_untouched_and_can_resume()
    {
        var kit = await ExamFileKit.CreateAsync(factory);
        var admin = kit.Admin;
        var word = Unique("Câu cũ");
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            ids.Add((await CreateAsync(admin, Number($"{word} {(char)('a' + i)}", i))).Id);
        }

        var (_, versionUrl) = await kit.CreateDraftAsync();
        await admin.PostJsonAsync<object>($"{versionUrl}/questions", new { questionIds = ids, score = 1 });
        var before = await SnapshotAsync(ids);
        await WithDbAsync(db => db.QuestionFingerprints.Where(f => ids.Take(4).Contains(f.QuestionId)).ExecuteDeleteAsync());
        await WithDbAsync(db => db.QuestionFingerprints.Where(f => f.QuestionId == ids[4])
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.RuleVersion, 0).SetProperty(f => f.TextHash, Guid.Empty)));

        var unready = await CheckAsync(admin, Number($"{word} a", 0));
        var batches = new List<int> { await BackfillAsync(2) };
        var halfway = await CheckAsync(admin, Number($"{word} b", 1));
        for (var processed = await BackfillAsync(2); processed > 0; processed = await BackfillAsync(2))
        {
            batches.Add(processed);
        }

        unready.Ready.Should().BeFalse();
        unready.Matches.Should().BeEmpty();
        halfway.Ready.Should().BeFalse("dừng giữa chừng thì phần đã tính vẫn dùng được");
        halfway.Matches.Should().ContainSingle();
        batches.Should().Equal(2, 2, 1);
        for (var i = 0; i < 5; i++)
        {
            var result = await CheckAsync(admin, Number($"{word} {(char)('a' + i)}", i));
            result.Ready.Should().BeTrue();
            result.Matches.Should().ContainSingle().Which.QuestionId.Should().Be(ids[i]);
        }

        (await SnapshotAsync(ids)).Should().BeEquivalentTo(before, "tính bù không đổi RowVersion và UpdatedAt");
        var (_, version) = await admin.GetJsonAsync<VersionDetail>(versionUrl);
        version.Data!.Questions.Should().HaveCount(5).And.OnlyContain(q => !q.SourceChanged);
    }

    /// <summary>Người dùng lưu câu đúng lúc job đang tính bù câu đó: phải đợi job rồi ghi đè, không lỗi trùng khóa.</summary>
    [Fact]
    public async Task Saving_waits_for_a_running_backfill_of_the_same_question()
    {
        var admin = await AdminAsync();
        var word = Unique("Sửa đồng thời");
        var question = await CreateAsync(admin, Number(word, 1));
        await WithDbAsync(db => db.QuestionFingerprints.Where(f => f.QuestionId == question.Id).ExecuteDeleteAsync());

        var saving = await InTransactionAsync(async db =>
        {
            // Như BackfillAsync nhưng dừng lại trước khi commit
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Questions" WHERE "Id" = {question.Id} FOR SHARE""");
            (await db.Questions.Include(q => q.Fingerprint).SingleAsync(q => q.Id == question.Id)).RefreshFingerprint();
            await db.SaveChangesAsync();
            var update = UpdateAsync(admin, question, $"{word} mới");
            await Task.Delay(500);
            update.IsCompleted.Should().BeFalse();
            return update;
        });

        await saving;
        (await CheckAsync(admin, Number($"{word} mới", 1))).Matches.Should().ContainSingle().Which.QuestionId.Should().Be(question.Id);
    }

    [Fact]
    public async Task Backfill_skips_a_question_that_someone_is_editing()
    {
        var admin = await AdminAsync();
        var question = await CreateAsync(admin, Number(Unique("Đang sửa"), 1));
        await WithDbAsync(db => db.QuestionFingerprints.Where(f => f.QuestionId == question.Id).ExecuteDeleteAsync());

        var whileLocked = await InTransactionAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Questions" WHERE "Id" = {question.Id} FOR UPDATE""");
            return await BackfillAsync(100);
        });

        whileLocked.Should().Be(0);
        (await BackfillAsync(100)).Should().Be(1);
    }

    /// <summary>AC-27 (phần dữ liệu so khớp).</summary>
    [Fact]
    public async Task Deleting_questions_in_parallel_and_deleting_a_category_remove_fingerprints()
    {
        var admin = await AdminAsync();
        var stem = Unique("Xóa song song");
        var (_, category) = await admin.PostJsonAsync<CategoryItem>("/api/question-categories", new { code = ApiClientExtensions.UniqueName("TRUNG-"), name = "Chuyên đề xóa" });
        var ids = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            ids.Add((await CreateAsync(admin, Number(stem, 1, i >= 5 ? category.Data!.Id : null))).Id);
        }

        var responses = await Task.WhenAll(ids.Take(5).Select(id => admin.DeleteAsync(new Uri($"/api/questions/{id}", UriKind.Relative))));
        var unconfirmed = await admin.DeleteAsync(new Uri($"/api/question-categories/{category.Data!.Id}", UriKind.Relative));
        var forced = await admin.DeleteAsync(new Uri($"/api/question-categories/{category.Data.Id}?force=true", UriKind.Relative));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.NoContent);
        unconfirmed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        forced.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await WithDbAsync(db => db.QuestionFingerprints.CountAsync(f => ids.Contains(f.QuestionId)))).Should().Be(0);
        (await WithDbAsync(db => db.Questions.CountAsync(q => ids.Contains(q.Id)))).Should().Be(0);
    }

    // ------------------------------------------------------------------ Dữ liệu và lời gọi dùng chung

    /// <summary>Lời văn không trùng test khác. Chỉ thêm chữ cái: chữ số bị coi là số liệu của đề.</summary>
    private static string Unique(string text) =>
        $"{text} {string.Concat(Guid.NewGuid().ToString("N").Select(c => (char)(char.IsAsciiDigit(c) ? 'g' + (c - '0') : c)))}";

    private static object Number(string content, decimal answer, Guid? categoryId = null) =>
        new { content, contentFormat = "MARKDOWN", questionType = "FILL_IN", answerDataType = "NUMBER", correctAnswerNumber = answer, categoryId };

    private static object Choice(string content, params (string Content, bool IsCorrect)[] options) =>
        new { content, questionType = "SINGLE_CHOICE", options = options.Select(o => new { content = o.Content, isCorrect = o.IsCorrect }) };

    private static string Markdown(params (string Type, string Content, string Answer)[] questions) =>
        "@format: elearning-exam/1\n" + string.Concat(questions.Select((q, i) =>
            string.Create(CultureInfo.InvariantCulture, $"\n@question: {i + 1}\n@type: {q.Type}\n@content: {q.Content}\n@answer: {q.Answer}\n")));

    private static byte[] Sheet(params string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("CauHoi");
        string[][] all = [["Loại", "Nội dung", "Kiểu đáp án", "Đáp án số"], .. rows];
        for (var r = 0; r < all.Length; r++)
        {
            for (var c = 0; c < all[r].Length; c++)
            {
                sheet.Cell(r + 1, c + 1).Value = all[r][c];
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static byte[] UniquePng() => [.. Png, .. Guid.NewGuid().ToByteArray()];

    private async Task<HttpClient> AdminAsync()
    {
        var admin = factory.CreateHttpsClient();
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        return admin;
    }

    private static async Task<QuestionDetail> CreateAsync(HttpClient admin, object body)
    {
        var (response, created) = await admin.PostJsonAsync<QuestionDetail>("/api/questions", body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, ExamFileKit.Codes(created));
        return created.Data!;
    }

    private static async Task<QuestionDetail> UpdateAsync(HttpClient admin, QuestionDetail question, string content)
    {
        var (response, updated) = await admin.SendJsonAsync<QuestionDetail>(
            HttpMethod.Put,
            $"/api/questions/{question.Id}",
            new { content, questionType = "FILL_IN", answerDataType = "NUMBER", correctAnswerNumber = 1, rowVersion = question.RowVersion });
        response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(updated));
        return updated.Data!;
    }

    private static async Task<DuplicateCheckView> CheckAsync(HttpClient admin, object body, Guid? id = null)
    {
        var (response, result) = await admin.PostJsonAsync<DuplicateCheckView>(id is null ? Check : $"/api/questions/{id}/duplicate-check", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(result));
        return result.Data!;
    }

    private static async Task<Guid> UploadAsync(HttpClient admin, byte[] bytes)
    {
        using var response = await PostFileAsync(admin, "/api/media", bytes, "hinh.png", "image/png");
        var body = JsonSerializer.Deserialize<Envelope<JsonElement>>(await response.Content.ReadAsStringAsync(), ApiClientExtensions.Json)!;
        return body.Data.GetProperty("id").GetGuid();
    }

    private static async Task<DuplicateExcelResult> ImportExcelAsync(HttpClient admin, byte[] bytes, bool dryRun)
    {
        using var response = await PostFileAsync(
            admin, $"/api/questions/import?dryRun={(dryRun ? "true" : "false")}", bytes, "cau-hoi.xlsx", "application/octet-stream");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return JsonSerializer.Deserialize<Envelope<DuplicateExcelResult>>(await response.Content.ReadAsStringAsync(), ApiClientExtensions.Json)!.Data!;
    }

    private static async Task<HttpResponseMessage> PostFileAsync(HttpClient client, string url, byte[] bytes, string fileName, string contentType)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return await client.PostAsync(new Uri(url, UriKind.Relative), form);
    }

    private async Task<int> BackfillAsync(int batchSize)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IQuestionFingerprintService>().BackfillAsync(batchSize, CancellationToken.None);
    }

    private Task<List<QuestionState>> SnapshotAsync(List<Guid> ids) =>
        WithDbAsync(db => db.Questions.Where(q => ids.Contains(q.Id))
            .Select(q => new QuestionState(q.Id, Convert.ToBase64String(q.RowVersion), q.UpdatedAt, q.UpdatedBy)).ToListAsync());

    private async Task<T> WithDbAsync<T>(Func<ELearningDbContext, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ELearningDbContext>());
    }

    /// <summary>Transaction giữ mở trong lúc <paramref name="action"/> chạy, để dựng cảnh hai bên cùng ghi.</summary>
    private Task<T> InTransactionAsync<T>(Func<ELearningDbContext, Task<T>> action) =>
        WithDbAsync(db => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var result = await action(db);
            await transaction.CommitAsync();
            return result;
        }));

    private sealed record QuestionState(Guid Id, string RowVersion, DateTime? UpdatedAt, Guid? UpdatedBy);
}
