using System.Diagnostics;
using System.Text;
using ELearning.Domain.Enums;
using ELearning.Domain.Questions;

namespace ELearning.UnitTests.Questions;

/// <summary>Quy tắc nhận câu trùng (docs/02-nghiep-vu.md mục 1.7, D-104).</summary>
public class QuestionContentKeysTests
{
    private const string ImageA = "media:0198a000-0000-7000-8000-00000000000a";
    private const string ImageB = "media:0198a000-0000-7000-8000-00000000000b";

    /// <summary>AC-01, bảng "phải coi là giống" và các cách viết tương đương của N1–N9.</summary>
    [Theory]
    [InlineData("Tính  tổng S.", "Tính tổng S")]
    [InlineData("CÂU 5: Tính S", "Tính S")]
    [InlineData("Ha\u0300 No\u0323\u0302i la\u0300 gi\u0300", "Câu 5: Hà Nội là gì?")]
    [InlineData(@"$\dfrac{1}{2} x^{2}$", @"$\frac12x^2$")]
    [InlineData("$3{,}5$", "3,5")]
    [InlineData("![hình 1](" + ImageA + ") Tính AB", "Tính AB\n\n![](" + ImageA + ")")]
    [InlineData("Có $5$ học sinh", "Có 5 học sinh")]
    [InlineData("**Câu 12:** Tính $x$ .", "Tính $x$")]
    [InlineData("Bài 3. Tìm x", "Tìm x")]
    [InlineData("Nhiệt độ −5 độ", "Nhiệt độ -5 độ")]
    [InlineData("Từ \u201Cđẹp\u201D là", "Từ \"đẹp\" là")]
    [InlineData("Tính\u00A0tổng\u200B S\r\nbiết", "Tính tổng S biết")]
    [InlineData(@"\(x\le 1\)", @"$x \leq 1$")]
    [InlineData(@"\[a \neq b\]", "$$a\\ne b$$")]
    [InlineData(@"$\left( x\,;\,y \right)$", "$(x;y)$")]
    [InlineData(@"$\displaystyle\sin x \quad$", @"$\sin  x$")]
    [InlineData(@"$x^{\alpha}$", @"$x^\alpha$")]
    [InlineData(@"$\text{nếu  x}$", @"$\text{nếu x}$")]
    [InlineData("Xem\n```\nint a;  \n```", "Xem\n```\nint a;\n```")]
    public void Equivalent_stems_share_hashes(string left, string right)
    {
        var (a, b) = (Keys(Essay(left)), Keys(Essay(right)));

        a.StemHash.Should().Be(b.StemHash);
        a.ContentHash.Should().Be(b.ContentHash);
    }

    /// <summary>AC-01, bảng "phải coi là khác" và các khác biệt có nghĩa.</summary>
    [Theory]
    [InlineData("$A$", "$a$")]
    [InlineData("$x+1$", "$x-1$")]
    [InlineData("$-5$", "$5$")]
    [InlineData("$(1;2)$", "$[1;2]$")]
    [InlineData("$x^{12}$", "$x^12$")]
    [InlineData("5!", "5")]
    [InlineData("(3,5)", "(3.5)")]
    [InlineData("bò", "bỏ")]
    [InlineData(@"$\sin x$", @"$\sinx$")]
    [InlineData("$a_1$", "$a1$")]
    [InlineData(@"$a\cdot b$", @"$a\times b$")]
    [InlineData("$(1;2)$", "$(12)$")]
    [InlineData("Bài 3.5 nói gì", "5 nói gì")]
    [InlineData("In ra `Main`", "In ra `main`")]
    [InlineData("```\nif x:\n  y\n```", "```\nif x:\ny\n```")]
    public void Meaningful_differences_change_the_hash(string left, string right) =>
        Keys(Essay(left)).StemHash.Should().NotBe(Keys(Essay(right)).StemHash);

    [Fact]
    public void Options_made_only_of_punctuation_stay_different()
    {
        var comma = Choice("Chọn dấu câu", (",", true), (".", false));
        var dot = Choice("Chọn dấu câu", (",", false), (".", true));

        Kind(comma, dot).Should().Be(QuestionMatchKind.AnswerConflict);
    }

