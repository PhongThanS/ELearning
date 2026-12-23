using ELearning.Application.Questions;
using ELearning.Domain.Enums;

namespace ELearning.UnitTests.Questions;

/// <summary>Định dạng file đề "elearning-exam/1" (docs/02-nghiep-vu.md mục 1.5, D-29).</summary>
public class ExamMarkdownParserTests
{
    private const string Header = "@format: elearning-exam/1\n";

    [Fact]
    public void Sample_file_shipped_to_users_parses_without_issues()
    {
        // Đề mẫu chuyển đủ từ đề Word gốc de-goc-mau.docx: 12 trắc nghiệm, 4 Đúng/Sai, 6 trả lời ngắn, đủ 4 mức độ
        var doc = ExamMarkdownParser.Parse(File.ReadAllText(PublicFile("mau-de-thi.md")));

        doc.FileIssues.Should().BeEmpty();
        doc.Questions.SelectMany(q => q.Issues).Should().BeEmpty();
        doc.Questions.Should().HaveCount(22);
        doc.Questions.Sum(q => q.Score ?? 0).Should().Be(10m);
        doc.Questions.Select(q => q.Input!.Difficulty).Distinct().Should().BeEquivalentTo(
            [QuestionDifficulty.Level1, QuestionDifficulty.Level2, QuestionDifficulty.Level3, QuestionDifficulty.Level4]);
        doc.Questions.Count(q => q.Input!.QuestionType == QuestionType.TrueFalse).Should().Be(4);
        doc.Questions[12].Input!.Options!.Select(o => o.IsCorrect).Should().Equal(true, true, false, true);
        doc.Questions[^1].Input!.CorrectAnswerNumber.Should().Be(0.31m);
    }

    [Fact]
    public void Sample_word_file_becomes_ai_text_with_every_mathtype_formula_in_latex_and_the_picture_names_of_the_import()
    {
        var word = File.ReadAllBytes(PublicFile("de-goc-mau.docx"));
        var result = DocxImageExtractor.ExtractForAi(new MemoryStream(word), "de-goc-mau.docx", 2 * 1024 * 1024)!;
        if (Environment.GetEnvironmentVariable("ELEARNING_DUMP_AI_TEXT") is { Length: > 0 } dump)
        {
            File.WriteAllText(dump, result.Text);
        }

        result.Formulas.Should().Be(363);
        result.UnreadFormulas.Should().Be(0);
        result.Pictures.Should().Be(20);
        result.Text.Should().StartWith("<!-- SClass: đề chuyển từ file Word \"de-goc-mau.docx\"");

        // Hình đặt tên giống hệt bước nhập lấy từ Word, kể cả phần II đánh số tiếp (Câu 14)
        static string Stem(string name) => Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        var extracted = DocxImageExtractor.Extract(new MemoryStream(word), 2 * 1024 * 1024)!;
        ExamMarkdownParser.ImageRefs(result.Text).Select(r => Stem(r.Target))
            .Should().BeEquivalentTo(extracted.Images.Select(i => Stem(i.Name)));

        // Số câu Word tự đánh được in ra; công thức MathType thành LaTeX
        result.Text.Should().Contain("Câu 1:").And.Contain("Câu 14:").And.Contain("Câu 22:");
        result.Text.Should().Contain(@"\overrightarrow{GA}");
        result.Text[result.Text.IndexOf("-->", StringComparison.Ordinal)..].Should().NotContain("[?]");
    }

    [Fact]
    public void Sample_word_file_provides_every_picture_the_sample_md_uses_and_zip_matches_both_files()
    {
        var markdown = File.ReadAllText(PublicFile("mau-de-thi.md"));
        var word = File.ReadAllBytes(PublicFile("de-goc-mau.docx"));
        using var stream = new MemoryStream(word);
        var extracted = DocxImageExtractor.Extract(stream, 2 * 1024 * 1024)!;

        // Tên trong .md ghi .png, hình trong Word là .jpg: giao diện ghép theo tên bỏ đuôi
        static string Stem(string name) => Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
        var used = ExamMarkdownParser.ImageRefs(markdown).Select(r => Stem(r.Target)).ToList();
        used.Should().HaveCount(20).And.BeEquivalentTo(extracted.Images.Select(i => Stem(i.Name)));
        extracted.Skipped.Should().BeEmpty();
        extracted.MathTypeFormulas.Should().Be(363, "đề mẫu gõ công thức bằng MathType — giao diện phải cảnh báo");

        // Nút "Tải đề mẫu" tải file nén: phải đúng hai file hiện tại
        using var zip = System.IO.Compression.ZipFile.OpenRead(PublicFile("de-thi-mau.zip"));
        zip.Entries.Select(e => e.FullName).Should().BeEquivalentTo("mau-de-thi.md", "de-goc-mau.docx");
        foreach (var entry in zip.Entries)
        {
            using var content = new MemoryStream();
            using (var s = entry.Open())
            {
                s.CopyTo(content);
            }

            content.ToArray().Should().Equal(File.ReadAllBytes(PublicFile(entry.FullName)),
                "de-thi-mau.zip phải được tạo lại mỗi khi sửa {0}", entry.FullName);
        }
    }

