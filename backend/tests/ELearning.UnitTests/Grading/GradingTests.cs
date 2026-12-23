using ELearning.Domain.Enums;
using ELearning.Domain.Grading;

namespace ELearning.UnitTests.Grading;

/// <summary>Các ca chấm điểm bắt buộc (docs/08-kiem-thu.md mục 2).</summary>
public class GradingTests
{
    private readonly GradingEngine _engine = GradingEngine.Default;

    [Theory]
    [InlineData(new[] { "B" }, true)]
    [InlineData(new[] { "A" }, false)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "A", "B" }, false)]
    [InlineData(new[] { "Z" }, false)]
    public void Single_choice(string[] selected, bool correct) =>
        Assert(Choice(QuestionType.SingleChoice, "B"), Choices(selected), correct);

    [Theory]
    [InlineData(new[] { "A", "C", "D" }, true)]
    [InlineData(new[] { "D", "A", "C" }, true)]
    [InlineData(new[] { "A", "C" }, false)]
    [InlineData(new[] { "A", "B", "C", "D" }, false)]
    [InlineData(new string[0], false)]
    public void Multiple_choice_requires_exact_set(string[] selected, bool correct) =>
        Assert(Choice(QuestionType.MultipleChoice, "A", "C", "D"), Choices(selected), correct);

    [Theory]
    [InlineData("TRUE", true)]
    [InlineData("FALSE", false)]
    public void True_false(string selected, bool correct) =>
        Assert(Choice(QuestionType.TrueFalse, "TRUE"), Choices([selected]), correct);

    [Fact]
    public void True_false_unanswered_is_wrong() =>
        Assert(Choice(QuestionType.TrueFalse, "TRUE"), StudentAnswer.Empty, false);

    [Theory]
    [InlineData(new[] { "TRUE" }, true)]
    [InlineData(new[] { "FALSE" }, false)]
    [InlineData(new[] { "TRUE", "FALSE" }, false)]
    public void Classic_true_false_with_both_options_is_graded_as_single_choice(string[] selected, bool correct) =>
        Assert(Classic(), Choices(selected), correct);

    [Fact]
    public void Classic_true_false_choosing_both_never_earns_points()
    {
        var result = _engine.Grade(Classic(), Choices(["TRUE", "FALSE"]));

        result.Score.Should().Be(0m, "chọn cả Đúng lẫn Sai không được nửa số điểm");
    }

    [Theory]
    [InlineData("{\"A\":true,\"B\":false,\"C\":false,\"D\":true}", 1, true)]
    [InlineData("{\"a\":true,\"b\":false,\"c\":false,\"d\":false}", 0.75, false)]
    [InlineData("{\"A\":false,\"B\":true,\"C\":true,\"D\":false}", 0, false)]
    [InlineData("{\"A\":true}", 0.25, false)]
    [InlineData("{\"A\":\"yes\"}", 0, false)]
    [InlineData("không phải JSON", 0, false)]
    public void Statements_score_only_what_was_explicitly_answered(string answer, decimal score, bool correct)
    {
        var result = _engine.Grade(Statements(), new StudentAnswer([], answer, null));

        result.Score.Should().Be(score);
        result.IsCorrect.Should().Be(correct);
        result.MaxScore.Should().Be(1m);
    }

    /// <summary>D-82: câu 0,2 chia theo số ý đúng, làm tròn 2 chữ số.</summary>
    [Theory]
    [InlineData(0.2, 0.05, 0.1, 0.15, 0.2)]
    [InlineData(0.25, 0.06, 0.13, 0.19, 0.25)]
    public void Statements_split_any_exam_score(double max, double one, double two, double three, double four)
    {
        string[] answers = ["{\"A\":true}", "{\"A\":true,\"B\":false}", "{\"A\":true,\"B\":false,\"C\":false}", "{\"A\":true,\"B\":false,\"C\":false,\"D\":true}"];
        var question = Statements() with { Score = (decimal)max };

        answers.Select(a => _engine.Grade(question, new StudentAnswer([], a, null)).Score)
            .Should().Equal((decimal)one, (decimal)two, (decimal)three, (decimal)four);
    }

    [Fact]
    public void Statements_left_blank_are_not_counted_as_false()
    {
        // Trước đây: chỉ gửi mã các mệnh đề chọn "Đúng" thì mệnh đề còn lại bị coi là "Sai" và được điểm không cần trả lời
        var result = _engine.Grade(Statements(), Choices(["A"]));

        result.Score.Should().Be(0.25m);
        result.IsCorrect.Should().BeFalse();
    }

    [Theory]
    [InlineData("Hà Nội", true)]
    [InlineData("  hà   NỘI ", true)]
    [InlineData("Thành phố Hà Nội", true)]
    [InlineData("Ha Noi", false)]
    [InlineData("Huế", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Fill_text_matches_any_accepted_answer(string? input, bool correct) =>
        Assert(Text(["Hà Nội", "Thành phố Hà Nội"]), new StudentAnswer([], input, null), correct);

    [Fact]
    public void Fill_text_nfd_input_matches_nfc_answer() =>
        Assert(Text(["Hà Nội"]), new StudentAnswer([], "Hà Nội".Normalize(System.Text.NormalizationForm.FormD), null), true);

    [Fact]
    public void Fill_text_ignore_accent_and_case_sensitive_options()
    {
        Assert(Text(["Đà Nẵng"], ignoreAccent: true), new StudentAnswer([], "da nang", null), true);
        Assert(Text(["Async"], caseSensitive: true), new StudentAnswer([], "async", null), false);
        Assert(Text(["Async"], caseSensitive: true), new StudentAnswer([], "Async", null), true);
    }

    [Theory]
    [InlineData("4", true)]
    [InlineData("4,05", true)]
    [InlineData("4.1", true)]
    [InlineData("4.11", false)]
    [InlineData("3,9", true)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    public void Fill_number_uses_tolerance(string? input, bool correct) =>
        Assert(Number(4m, 0.1m), new StudentAnswer([], input, null), correct);

    [Fact]
    public void Fill_number_prefers_parsed_value()
    {
        Assert(Number(3.5m, 0m), new StudentAnswer([], "3,5", 3.5m), true);
        Assert(Number(3.5m, 0m), new StudentAnswer([], "3,5", null), true);
    }

    [Fact]
    public void Voided_question_gives_full_score_even_when_unanswered()
    {
        var question = Choice(QuestionType.SingleChoice, "A") with { IsVoided = true, Score = 2m };

        var result = _engine.Grade(question, StudentAnswer.Empty);

        result.Should().Be(new GradingResult(true, 2m, 2m));
    }

    [Fact]
    public void Engine_requires_a_grader_for_every_type()
    {
        var act = () => new GradingEngine([new SingleChoiceGrader()]);

        act.Should().Throw<InvalidOperationException>().WithMessage("*MultipleChoice*");
    }

    [Fact]
    public void Attempt_score_totals_percentage_and_pass()
    {
        var results = new List<(GradingResult, bool)>
        {
            (GradingResult.Correct(1m), true),
            (GradingResult.Correct(2m), true),
            (GradingResult.Wrong(3m), false),
        };

        var score = AttemptScore.Calculate(results, passPercentage: 50m);

        score.Should().Be(new AttemptScore(3, 2, 2, 3m, 6m, 50.00m, true), "đạt khi bằng đúng ngưỡng");
        AttemptScore.Calculate(results, null).Passed.Should().BeNull();
    }

    [Fact]
    public void Percentage_rounds_half_away_from_zero()
    {
        // 1/3 = 33.333… → 33.33; 2/3 = 66.666… → 66.67
        AttemptScore.Calculate([(GradingResult.Correct(1m), true), (GradingResult.Wrong(2m), true)], null)
            .Percentage.Should().Be(33.33m);
        AttemptScore.Calculate([(GradingResult.Correct(2m), true), (GradingResult.Wrong(1m), true)], null)
            .Percentage.Should().Be(66.67m);
        // 0.125 → 0.13 (AwayFromZero), không phải 0.12 (ToEven)
        AttemptScore.Calculate([(GradingResult.Correct(0.25m), true), (GradingResult.Wrong(199.75m), true)], null)
            .Percentage.Should().Be(0.13m);
    }

    private void Assert(GradingQuestion question, StudentAnswer answer, bool correct)
    {
        var result = _engine.Grade(question, answer);
        result.IsCorrect.Should().Be(correct);
        result.Score.Should().Be(correct ? question.Score : 0m);
        result.MaxScore.Should().Be(question.Score);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Bài làm đầy đủ", false)]
    [InlineData("Bài làm đã bị hủy câu", true)]
    public void Essay_is_not_scored_and_never_pending(string? text, bool voided)
    {
        // D-70: tự luận không tính điểm, không chấm tay — có làm, bỏ trống hay bị hủy đều 0 trên 0
        var question = new GradingQuestion(QuestionType.Essay, null, 2m, voided, new HashSet<string>(), [], null, null, false, false);

        var result = _engine.Grade(question, new StudentAnswer([], text, null, ManualScore: 2m));

        result.Should().Be(new GradingResult(false, 0m, 0m));
    }

    [Fact]
    public void Attempt_score_leaves_essays_out_of_max_and_pass()
    {
        var essay = new GradingQuestion(QuestionType.Essay, null, 2m, false, new HashSet<string>(), [], null, null, false, false);
        var score = AttemptScore.Calculate(
            [(_engine.Grade(Choice(QuestionType.SingleChoice, "A"), Choices(["A"])), true), (_engine.Grade(essay, new StudentAnswer([], "Bài làm", null)), true)],
            passPercentage: 50m);

        score.MaxScore.Should().Be(1m);
        score.TotalScore.Should().Be(1m);
        score.Percentage.Should().Be(100m);
        score.Passed.Should().BeTrue("không còn chờ chấm nên xét đạt ngay");
        score.PendingManualCount.Should().Be(0);
        score.TotalQuestion.Should().Be(1, "câu tự luận không tính vào số câu xét đúng / sai");
    }

    [Theory]
    [InlineData(null, 0, null, 0, false)]
    [InlineData("Bài làm", 0, null, 0, true)]
    [InlineData(null, 2, null, 0, true)]
    [InlineData("Bài làm", 0, 1.25, 1.25, false)]
    [InlineData(null, 1, 2.0, 2, false)]
    public void Graded_essay_counts_and_waits_only_when_answered(string? text, int images, double? manual, double expected, bool pending)
    {
        // D-80: phiên bản MANUAL — bỏ trống là 0 điểm và không chờ; có chữ hoặc ảnh thì chờ tới khi có điểm chấm tay
        var result = _engine.Grade(Essay(), new StudentAnswer([], text, null, (decimal?)manual, images));

        result.Should().Be(new GradingResult(expected == 2, (decimal)expected, 2m, pending));
    }

    [Fact]
    public void Voided_graded_essay_gets_full_score_without_waiting()
    {
        _engine.Grade(Essay() with { IsVoided = true }, new StudentAnswer([], "Bài làm", null)).Should().Be(new GradingResult(true, 2m, 2m));
    }

    [Fact]
    public void Attempt_score_with_a_waiting_essay_has_no_pass_result()
    {
        var score = AttemptScore.Calculate(
            [(_engine.Grade(Choice(QuestionType.SingleChoice, "A"), Choices(["A"])), true), (_engine.Grade(Essay(), new StudentAnswer([], "Bài làm", null)), true)],
            passPercentage: 10m);

        (score.TotalScore, score.MaxScore, score.PendingManualCount, score.Passed).Should().Be((1m, 3m, 1, null));
    }

    private static GradingQuestion Essay() => new(
        QuestionType.Essay, null, 2m, false, new HashSet<string>(), [], null, null, false, false, EssayGrading: EssayGradingMode.Manual);

    private static StudentAnswer Choices(string[] selected) => new(selected, null, null);

    private static GradingQuestion Choice(QuestionType type, params string[] correct) =>
        new(type, null, 1m, false, correct.ToHashSet(StringComparer.Ordinal), [], null, null, false, false);

    /// <summary>Đúng/Sai kiểu cũ: hai lựa chọn TRUE / FALSE, đáp án TRUE.</summary>
    private static GradingQuestion Classic() =>
        new(QuestionType.TrueFalse, null, 1m, false, new HashSet<string>(["TRUE"]), [], null, null, false, false, false, ["TRUE", "FALSE"]);

    /// <summary>Đúng/Sai 4 mệnh đề: A đúng, B sai, C sai, D đúng.</summary>
    private static GradingQuestion Statements() =>
        new(QuestionType.TrueFalse, null, 1m, false, new HashSet<string>(["A", "D"]), [], null, null, false, false, false, ["A", "B", "C", "D"]);

    private static GradingQuestion Text(string[] accepted, bool caseSensitive = false, bool ignoreAccent = false) =>
        new(QuestionType.FillIn, AnswerDataType.Text, 1m, false, new HashSet<string>(), accepted, null, null, caseSensitive, ignoreAccent);

    private static GradingQuestion Number(decimal answer, decimal tolerance) =>
        new(QuestionType.FillIn, AnswerDataType.Number, 1m, false, new HashSet<string>(), [], answer, tolerance, false, false);
}