    /// <summary>AC-02, AC-03: không xét thứ tự và chữ cái của phương án, đáp án tính theo nội dung.</summary>
    [Fact]
    public void Shuffled_options_are_exact_unless_the_correct_content_differs()
    {
        var original = Choice("Thủ đô?", ("Hà Nội", true), ("Huế", false), ("Đà Nẵng", false));

        Kind(original, Choice("Thủ đô?", ("Đà Nẵng.", false), ("Huế", false), ("Hà  Nội", true))).Should().Be(QuestionMatchKind.Exact);
        Kind(original, Choice("Thủ đô?", ("Đà Nẵng", false), ("Huế", true), ("Hà Nội", false))).Should().Be(QuestionMatchKind.AnswerConflict);
        Kind(original, Choice("Thủ đô?", ("Hà Nội", true), ("Huế", false), ("Vinh", false))).Should().BeNull();
    }

    /// <summary>AC-44, AC-46: khác hoa thường của lời văn là loại riêng, không phải giống hệt hay "cùng dạng".</summary>
    [Theory]
    [InlineData("Kiểu gen AA", "Kiểu gen Aa")]
    [InlineData("Khối lượng của Co là $x$", "Khối lượng của CO là $x$")]
    [InlineData("Tính tổng S", "tính tổng s")]
    public void Stems_that_differ_only_in_case_are_case_only(string left, string right)
    {
        Kind(Essay(left), Essay(right)).Should().Be(QuestionMatchKind.CaseOnly);
        Keys(Essay(left)).StemHash.Should().Be(Keys(Essay(right)).StemHash, "nếu khác thì thành cùng dạng, khác số liệu");
        Kind(Choice(left, ("Một", true), ("Hai", false)), Choice(right, ("Một", false), ("Hai", true)))
            .Should().Be(QuestionMatchKind.CaseOnly, "không xét đáp án");
    }

    [Theory]
    [InlineData("$A$", "$a$")]
    [InlineData("In ra `Main`", "In ra `main`")]
    public void Case_inside_formulas_and_code_is_never_ignored(string left, string right) =>
        Keys(Essay(left)).FoldedTextHash.Should().NotBe(Keys(Essay(right)).FoldedTextHash);

    /// <summary>AC-45, và phương án chỉ khác hoa thường được xếp lại đúng thứ tự.</summary>
    [Fact]
    public void Options_are_compared_with_their_case()
    {
        const string stem = "Kiểu gen đồng hợp trội là";
        var original = Choice(stem, ("AA", true), ("Aa", false), ("aa", false), ("AO", false));

        Kind(original, Choice(stem, ("AO", false), ("aa", false), ("Aa", false), ("AA", true))).Should().Be(QuestionMatchKind.Exact);
        Kind(original, Choice(stem, ("AA", false), ("Aa", true), ("aa", false), ("AO", false))).Should().Be(QuestionMatchKind.AnswerConflict);
        Kind(Choice(stem, ("AA", true), ("Ab", false)), Choice(stem, ("Ab", false), ("aa", true)))
            .Should().Be(QuestionMatchKind.CaseOnly, "thứ tự theo chữ hoa khác thứ tự theo chữ thường");
        Kind(Choice(stem, ("Bb", false), ("AA", false), ("Cả A và B", true)), Choice(stem, ("AA", false), ("bb", false), ("Cả A và B", true)))
            .Should().BeNull("phương án nhắc nhau thì phải giống cả thứ tự");
    }

    /// <summary>AC-47 (phần khác hình).</summary>
    [Fact]
    public void Case_only_needs_the_same_images()
    {
        Kind(Essay($"Kiểu gen AA ![]({ImageA})"), Essay($"Kiểu gen Aa ![]({ImageA})")).Should().Be(QuestionMatchKind.CaseOnly);
        Kind(Essay($"Kiểu gen AA ![]({ImageA})"), Essay($"Kiểu gen Aa ![]({ImageB})")).Should().BeNull();
        Kind(Essay($"Kiểu gen AA ![]({ImageA})"), Essay("Kiểu gen Aa")).Should().BeNull();
    }

