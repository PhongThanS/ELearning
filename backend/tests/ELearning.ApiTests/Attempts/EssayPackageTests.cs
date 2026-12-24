using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ELearning.ApiTests.Exams;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>Tải bài tự luận về để chữa và xem trước file điểm nạp lại (D-95).</summary>
[Collection(ApiCollection.Name)]
public class EssayPackageTests(ApiFactory factory)
{
    private sealed record Summary(int ItemCount, int ImageCount, long ImageBytes, int PartCount, int QuestionsWithoutAnswerCount, string Guide);

    private sealed record Item(
        Guid AttemptId, Guid AttemptQuestionId, string UserName, string FullName, int AttemptNumber, string QuestionCode, decimal MaxScore,
        decimal? CurrentScore, DateTime? CurrentGradedAt, string? AnswerText, List<AnswerImage> Images);

    private sealed record Graded(string Name, int Page);

    private sealed record Row(
        string Code, string Status, string FileName, int Line, Item? Item, decimal? Score, string? Comment, List<Graded> GradedImages,
        List<string> Errors, List<string> Warnings);

    private sealed record Preview(List<Row> Rows, List<string> UnmatchedImages, List<string> IgnoredFiles);

    private sealed record Media(Guid Id);

    private sealed record Submitted(Guid AttemptId, string UserName, AttemptView View);

    // ----- Dựng dữ liệu và gọi API -----

    private static Task<ExamDetail> ExamAsync(AttemptTestKit kit, params object[] questions) =>
        kit.CreatePublishedExamAsync(reviewPolicy: "NEVER", questions: questions);