    [Fact]
    public void Common_ai_slips_are_fixed_instead_of_rejected()
    {
        // Thụt lề trước trường, \( \) / \[ \], "Câu 1." và [MĐ3] sót trong nội dung, "A." lặp trong phương án,
        // "Chọn C" / "(B)" / "Đáp án: 2,5" chép nguyên từ đề
        var doc = ExamMarkdownParser.Parse(Header + """
              @question: 1
              @type: SINGLE_CHOICE
              @score: 0.25
            @content:
            **Câu 1.** [MĐ3] Cho hàm số \(y = x^2\). Tính
            \[
            y'(1)
            \]
              @option A: A. \(1\)
            @option B: B) 2
            @answer: Chọn B
            @explanation:
            Ta có \(y' = 2x\).
            @question: 2
            @type: SINGLE_CHOICE
            @score: 0.25
            @content: Câu 2: Chọn
            @option A: x
            @option B: y
            @answer: (A)
            @question: 3
            @type: NUMBER
            @score: 0.5
            @content: Tính.
            @answer: Đáp án: 2,5
            @question: 4
            @type: TEXT
            @score: 0.5
            @content: Cơ chế tiến hóa?
            @answer: Chọn lọc tự nhiên
            """);

        doc.FileIssues.Should().BeEmpty();
        doc.Questions.SelectMany(q => q.Issues).Should().BeEmpty();
        var q1 = doc.Questions[0].Input!;
        q1.Content.Should().Be("Cho hàm số $y = x^2$. Tính\n$$\ny'(1)\n$$");
        q1.Difficulty.Should().Be(QuestionDifficulty.Level3);
        q1.Options!.Select(o => o.Content).Should().Equal("$1$", "2");
        q1.Options!.Select(o => o.IsCorrect).Should().Equal(false, true);
        q1.Explanation.Should().Be("Ta có $y' = 2x$.");
        doc.Questions[1].Input!.Content.Should().Be("Chọn");
        doc.Questions[1].Input!.Options!.Select(o => o.IsCorrect).Should().Equal(true, false);
        doc.Questions[2].Input!.CorrectAnswerNumber.Should().Be(2.5m);
        doc.Questions[3].Input!.AcceptedAnswers.Should().Equal("Chọn lọc tự nhiên");
    }

    [Fact]
    public void Example_inside_ai_prompt_parses_without_issues()
    {
        const string fence = "```";
        var prompt = File.ReadAllText(PublicFile("prompt-chuyen-de-thi.md")).ReplaceLineEndings("\n");
        var start = prompt.IndexOf(fence + "markdown\n@format:", StringComparison.Ordinal);
        var end = prompt.IndexOf("\n" + fence + "\n", start, StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, "prompt phải có ví dụ hoàn chỉnh trong khối ```markdown");

        var doc = ExamMarkdownParser.Parse(prompt[(start + fence.Length + "markdown\n".Length)..end]);

        doc.FileIssues.Should().BeEmpty();
        doc.Questions.Should().HaveCount(5);
        doc.Questions.SelectMany(q => q.Issues).Should().BeEmpty();
    }

    [Fact]
    public void Topic_code_is_read_per_question_and_from_part_default()
    {
        var doc = ExamMarkdownParser.Parse(Header + "@part: P1\n@type: NUMBER\n@score: 1\n@topic: 10.TVH-01\n\n"
            + "@question: 1\n@content: A\n@answer: 1\n\n"
            + "@question: 2\n@topic:  10.MD-02 \n@content: B\n@answer: 2\n\n"
            + "@question: 3\n@topic:\n@content: C\n@answer: 3\n");

        doc.FileIssues.Should().BeEmpty();
        doc.Questions.SelectMany(q => q.Issues).Should().BeEmpty();
        doc.Questions.Select(q => q.TopicCode).Should().Equal("10.TVH-01", "10.MD-02", null);
    }