    /// <summary>AC-04.</summary>
    [Theory]
    [InlineData("Cả A và B")]
    [InlineData("Chỉ B, C")]
    [InlineData("Đáp án A đúng")]
    [InlineData("Các phương án trên")]
    [InlineData("Cả ba phương án trên")]
    [InlineData("Cả $A$ và $B$")]
    public void Options_that_mention_other_options_must_keep_their_order(string reference)
    {
        var original = Choice("Chọn", ("Một", false), ("Hai", false), (reference, true));

        Kind(original, Choice("Chọn", ("Một", false), ("Hai", false), (reference, true))).Should().Be(QuestionMatchKind.Exact);
        Kind(original, Choice("Chọn", ("Hai", false), ("Một", false), (reference, true))).Should().BeNull();
    }

    [Theory]
    [InlineData("$(a;b)$")]
    [InlineData("$a, b$ dương")]
    [InlineData("Tất cả các số thực")]
    [InlineData("Cả nước")]
    public void Ordinary_options_do_not_count_as_mentions(string option) =>
        Kind(Choice("Chọn", ("Một", true), (option, false)), Choice("Chọn", (option, false), ("Một", true))).Should().Be(QuestionMatchKind.Exact);

    /// <summary>AC-05.</summary>
    [Fact]
    public void True_false_compares_each_statement()
    {
        var original = TrueFalse(("Hai chẵn", true), ("Ba chẵn", false), ("Bốn chẵn", true));

        Kind(original, TrueFalse(("Bốn chẵn", true), ("Hai chẵn", true), ("Ba chẵn", false))).Should().Be(QuestionMatchKind.Exact);
        Kind(original, TrueFalse(("Hai chẵn", true), ("Ba chẵn", true), ("Bốn chẵn", true))).Should().Be(QuestionMatchKind.AnswerConflict);
    }

    /// <summary>AC-06.</summary>
    [Fact]
    public void Fill_in_and_essay_answers_are_compared_by_value()
    {
        Kind(Number(3.5m, 0), Number(3.50m, 0.00m)).Should().Be(QuestionMatchKind.Exact);
        Kind(Number(3.5m, 0), Number(3.5m, 0.1m)).Should().Be(QuestionMatchKind.AnswerConflict);
        Kind(Number(0.00000000004m, 0), Number(-0.0m, 0)).Should().Be(QuestionMatchKind.Exact, "database chỉ giữ 10 chữ số thập phân");

        Kind(Text(false, "Hà Nội", "HN"), Text(false, "hn", "hà  nội")).Should().Be(QuestionMatchKind.Exact);
        Kind(Text(false, "Hà Nội"), Text(false, "Hà Nội", "HN")).Should().Be(QuestionMatchKind.AnswerConflict);
        Kind(Text(false, "Hà Nội"), Text(true, "Hà Nội")).Should().Be(QuestionMatchKind.AnswerConflict);
        Kind(Text(false, "3.5"), Number(3.5m, 0)).Should().Be(QuestionMatchKind.AnswerConflict);

        Kind(Essay("Chứng minh") with { Explanation = "Cách 1" }, Essay("Chứng minh") with { Explanation = "Cách 2" })
            .Should().Be(QuestionMatchKind.Exact);
    }

    [Fact]
    public void Different_question_types_never_match()
    {
        var essay = Keys(Essay("Tính 2"));
        var number = Keys(Number(1, 0) with { Content = "Tính 2" });

        number.StemHash.Should().NotBe(essay.StemHash);
        number.FormHash.Should().NotBe(essay.FormHash);
    }