    /// <summary>Trả lời theo nội dung câu: chuỗi là bài làm chữ, mảng byte là các ảnh; câu không nêu thì bỏ trống.</summary>
    private static async Task<Submitted> SubmitAsync(
        AttemptTestKit kit, ExamDetail exam, Dictionary<string, object> answers, bool finish = true)
    {
        var (client, _, userName) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(client, exam.Id);
        foreach (var question in attempt.Questions)
        {
            switch (answers.GetValueOrDefault(question.Content))
            {
                case string text:
                    (await AttemptTestKit.SaveAsync(client, attempt, [AttemptTestKit.Merge(new { answerText = text }, question.Id, 1)]))
                        .Response.StatusCode.Should().Be(HttpStatusCode.OK);
                    break;
                case byte[][] images:
                    foreach (var image in images)
                    {
                        (await EssaySubmissionKit.UploadAsync(client, attempt.AttemptId, question.Id, image)).Response.IsSuccessStatusCode.Should().BeTrue();
                    }

                    break;
            }
        }

        if (finish)
        {
            (await client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return new Submitted(attempt.AttemptId, userName, attempt);
    }

    private static string Url(Guid examId, string path) => $"/api/admin/essay-grading/{examId}/{path}";

    private static async Task<Summary> SummaryAsync(HttpClient client, Guid examId, string status = "PENDING")
    {
        var (response, body) = await client.GetJsonAsync<Summary>(Url(examId, $"package/summary?status={status}"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return body.Data!;
    }

    private static async Task<Dictionary<string, byte[]>> DownloadAsync(HttpClient client, ExamDetail exam, string query = "")
    {
        var response = await client.GetAsync(new Uri(Url(exam.Id, $"package?{query}"), UriKind.Relative));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/zip");
        response.Content.Headers.ContentDisposition!.FileName.Should().StartWith($"cham-tu-luan_{exam.Code}_phan-");
        using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync());
        var files = new Dictionary<string, byte[]>();
        foreach (var entry in zip.Entries)
        {
            using var buffer = new MemoryStream();
            await using var stream = await entry.OpenAsync();
            await stream.CopyToAsync(buffer);
            files.Add(entry.FullName, buffer.ToArray());
        }

        return files;
    }

    private static string Text(Dictionary<string, byte[]> files, string name) => Encoding.UTF8.GetString(files[name]);

    private static List<string> Codes(string grading) => [.. Regex.Matches(grading, "^## (.+)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];

    /// <summary>Điền trường của một bài như Claude làm.</summary>
    private static string Fill(string grading, string code, string score, string comment = "")
    {
        var at = grading.IndexOf($"## {code}\n", StringComparison.Ordinal);
        at.Should().BeGreaterThanOrEqualTo(0);
        var target = grading.IndexOf("@score:\n@comment:\n", at, StringComparison.Ordinal);
        return grading[..target] + $"@score: {score}\n@comment: {comment}\n" + grading[(target + "@score:\n@comment:\n".Length)..];
    }

    private static Task<(HttpResponseMessage Response, Envelope<Preview> Body)> PostPreviewAsync(
        HttpClient client, Guid examId, string[] contents, params string[] imageNames) =>
        client.PostJsonAsync<Preview>(
            Url(examId, "import/preview"), new { files = contents.Select((content, i) => new { name = $"f{i + 1}.md", content }), imageNames });

    private static async Task<Preview> PreviewAsync(HttpClient client, Guid examId, string content, params string[] imageNames)
    {
        var (response, body) = await PostPreviewAsync(client, examId, [content], imageNames);
        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Message)));
        return body.Data!;
    }

    private async Task<T> DbAsync<T>(Func<ELearningDbContext, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ELearningDbContext>());
    }

    private static async Task GradeAsync(HttpClient client, Item item, decimal score) =>
        (await client.PostJsonAsync<object>($"/api/admin/attempts/{item.AttemptId}/questions/{item.AttemptQuestionId}/manual-grade", new { score, comment = "tay" }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);

    // ----- Gói tải về -----

    [Fact]
    public async Task Package_has_every_pending_answer_and_nothing_else()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài một", 1.5m), new { content = "Bài hai", questionType = "ESSAY", score = 2 });
        var pages = new[] { EssaySubmissionKit.Jpeg(3000), EssaySubmissionKit.Png };
        var first = await SubmitAsync(kit, exam, new() { ["Bài một"] = pages });
        await SubmitAsync(kit, exam, new() { ["Bài một"] = "Lời giải\n@score: 10", ["Bài hai"] = "abc" });
        await SubmitAsync(kit, exam, []);
        await SubmitAsync(kit, exam, new() { ["Bài hai"] = "đang làm" }, finish: false);
        var cancelled = await SubmitAsync(kit, exam, new() { ["Bài hai"] = "bị hủy" });
        await kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{cancelled.AttemptId}/cancel", new { reason = "Thi hộ" });

        var summary = await SummaryAsync(kit.Admin, exam.Id);
        (summary.ItemCount, summary.ImageCount, summary.ImageBytes, summary.PartCount, summary.QuestionsWithoutAnswerCount)
            .Should().Be((3, 2, 3000 + EssaySubmissionKit.Png.Length, 1, 1));
        var files = await DownloadAsync(kit.Admin, exam);

        var grading = Text(files, "cham-diem.md");
        var codes = Codes(grading);
        codes.Should().HaveCount(3).And.OnlyHaveUniqueItems();
        files.Keys.Should().BeEquivalentTo("HUONG-DAN.md", "de-bai.md", "cham-diem.md", $"anh/{codes[0]}_t1.jpg", $"anh/{codes[0]}_t2.png");
        files[$"anh/{codes[0]}_t1.jpg"].Should().Equal(pages[0], "ảnh chép nguyên");
        Text(files, "HUONG-DAN.md").Should().Be(summary.Guide);
        grading.Should().StartWith($"# elearning-grading/1\n@exam: {exam.Id}\n\n## {codes[0]}\n@question: Q1\n@max: 1.5\n@pages: {codes[0]}_t1.jpg, {codes[0]}_t2.png\n@score:\n@comment:\n");
        grading.Should().Contain("> Lời giải\n> @score: 10\n").And.NotContain("đang làm").And.NotContain("bị hủy");
        Text(files, "de-bai.md").Should().Contain("## Câu Q1 (tối đa 1,5 điểm)").And.Contain("LOIGIAI-MAU")
            .And.Contain("## Câu Q2 (tối đa 2 điểm)").And.Contain("Chưa có đáp án mẫu");

        // AC-02: không có gì nhận ra được học sinh
        foreach (var text in files.Where(f => f.Key.EndsWith(".md", StringComparison.Ordinal)).Select(f => Encoding.UTF8.GetString(f.Value)).Concat(files.Keys))
        {
            text.Should().NotContain(first.UserName).And.NotContain("Học Viên Thi").And.NotContain("@test.vn");
        }

        var audit = await DbAsync(db => db.AuditLogs.SingleAsync(a => a.Action == "ESSAY_GRADING_EXPORTED" && a.EntityId == exam.Id));
        audit.NewValue.Should().Contain("PENDING").And.Contain("\"itemCount\":3").And.Contain("\"imageCount\":2");
    }

    [Fact]
    public async Task Graded_items_are_only_in_the_full_package_and_voided_questions_in_none()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài một"), EssaySubmissionKit.Essay("Bài hai"));
        await SubmitAsync(kit, exam, new() { ["Bài một"] = "a", ["Bài hai"] = "b" });
        var template = Text(await DownloadAsync(kit.Admin, exam), "cham-diem.md");
        var rows = (await PreviewAsync(kit.Admin, exam.Id, template)).Rows;
        await GradeAsync(kit.Admin, rows[0].Item!, 1);

        Codes(Text(await DownloadAsync(kit.Admin, exam), "cham-diem.md")).Should().Equal(rows[1].Code);
        var all = await DownloadAsync(kit.Admin, exam, "status=ALL");
        Codes(Text(all, "cham-diem.md")).Should().Equal(rows.Select(r => r.Code));

        var voided = await DbAsync(db => db.AttemptQuestions.Where(q => q.Id == rows[0].Item!.AttemptQuestionId).Select(q => q.ExamQuestionId).SingleAsync());
        (await kit.Admin.PostJsonAsync<object>(
            $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}/questions/{voided}/void", new { reason = "Đề sai" })).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var rest = await DownloadAsync(kit.Admin, exam, "status=ALL");
        Codes(Text(rest, "cham-diem.md")).Should().Equal(rows[1].Code);
        Text(rest, "de-bai.md").Should().Contain("## Câu Q2").And.NotContain("Q1", "hủy câu không làm đổi mã câu còn lại");
        var after = await PreviewAsync(kit.Admin, exam.Id, Fill(template, rows[0].Code, "1"));
        (after.Rows[0].Status, after.Rows[0].Errors.Single(), after.Rows[1].Status).Should().Be(("ERROR", $"Dòng {after.Rows[0].Line}: Câu đã hủy.", "EMPTY"));

        await GradeAsync(kit.Admin, rows[1].Item!, 1);
        (await SummaryAsync(kit.Admin, exam.Id)).Should().BeEquivalentTo(new { ItemCount = 0, PartCount = 0 });
        foreach (var query in new[] { "", "status=ALL&part=2", "status=ALL&part=0" })
        {
            var (response, body) = await kit.Admin.GetJsonAsync<object>(Url(exam.Id, $"package?{query}"));
            (response.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.UnprocessableEntity, "GRADING_PACKAGE_EMPTY"));
        }
    }