    [Fact]
    public void Text_answers_accept_pipe_escaped_from_markdown_table()
    {
        var q = ExamMarkdownParser.Parse(Header + "@question: 1\n@type: TEXT\n@score: 1\n@content: Thủ đô?\n@answer: Hà Nội \\| Ha Noi\n")
            .Questions.Single();

        q.Input!.AcceptedAnswers.Should().Equal("Hà Nội", "Ha Noi");
    }

    [Fact]
    public void Single_choice_keeps_multiline_markdown_latex_and_image()
    {
        var doc = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: SINGLE_CHOICE
            @score: 0,25
            @content:
            Cho $y = \dfrac{1}{x}$.

            ![Hình 1](hinh-1.png)
            @option A: $1$
            @option B: $2$
            @answer: B
            @explanation:
            Dòng 1
            @@ten-dang-nhap bắt đầu bằng @
            """);

        var q = doc.Questions.Single();
        q.Issues.Should().BeEmpty();
        q.Input!.Content.Should().Be("Cho $y = \\dfrac{1}{x}$.\n\n![Hình 1](hinh-1.png)");
        q.Score.Should().Be(0.25m);
        q.Input.ContentFormat.Should().Be(ContentFormat.Markdown);
        q.Input.Options!.Select(o => (o.OptionCode, o.Content, o.IsCorrect)).Should().Equal(("A", "$1$", false), ("B", "$2$", true));
        q.Input.Explanation.Should().Be("Dòng 1\n@ten-dang-nhap bắt đầu bằng @");
        ExamMarkdownParser.ImageRefs(q.Input.Content).Should().ContainSingle(r => r.Target == "hinh-1.png");
    }

    [Fact]
    public void True_false_answers_map_to_statements()
    {
        var q = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: TRUE_FALSE
            @score: 1
            @content: Cho hàm số.
            @statement a: Ý a
            @statement b: Ý b
            @statement c: Ý c
            @statement d: Ý d
            @answer: a=Đúng; b=S, c=đ, d=sai
            """).Questions.Single();