    /// <summary>AC-07, AC-08: hình so theo mã; vị trí trong đề, mô tả và hình lặp lại không tính.</summary>
    [Fact]
    public void Images_are_compared_by_id_not_by_position()
    {
        var middle = Essay($"Cho hình\n![đồ thị]({ImageA})\nTính AB. Xem lại ![]({ImageA})");
        var resaved = Essay($"Cho hình\n\nTính AB. Xem lại\n\n![]({ImageA})");
        var other = Essay($"Cho hình\n\nTính AB. Xem lại\n\n![]({ImageB})");
        var without = Essay("Cho hình Tính AB. Xem lại");

        Kind(middle, resaved).Should().Be(QuestionMatchKind.Exact);
        Kind(middle, other).Should().BeNull();
        Kind(middle, without).Should().BeNull();
        Keys(middle).TextHash.Should().Be(Keys(other).TextHash).And.Be(Keys(without).TextHash);
        (Keys(middle).ImageHash == Keys(resaved).ImageHash).Should().BeTrue();
        (Keys(middle).ImageHash == Keys(other).ImageHash).Should().BeFalse();
        Keys(without).ImageHash.Should().BeNull();
    }

    [Fact]
    public void Option_images_belong_to_their_option()
    {
        var original = Choice("Đồ thị nào?", ($"![]({ImageA})", true), ($"![]({ImageB})", false));

        Kind(original, Choice("Đồ thị nào?", ($"![]({ImageB})", false), ($"![]({ImageA})", true))).Should().Be(QuestionMatchKind.Exact);
        Kind(original, Choice("Đồ thị nào?", ($"![]({ImageA})", false), ($"![]({ImageB})", true))).Should().Be(QuestionMatchKind.AnswerConflict);
        Kind(Choice("Ghép", ($"Một ![]({ImageA})", true), ($"Hai ![]({ImageB})", false)), Choice("Ghép", ($"Một ![]({ImageB})", true), ($"Hai ![]({ImageA})", false)))
            .Should().BeNull("hình đổi chỗ giữa hai phương án là câu khác");
    }

    [Fact]
    public void Images_that_are_not_stored_yet_are_unknown()
    {
        var pending = Keys(Choice("Xem ![](hinh-1.png)", ("Một", true), ("Hai ![](media:pending-1)", false)));

        pending.Should().Match<QuestionContentKeys>(k => k.HasUnknownImage && k.HasUnknownOptionImage && k.ImageCount == 2);
        Keys(Essay($"Xem ![]({ImageA})")).HasUnknownImage.Should().BeFalse();
    }

    /// <summary>AC-09.</summary>
    [Theory]
    [InlineData("Giải $x^2-3x+2=0$", "Giải $x^2+5x-6=0$", true)]
    [InlineData(@"Tính $\frac12+\frac{3}{4}$", @"Tính $\dfrac{10}{3}-\frac{7}{25}$", true)]
    [InlineData("Lớp có $30$ học sinh, 12 nữ", "Lớp có 45 học sinh, 20 nữ", true)]
    [InlineData("Tính $3{,}5x$", "Tính $12x$", true)]
    [InlineData("Dân số 1.200.000 người", "Dân số 950 người", true)]
    [InlineData("Tính $2x$", @"Tính $\sin y$", false)]
    [InlineData("Tính $2x$", "Tính $2y$", false)]
    [InlineData("Tính 2a", "Tìm 3a", false)]
    [InlineData("Mệnh đề nào sau đây đúng?", "Mệnh đề nào sau đây đúng?", false)]
    [InlineData("![](" + ImageA + ")", "![](" + ImageB + ")", false)]
    public void Same_form_ignores_numbers_and_signs(string left, string right, bool expected)
    {
        var (a, b) = (Keys(Essay(left)), Keys(Essay(right)));

        (a.FormHash == b.FormHash && a.StemHash != b.StemHash).Should().Be(expected);
    }

    /// <summary>AC-10.</summary>
    [Fact]
    public void Same_stem_with_other_options_is_not_a_match()
    {
        const string stem = "Mệnh đề nào sau đây đúng?";

        Kind(Choice(stem, ("Hai là số nguyên tố", true), ("Bốn là số nguyên tố", false)), Choice(stem, ("$1<2$", true), ("$2<1$", false)))
            .Should().BeNull();
    }

    [Fact]
    public void Classification_and_solutions_are_not_compared()
    {
        var original = Choice("Chọn", ("Một", true), ("Hai", false));
        var other = original with
        {
            CategoryId = Guid.NewGuid(),
            Difficulty = QuestionDifficulty.Level3,
            Tags = ["đại số"],
            Explanation = "Vì",
            TheoryBasis = "Gợi ý",
            ContentFormat = ContentFormat.Markdown,
        };

        Keys(other).Should().Be(Keys(original));
    }