    [Fact]
    public async Task Question_codes_point_to_the_right_text_when_the_exam_is_shuffled()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        string[] contents = ["Câu alpha", "Câu beta", "Câu gamma", "Câu delta", "Câu epsilon"];
        var exam = await ExamAsync(kit, [.. contents.Select(c => EssaySubmissionKit.Essay(c, 1))]);
        await DbAsync(db => db.ExamVersions.Where(v => v.Id == exam.PublishedVersionId).ExecuteUpdateAsync(s => s.SetProperty(v => v.ShuffleQuestions, true)));
        for (var i = 0; i < 3; i++)
        {
            await SubmitAsync(kit, exam, contents.ToDictionary(c => c, c => (object)$"bài làm của {c}."));
        }

        var files = await DownloadAsync(kit.Admin, exam);
        var questions = Regex.Matches(Text(files, "de-bai.md"), @"## Câu (Q\d+) .*\n### Đề bài\n(.+)").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        questions.Values.Should().Equal(contents);
        var items = Regex.Matches(Text(files, "cham-diem.md"), @"@question: (Q\d+)\n@max: 1\n@pages: \n> bài làm của (.+)\.");
        items.Should().HaveCount(15);
        items.Should().OnlyContain(m => questions[m.Groups[1].Value] == m.Groups[2].Value);
    }

    [Fact]
    public async Task Pictures_of_the_exam_are_packed_and_lost_files_are_reported()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        async Task<Guid> UploadAsync()
        {
            using var file = new ByteArrayContent([.. EssaySubmissionKit.Png, .. Guid.NewGuid().ToByteArray()]);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            using var form = new MultipartFormDataContent { { file, "file", "hinh.png" } };
            var response = await kit.Admin.PostAsync(new Uri("/api/media", UriKind.Relative), form);
            return JsonSerializer.Deserialize<Envelope<Media>>(await response.Content.ReadAsStringAsync(), ApiClientExtensions.Json)!.Data!.Id;
        }

        var (inContent, inKey) = (await UploadAsync(), await UploadAsync());
        var content = $"Xem hình ![](media:{inContent})";
        var exam = await ExamAsync(kit, new { content, contentFormat = "MARKDOWN", questionType = "ESSAY", score = 2, explanation = $"Vẽ ![](media:{inKey})" });
        await SubmitAsync(kit, exam, new() { [content] = new[] { EssaySubmissionKit.Jpeg(), EssaySubmissionKit.Jpeg() } });
        var (examPicture, page) = await DbAsync(async db => (
            await db.MediaFiles.Where(m => m.Id == inKey).Select(m => m.Sha256).SingleAsync(),
            await db.AttemptAnswerImages.Where(i => i.DisplayOrder == 2 && db.AttemptAnswers.Any(a => a.Id == i.AttemptAnswerId
                && db.AttemptQuestions.Any(q => q.Id == a.AttemptQuestionId && db.ExamAttempts.Any(t => t.Id == q.AttemptId && t.ExamId == exam.Id))))
                .Select(i => i.StorageKey).SingleAsync()));

        var files = await DownloadAsync(kit.Admin, exam);
        files.Keys.Should().Contain(["hinh-de/Q1-1.png", "hinh-de/Q1-2.png"]);
        Text(files, "de-bai.md").Should().Contain("![](hinh-de/Q1-1.png)").And.Contain("![](hinh-de/Q1-2.png)").And.NotContain("media:");

        File.Delete(Path.Combine(factory.MediaRoot, "answers", page));
        File.Delete(Path.Combine(factory.MediaRoot, examPicture[..2], examPicture));
        files = await DownloadAsync(kit.Admin, exam);
        var code = Codes(Text(files, "cham-diem.md")).Single();
        files.Keys.Should().BeEquivalentTo("HUONG-DAN.md", "de-bai.md", "cham-diem.md", "hinh-de/Q1-1.png", $"anh/{code}_t1.jpg");
        Text(files, "cham-diem.md").Should().Contain($"@pages: {code}_t1.jpg\n@missing: {code}_t2.jpg\n");
        Text(files, "de-bai.md").Should().Contain("Hình không còn trên hệ thống: hinh-de/Q1-2.png");
    }

    [Fact]
    public async Task Large_exports_are_split_without_losing_or_repeating_items()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài"));
        for (var i = 0; i < 3; i++)
        {
            await SubmitAsync(kit, exam, new() { ["Bài"] = new[] { EssaySubmissionKit.Jpeg(9 * 1024 * 1024) } });
        }

        var summary = await SummaryAsync(kit.Admin, exam.Id);
        (summary.PartCount, summary.ItemCount).Should().Be((2, 3));
        var codes = new List<string>();
        for (var part = 1; part <= 2; part++)
        {
            var files = await DownloadAsync(kit.Admin, exam, $"part={part}");
            var partCodes = Codes(Text(files, "cham-diem.md"));
            files.Keys.Where(k => k.StartsWith("anh/", StringComparison.Ordinal)).Should().BeEquivalentTo(partCodes.Select(c => $"anh/{c}_t1.jpg"));
            codes.AddRange(partCodes);
        }

        codes.Should().HaveCount(3).And.OnlyHaveUniqueItems();

        // Server đóng file tạm ngay sau khi gửi xong, có thể chậm hơn client một chút
        static bool TempFilesLeft() => Directory.EnumerateFiles(Path.GetTempPath(), "essay-package-*.zip").Any();
        for (var i = 0; i < 50 && TempFilesLeft(); i++)
        {
            await Task.Delay(100);
        }

        TempFilesLeft().Should().BeFalse("file tạm tự xóa");
    }

    // ----- Xem trước -----

    [Fact]
    public async Task Preview_matches_scores_comments_and_images_without_writing()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài", 1.5m));
        var students = new List<Submitted>();
        for (var i = 0; i < 5; i++)
        {
            students.Add(await SubmitAsync(kit, exam, new() { ["Bài"] = new[] { EssaySubmissionKit.Jpeg() } }));
        }

        var files = await DownloadAsync(kit.Admin, exam);
        var template = Text(files, "cham-diem.md");
        var codes = Codes(template);
        var empty = await PreviewAsync(kit.Admin, exam.Id, template);
        empty.Rows.Should().HaveCount(5).And.OnlyContain(r => r.Status == "EMPTY" && r.Errors.Count == 0 && r.Warnings.Count == 0);
        await GradeAsync(kit.Admin, empty.Rows[1].Item!, 0.5m);

        var filled = Fill(template, codes[0], "1,25", "Đúng (1,0).\nThiếu nghiệm.");
        filled = Fill(filled, codes[1], "1.5");
        filled = Fill(filled, codes[2], "2").Replace("@max: 1.5", "@max: 99", StringComparison.Ordinal);
        filled = Fill(filled, codes[3], "1");
        filled += "\n## 00000000\n@score: 1\n";
        string[] images = [$"da-chua/{codes[0]}_t1-chua.png", $"{codes[3]}_t1.jpg", $"{codes[3].ToLowerInvariant()}_t1.png", "la.jpg", "00000000_t1.jpg"];
        async Task<string> StateAsync() => await DbAsync(async db => JsonSerializer.Serialize(new
        {
            Answers = await db.AttemptAnswers.OrderBy(a => a.Id).Select(a => new { a.Id, a.ManualScore, a.ManualComment, a.ManualGradedAt }).ToListAsync(),
            Audits = await db.AuditLogs.CountAsync(),
        }));
        var before = await StateAsync();

        var preview = await PreviewAsync(kit.Admin, exam.Id, filled, images);

        (await StateAsync()).Should().Be(before, "xem trước không ghi gì");
        preview.Rows.Select(r => (r.Code, r.Status)).Should().Equal(
            (codes[0], "READY"), (codes[1], "ALREADY_GRADED"), (codes[2], "ERROR"), (codes[3], "ERROR"), (codes[4], "EMPTY"), ("00000000", "ERROR"));
        var ready = preview.Rows[0];
        (ready.Score, ready.Comment).Should().Be((1.25m, "Đúng (1,0).\nThiếu nghiệm."));
        var item = ready.Item!;
        (item.UserName, item.FullName, item.AttemptId, item.AttemptNumber, item.MaxScore, item.QuestionCode)
            .Should().Be((students[0].UserName, "Học Viên Thi", students[0].AttemptId, 1, 1.5m, "Q1"));
        (item.CurrentScore, item.CurrentGradedAt, ready.Errors.Count, ready.Warnings.Count).Should().Be((null, null, 0, 0));
        ready.GradedImages.Should().Equal(new Graded(images[0], 1));
        (await factory.CreateHttpsClient().GetAsync(new Uri(item.Images.Single().Url, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (preview.Rows[1].Item!.CurrentScore, preview.Rows[1].Score).Should().Be((0.5m, 1.5m));
        preview.Rows[1].Item!.CurrentGradedAt.Should().NotBeNull();
        preview.Rows[1].Warnings.Should().Equal("Chưa có ảnh đã chữa.");
        var scoreLine = Array.IndexOf(filled.Split('\n'), "@score: 2") + 1;
        preview.Rows[2].Errors.Should().Equal($"Dòng {scoreLine}: Điểm 2 lớn hơn điểm của câu (1,5).");
        preview.Rows[3].Errors.Should().ContainSingle().Which.Should().Contain("trang 1");
        preview.Rows[5].Errors.Should().ContainSingle().Which.Should().Contain("không có trong đề");
        preview.Rows[5].Item.Should().BeNull();
        preview.UnmatchedImages.Should().Equal("la.jpg", "00000000_t1.jpg");
    }

    [Fact]
    public async Task Preview_reads_a_whole_returned_package_and_rejects_files_of_other_exams()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài"));
        await SubmitAsync(kit, exam, new() { ["Bài"] = "x" });
        var other = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài"));
        await SubmitAsync(kit, other, new() { ["Bài"] = "y" });
        var files = await DownloadAsync(kit.Admin, exam);
        var template = Text(files, "cham-diem.md");
        var code = Codes(template).Single();

        // Điểm ở một file, nhận xét ở file khác, kèm cả đề bài và hướng dẫn
        var (_, merged) = await PostPreviewAsync(
            kit.Admin, exam.Id, [Text(files, "HUONG-DAN.md"), Fill(template, code, "3"), Text(files, "de-bai.md"), Fill(template, code, "", "Tốt")]);
        merged.Data!.IgnoredFiles.Should().Equal("f1.md", "f3.md");
        merged.Data.Rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Code = code, Status = "READY", Score = 3m, Comment = "Tốt" });

        async Task ShouldFailAsync(string errorCode, Guid examId, params string[] contents)
        {
            var (response, body) = await PostPreviewAsync(kit.Admin, examId, contents);
            (response.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.BadRequest, errorCode));
        }

        await ShouldFailAsync("GRADING_FILE_WRONG_EXAM", other.Id, template);
        await ShouldFailAsync("GRADING_FILE_WRONG_EXAM", exam.Id, template, Text(await DownloadAsync(kit.Admin, other), "cham-diem.md"));
        await ShouldFailAsync("GRADING_FILE_INVALID", exam.Id);
        await ShouldFailAsync("GRADING_FILE_INVALID", exam.Id, Text(files, "de-bai.md"));
        await ShouldFailAsync("GRADING_FILE_INVALID", exam.Id, template + new string('x', 1024 * 1024));
        await ShouldFailAsync("GRADING_FILE_INVALID", exam.Id, template + string.Concat(Enumerable.Range(0, 500).Select(i => $"## {i:D8}\n")));

        // Mã bài của đề khác dán vào file đúng đề: chỉ là mã lạ
        var foreign = Codes(Text(await DownloadAsync(kit.Admin, other), "cham-diem.md")).Single();
        var row = (await PreviewAsync(kit.Admin, exam.Id, template + $"\n## {foreign}\n@score: 1\n")).Rows[1];
        (row.Status, row.Item).Should().Be(("ERROR", null));
    }

    [Fact]
    public async Task Every_endpoint_needs_the_grading_permission_and_a_real_exam()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await ExamAsync(kit, EssaySubmissionKit.Essay("Bài"));
        await SubmitAsync(kit, exam, new() { ["Bài"] = "x" });
        var (viewer, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.ResultView);
        var (teacher, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Permissions.AttemptGrade);
        var (student, _, _) = await kit.CreateStudentAsync();

        async Task<List<HttpStatusCode>> StatusesAsync(HttpClient client, Guid examId) =>
        [
            (await client.GetAsync(new Uri(Url(examId, "package/summary"), UriKind.Relative))).StatusCode,
            (await client.GetAsync(new Uri(Url(examId, "package"), UriKind.Relative))).StatusCode,
            (await PostPreviewAsync(client, examId, [$"# elearning-grading/1\n@exam: {examId}\n## 00000000\n@score: 1"])).Response.StatusCode,
        ];
        (await StatusesAsync(teacher, exam.Id)).Should().OnlyContain(s => s == HttpStatusCode.OK, "không cần là chủ nhiệm (D-92)");
        (await StatusesAsync(viewer, exam.Id)).Should().OnlyContain(s => s == HttpStatusCode.Forbidden);
        (await StatusesAsync(student, exam.Id)).Should().OnlyContain(s => s == HttpStatusCode.Forbidden);
        (await StatusesAsync(teacher, Guid.CreateVersion7())).Should().OnlyContain(s => s == HttpStatusCode.NotFound);
    }
}