        q.Issues.Should().BeEmpty();
        q.Input!.QuestionType.Should().Be(QuestionType.TrueFalse);
        q.Input.Options!.Select(o => (o.OptionCode, o.IsCorrect)).Should().Equal(("a", true), ("b", false), ("c", true), ("d", false));
    }

    [Fact]
    public void True_false_answer_copied_from_the_answer_table_and_level_tags_are_understood()
    {
        var doc = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: TRUE_FALSE
            @score: 1
            @difficulty: [MĐ2]
            @content: Cho bốn điểm.
            @statement a: Ý a
            @statement b: Ý b
            @statement c: Ý c
            @statement d: Ý d
            @answer: a) Đúng b) Đúng c) Sai d) Đúng
            @question: 2
            @type: NUMBER
            @score: 0.5
            @difficulty: MĐ4
            @content: Tính.
            @answer: 0,31
            @question: 3
            @type: NUMBER
            @score: 0.5
            @difficulty: NB
            @content: Tính.
            @answer: 2
            """);

        doc.Questions.SelectMany(q => q.Issues).Should().BeEmpty();
        doc.Questions[0].Input!.Options!.Select(o => o.IsCorrect).Should().Equal(true, true, false, true);
        doc.Questions.Select(q => q.Input!.Difficulty).Should().Equal(QuestionDifficulty.Level2, QuestionDifficulty.Level4, QuestionDifficulty.Level1);
    }

    [Fact]
    public void Number_and_text_answers()
    {
        var doc = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: NUMBER
            @score: 0.5
            @content: Tính.
            @answer: -2,5
            @tolerance: 0.01
            @question: 2
            @type: TEXT
            @score: 0.5
            @content: Thủ đô?
            @answer: Hà Nội | Ha Noi
            @ignore_accent: yes
            """);

        doc.Questions.SelectMany(q => q.Issues).Should().BeEmpty();
        var number = doc.Questions[0].Input!;
        number.AnswerDataType.Should().Be(AnswerDataType.Number);
        number.CorrectAnswerNumber.Should().Be(-2.5m);
        number.NumericTolerance.Should().Be(0.01m);
        var text = doc.Questions[1].Input!;
        text.AcceptedAnswers.Should().Equal("Hà Nội", "Ha Noi");
        text.IgnoreAccent.Should().BeTrue();
    }

    [Fact]
    public void Part_defaults_apply_until_next_part_and_question_overrides()
    {
        var doc = ExamMarkdownParser.Parse(Header + """
            @part: Phần I
            @type: NUMBER
            @score: 0.5
            @question: 1
            @content: A
            @answer: 1
            @question: 2
            @score: 1
            @content: B
            @answer: 2
            @part: Phần II
            @question: 1
            @content: C
            @answer: 3
            """);

        doc.Questions[0].Score.Should().Be(0.5m);
        doc.Questions[0].Part.Should().Be("Phần I");
        doc.Questions[1].Score.Should().Be(1m);
        doc.Questions[2].Issues.Should().Contain(i => i.Code == "TYPE_REQUIRED", "mặc định của phần trước không áp dụng cho phần sau");
    }

    /// <summary>D-82: điểm theo thang của đề, 0,2 cũng được; file không ghi điểm thì để trống chứ không gán mặc định.</summary>
    [Theory]
    [InlineData("@score: 0.2", 0.2)]
    [InlineData("@score: 0,01", 0.01)]
    [InlineData("@score: 100", 100.0)]
    [InlineData("@score: 0.250", 0.25)]
    [InlineData("@score:", null)]
    [InlineData("@tags: khong-ghi-diem", null)]
    public void Score_follows_the_exam_scale_and_may_be_missing(string line, double? expected)
    {
        var question = ExamMarkdownParser.Parse($"{Header}@question: 1\n@type: NUMBER\n{line}\n@content: A\n@answer: 1\n").Questions.Single();

        question.Issues.Should().BeEmpty();
        question.Score.Should().Be((decimal?)expected);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.125")]
    [InlineData("0.005")]
    [InlineData("100.01")]
    [InlineData("101")]
    [InlineData("một")]
    public void Invalid_score_is_reported_on_its_own_line(string score)
    {
        var question = ExamMarkdownParser.Parse($"{Header}@question: 1\n@type: NUMBER\n@score: {score}\n@content: A\n@answer: 1\n").Questions.Single();

        question.Issues.Should().ContainSingle(i => i.Code == "SCORE_INVALID" && i.Line == 4);
        question.Score.Should().BeNull();
    }

    [Fact]
    public void Mistakes_are_reported_with_line_numbers_instead_of_guessed()
    {
        var doc = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: SINGLE_CHOICE
            @score: 0.25
            @content: Câu hỏi
            @option A: 1
            @option C: 2
            @answer: E
            @question: 2
            @type: TRUE_FALSE
            @score: 1
            @content: Câu 2
            @statement a: x
            @statement b: y
            @answer: a=Đ
            @question: 3
            @type: NUMBER
            @score: 0.5
            @content: Câu 3
            @answer: ?
            @colour: đỏ
            Dòng lạc ngoài trường
            """);

        var q1 = doc.Questions[0].Issues;
        q1.Should().Contain(i => i.Code == "OPTION_ORDER" && i.Line == 7);
        q1.Should().Contain(i => i.Code == "ANSWER_INVALID" && i.Line == 8);
        doc.Questions[1].Issues.Should().Contain(i => i.Code == "ANSWER_INCOMPLETE" && i.Message.Contains('b'));
        doc.Questions[2].Issues.Should().Contain(i => i.Code == "ANSWER_REQUIRED");
        doc.FileIssues.Should().Contain(i => i.Code == "UNKNOWN_FIELD" && i.Line == 21);
    }

    [Fact]
    public void File_must_declare_format()
    {
        var doc = ExamMarkdownParser.Parse("@question: 1\n@type: ESSAY\n@score: 1\n@content: X\n");

        doc.FileIssues.Should().Contain(i => i.Code == "FORMAT_MISSING");
        doc.Questions.Single().Issues.Should().BeEmpty();
    }

    [Fact]
    public void Code_fence_copied_from_ai_chat_is_ignored_but_inner_code_blocks_are_kept()
    {
        const string fence = "```";
        var text = fence + "markdown\n" + Header
            + "@question: 1\n@type: ESSAY\n@score: 1\n@content:\nGiải thích đoạn mã:\n"
            + fence + "python\nprint(1)\n" + fence + "\n" + fence + "\n";

        var doc = ExamMarkdownParser.Parse(text);

        doc.FileIssues.Should().BeEmpty();
        doc.Questions.Single().Input!.Content.Should().Be("Giải thích đoạn mã:\n" + fence + "python\nprint(1)\n" + fence);
    }

    [Fact]
    public void Placeholders_for_unreadable_formulas_block_the_question()
    {
        // Tái hiện: AI không đọc được MathType trong .docx, ghi chỗ trống nhưng file vẫn "hợp lệ 22/22"
        var doc = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: SINGLE_CHOICE
            @score: 0.25
            @content:
            Đường tiệm cận đứng của đồ thị hàm số [công thức không trích xuất được] là
            @option A: [?]
            @option B: $x = -1$
            @answer: B
            @question: 2
            @type: NUMBER
            @score: 0.5
            @content:
            Xem [?](https://example.com) và khoảng $[0; 2]$ là nội dung bình thường.
            @answer: 1
            """);

        var issues = doc.Questions[0].Issues;
        issues.Should().Contain(i => i.Code == "CONTENT_UNREADABLE" && i.Field == "content" && i.Line == 5);
        issues.Should().Contain(i => i.Code == "CONTENT_UNREADABLE" && i.Field == "option" && i.Line == 7);
        doc.Questions[1].Issues.Should().BeEmpty();
    }

    [Fact]
    public void Question_mentioning_a_figure_needs_an_image_line()
    {
        var doc = ExamMarkdownParser.Parse(Header + """
            @part: PHẦN I
            @type: SINGLE_CHOICE
            @score: 0.25
            @question: 3
            @content:
            Cho hàm số $y = f(x)$ có đồ thị như hình vẽ. Giá trị cực đại bằng

            @option A: $3$
            @option B: $2$
            @answer: A
            @question: 4
            @content:
            Cho hàm số có bảng biến thiên như hình bên.
            ![Bảng biến thiên](hinh-p1-c4.png)
            @option A: $1$
            @option B: $2$
            @answer: A
            """);

        doc.Questions[0].Issues.Should().ContainSingle(i => i.Code == "FIGURE_MISSING" && i.Line == 6);
        doc.Questions[1].Issues.Should().BeEmpty();
    }

    [Fact]
    public void Ai_notes_copied_after_the_code_block_are_reported_not_appended_to_last_explanation()
    {
        // Tái hiện: "```", "eof", "### Ghi chú" bị nối vào lời giải câu cuối
        var doc = ExamMarkdownParser.Parse(Header + """
            @question: 1
            @type: NUMBER
            @score: 0.5
            @content: Tính $1 + 1$.
            @answer: 2
            @explanation:
            Ghi chú: cộng hai số.
            ```
            eof

            ### Ghi chú
            1. Ảnh cần cắt: không có.
            """);

        doc.FileIssues.Should().ContainSingle(i => i.Code == "AI_NOTES_INCLUDED" && i.Line == 10);
    }

    [Fact]
    public void Unfinished_ai_answer_is_reported()
    {
        var doc = ExamMarkdownParser.Parse(Header + "@question: 1\n@type: ESSAY\n@score: 1\n@content: Viết đoạn văn.\nTIẾP TỤC Ở PHẦN SAU\n");

        doc.FileIssues.Should().ContainSingle(i => i.Code == "AI_RESPONSE_INCOMPLETE" && i.Line == 6);
    }

    [Fact]
    public void Theory_is_read_as_multiline_and_unreadable_marks_are_reported()
    {
        var ok = ExamMarkdownParser.Parse(Header + "@question: 1\n@type: ESSAY\n@score: 1\n@content: Chứng minh.\n@theory:\nĐịnh lý 1.\n\nĐịnh lý 2.\n@explanation: Giải.\n")
            .Questions.Single();
        var bad = ExamMarkdownParser.Parse(Header + "@question: 1\n@type: ESSAY\n@score: 1\n@content: Chứng minh.\n@theory: Công thức [?]\n")
            .Questions.Single();

        ok.Issues.Should().BeEmpty();
        ok.Input!.TheoryBasis.Should().Be("Định lý 1.\n\nĐịnh lý 2.");
        ok.Input.Explanation.Should().Be("Giải.");
        bad.Issues.Should().ContainSingle(i => i.Code == "CONTENT_UNREADABLE" && i.Field == "theory");
    }

    private static string PublicFile(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "frontend", "elearning-web", "public", "huong-dan", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Không tìm thấy frontend/elearning-web/public/huong-dan/{name}");
    }
}