    /// <summary>B5: LaTeX sai cú pháp, thiếu dấu đóng và đề dài nhất không lỗi, không chậm.</summary>
    [Theory]
    [InlineData("$x + 1")]
    [InlineData("\\(a \\[b $$c `d ```e")]
    [InlineData("$}{x^{$ {{{ $\\$ \\text{abc$ \\")]
    [InlineData("$\\frac{1}{$ và $$")]
    [InlineData("****")]
    public void Broken_markup_is_compared_as_text(string content)
    {
        Keys(Essay(content)).Should().Be(Keys(Essay(content + " ")));
        Keys(Essay(content)).StemHash.Should().NotBe(Keys(Essay(content + " thêm")).StemHash);
    }

    [Theory]
    [InlineData("\\(")]
    [InlineData("{")]
    [InlineData("** ")]
    [InlineData("$x$ ")]
    [InlineData("![")]
    [InlineData("`` ` ")]
    [InlineData("$\\text{")]
    [InlineData("1,")]
    public void Longest_content_is_processed_quickly(string unit)
    {
        var content = new StringBuilder().Insert(0, unit, 10_000 / unit.Length).ToString();
        Keys(Essay("khởi động"));

        var timer = Stopwatch.StartNew();
        Keys(Essay(content));

        timer.ElapsedMilliseconds.Should().BeLessThan(1_000);
    }

    [Fact]
    public void Question_keeps_its_fingerprint_in_step_with_its_content()
    {
        var question = Question.Create("Q1", Choice("Chọn", ("Một", true), ("Hai", false)), Guid.NewGuid(), DateTime.UnixEpoch);
        question.Fingerprint!.ContentHash.Should().Be(Keys(question.ToData()).ContentHash);
        question.Fingerprint.RuleVersion.Should().Be(QuestionFingerprint.CurrentRuleVersion);
        var fingerprint = question.Fingerprint;

        question.Update(Essay("Đề mới"), Guid.NewGuid(), DateTime.UnixEpoch);

        question.Fingerprint.Should().BeSameAs(fingerprint, "sửa tại chỗ để EF không chèn dòng thứ hai");
        question.Fingerprint!.StemHash.Should().Be(Keys(Essay("Đề mới")).StemHash);
        question.Clone("Q2", Guid.NewGuid(), DateTime.UnixEpoch).Fingerprint!.ContentHash.Should().Be(fingerprint.ContentHash);
    }

    /// <summary>Cùng dạng cách b (màn rà): cùng lời văn từ 10 từ trở lên, chỉ khác công thức.</summary>
    [Theory]
    [InlineData("Tìm tất cả các giá trị của tham số để hàm số $y=x^3$ đồng biến", "Tìm tất cả các giá trị của tham số để hàm số $y=\\sin x$ đồng biến", true)]
    [InlineData("Tìm tất cả các giá trị của tham số để hàm số $y$ đồng biến", "Tìm tất cả các giá trị của tham số để hàm số $y$ nghịch biến", false)]
    [InlineData("Tính tích phân $I$", "Tính tích phân $J$", false)]
    [InlineData("Tìm tất cả các giá trị của tham số để hàm số đồng biến", "Tìm tất cả các giá trị của tham số để hàm số đồng biến", false)]
    public void Outline_ignores_formulas_only_when_the_prose_is_long_enough(string left, string right, bool expected)
    {
        var (a, b) = (Keys(Essay(left)), Keys(Essay(right)));

        (a.OutlineHash is not null && a.OutlineHash == b.OutlineHash).Should().Be(expected);
    }

    /// <summary>AC-21: pg_trgm bỏ qua ký hiệu nên phép toán phải thành từ, nếu không "x+1" và "x-1" giống nhau 100%.</summary>
    [Theory]
    [InlineData("Tính $x+1$", "Tính $x-1$")]
    [InlineData("Tính $x<1$", "Tính $x>1$")]
    [InlineData("Tính $[1;2]$", "Tính $(1;2)$")]
    [InlineData("Tính 5!", "Tính 5")]
    [InlineData("Tính $a\\cdot b$", "Tính $a\\times b$")]
    [InlineData("Từ bò", "Từ bỏ")]
    public void Compare_text_keeps_operators(string left, string right) =>
        Keys(Essay(left)).CompareText.Should().NotBe(Keys(Essay(right)).CompareText);

    [Fact]
    public void Compare_text_holds_the_options_and_is_empty_for_pictures()
    {
        Keys(Choice("Chọn", ("Một", true), ("Hai", false))).CompareText.Should().Be(Keys(Choice("CÂU 3: chọn", ("Hai", true), ("Một", false))).CompareText);
        Keys(Choice("Chọn", ("Một", true), ("Hai", false))).CompareText.Should().Contain("hai").And.Contain("một");
        Keys(Essay("![](" + ImageA + ")")).CompareText.Should().BeEmpty();
        Keys(Choice("Câu 5: ![](" + ImageA + ")", ("A", true), ("B", false))).CompareText.Should().BeEmpty("AC-50: phương án không thay được đề");
        Keys(Choice("$x+1$ ![](" + ImageA + ")", ("A", true), ("B", false))).CompareText.Should().NotBeEmpty();
    }

    /// <summary>AC-25, AC-49: dấu nội dung của quyết định "không trùng".</summary>
    [Fact]
    public void Stamp_changes_with_content_and_answer_but_not_with_classification()
    {
        var original = Choice("Kiểu gen AA", ("Một", true), ("Hai", false));
        var stamp = Keys(original).StampHash;

        Keys(original with { Tags = ["sinh"], Explanation = "Vì", Difficulty = QuestionDifficulty.Level2 }).StampHash.Should().Be(stamp);
        Keys(Choice("Kiểu gen Aa", ("Một", true), ("Hai", false))).StampHash.Should().NotBe(stamp);
        Keys(Choice("Kiểu gen AA", ("Một", false), ("Hai", true))).StampHash.Should().NotBe(stamp);
        Keys(Choice("Kiểu gen AA ![](" + ImageA + ")", ("Một", true), ("Hai", false))).StampHash.Should().NotBe(stamp);
    }

    private static QuestionMatchKind? Kind(QuestionData left, QuestionData right)
    {
        var (a, b) = (Keys(left), Keys(right));
        return a.TextHash != b.TextHash && a.FoldedTextHash == b.FoldedTextHash && a.ImageCount == b.ImageCount && a.ImageHash == b.ImageHash
            ? QuestionMatchKind.CaseOnly
            : a.ContentHash != b.ContentHash ? null
            : a.AnswerHash == b.AnswerHash ? QuestionMatchKind.Exact : QuestionMatchKind.AnswerConflict;
    }

    private static QuestionContentKeys Keys(QuestionData data) => QuestionContentKeys.Compute(data);

    private static QuestionData Essay(string content) => Data(QuestionType.Essay, content);

    private static QuestionData Choice(string content, params (string Content, bool Correct)[] options) =>
        Data(QuestionType.SingleChoice, content, options);

    private static QuestionData TrueFalse(params (string Content, bool Correct)[] statements) =>
        Data(QuestionType.TrueFalse, "Đúng hay sai", statements);

    private static QuestionData Number(decimal answer, decimal tolerance) =>
        Data(QuestionType.FillIn, "Điền") with { AnswerDataType = AnswerDataType.Number, CorrectAnswerNumber = answer, NumericTolerance = tolerance };

    private static QuestionData Text(bool caseSensitive, params string[] accepted) =>
        Data(QuestionType.FillIn, "Điền") with { AnswerDataType = AnswerDataType.Text, CaseSensitive = caseSensitive, AcceptedAnswers = accepted };

    private static QuestionData Data(QuestionType type, string content, params (string Content, bool Correct)[] options) => new(
        null, content, ContentFormat.Plain, type, null, null, null, false, false, null,
        options.Select((o, i) => new OptionData(((char)('A' + i)).ToString(), o.Content, o.Correct)).ToList(), []);
}
