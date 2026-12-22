using ELearning.Domain.Enums;
using ELearning.Domain.Exams;

namespace ELearning.Domain.Grading;

/// <summary>Dữ liệu chấm của một câu, dựng từ snapshot ExamQuestion (D-01) — không bao giờ từ bảng Questions.</summary>
public sealed record GradingQuestion(
    QuestionType QuestionType,
    AnswerDataType? AnswerDataType,
    decimal Score,
    bool IsVoided,
    IReadOnlySet<string> CorrectOptionCodes,
    IReadOnlyList<string> AcceptedAnswers,
    decimal? CorrectAnswerNumber,
    decimal? NumericTolerance,
    bool CaseSensitive,
    bool IgnoreAccent,
    bool PartialScoring = false,
    IReadOnlyList<string>? AllOptionCodes = null,
    EssayGradingMode EssayGrading = EssayGradingMode.None)
{
    /// <param name="q">Snapshot câu hỏi (D-01).</param>
    /// <param name="essayGrading">Chế độ chấm tự luận của phiên bản chứa câu (D-80).</param>
    public static GradingQuestion From(ExamQuestion q, EssayGradingMode essayGrading) => new(
        q.QuestionType,
        q.AnswerDataType,
        q.Score,
        q.IsVoided,
        q.Options.Where(o => o.IsCorrect).Select(o => o.OptionCode).ToHashSet(StringComparer.Ordinal),
        q.AcceptedAnswers.OrderBy(a => a.DisplayOrder).Select(a => a.AnswerText).ToList(),
        q.CorrectAnswerNumber,
        q.NumericTolerance,
        q.CaseSensitive,
        q.IgnoreAccent,
        q.PartialScoring,
        q.Options.OrderBy(o => o.DisplayOrder).Select(o => o.OptionCode).ToList(),
        essayGrading);

    /// <summary>Câu tự luận của phiên bản không chấm tay: không tính điểm (D-70).</summary>
    public bool IsUngradedEssay => QuestionType == QuestionType.Essay && EssayGrading != EssayGradingMode.Manual;
}

/// <summary>Câu trả lời của học viên cho một câu.</summary>
/// <param name="ManualScore">Điểm chấm tay (câu tự luận); null = chưa chấm.</param>
/// <param name="ImageCount">Số ảnh bài làm đính kèm câu tự luận (D-80); có ảnh là đã trả lời.</param>
public sealed record StudentAnswer(
    IReadOnlyCollection<string> SelectedOptionCodes, string? AnswerText, decimal? AnswerNumber, decimal? ManualScore = null, int ImageCount = 0)
{
    public static readonly StudentAnswer Empty = new([], null, null);

    public bool IsAnswered => SelectedOptionCodes.Count > 0 || !string.IsNullOrWhiteSpace(AnswerText) || ImageCount > 0;
}

/// <param name="NeedsManualGrading">Câu tự luận có trả lời nhưng chưa được chấm tay: tạm tính 0 điểm.</param>
public sealed record GradingResult(bool IsCorrect, decimal Score, decimal MaxScore, bool NeedsManualGrading = false)
{
    public static GradingResult Correct(decimal max) => new(true, max, max);

    public static GradingResult Wrong(decimal max) => new(false, 0m, max);
}

/// <summary>Chiến lược chấm theo loại câu (docs/03-kien-truc.md mục 5). Mỗi câu: đúng = điểm tối đa, sai = 0.</summary>
public interface IQuestionGrader
{
    QuestionType Type { get; }

    GradingResult Grade(GradingQuestion question, StudentAnswer answer);
}

public sealed class SingleChoiceGrader : IQuestionGrader
{
    public QuestionType Type => QuestionType.SingleChoice;

    public GradingResult Grade(GradingQuestion question, StudentAnswer answer) =>
        answer.SelectedOptionCodes.Count == 1 && question.CorrectOptionCodes.Count == 1
            && question.CorrectOptionCodes.Contains(answer.SelectedOptionCodes.First())
            ? GradingResult.Correct(question.Score)
            : GradingResult.Wrong(question.Score);
}

/// <summary>
/// Câu Đúng/Sai (docs/02-nghiep-vu.md mục 2):
/// - Kiểu cũ, hai lựa chọn mã TRUE / FALSE: chấm như câu chọn một (chọn đúng một lựa chọn).
/// - Nhiều mệnh đề (A, B, C, D…): mỗi mệnh đề thí sinh phải chọn rõ Đúng hoặc Sai. Mệnh đề không trả lời không có điểm
///   (không suy "không chọn" thành "Sai"). Điểm chia đều theo số mệnh đề trả lời đúng; đúng hết thì IsCorrect = true.
/// Câu trả lời đọc từ AnswerText dạng JSON {"A": true, "B": false}; nếu không có JSON thì chỉ các mã trong
/// SelectedOptionCodes được coi là đã chọn "Đúng" (các mệnh đề còn lại là chưa trả lời).
/// </summary>
public sealed class TrueFalseGrader : IQuestionGrader
{
    private readonly SingleChoiceGrader _single = new();

    public QuestionType Type => QuestionType.TrueFalse;

    /// <summary>Câu Đúng/Sai kiểu cũ: đúng hai lựa chọn TRUE và FALSE.</summary>
    public static bool IsClassic(IReadOnlyCollection<string>? optionCodes) =>
        optionCodes is null || optionCodes.Count == 0
        || (optionCodes.Count == 2
            && optionCodes.Contains(Questions.Question.TrueCode, StringComparer.OrdinalIgnoreCase)
            && optionCodes.Contains(Questions.Question.FalseCode, StringComparer.OrdinalIgnoreCase));

    public GradingResult Grade(GradingQuestion question, StudentAnswer answer)
    {
        var statements = question.AllOptionCodes;
        if (IsClassic(statements))
        {
            return _single.Grade(question, answer);
        }

        var choices = ReadChoices(answer, statements!);
        var correctCount = statements!.Count(code =>
            choices.TryGetValue(code, out var chosen) && chosen == question.CorrectOptionCodes.Contains(code));
        if (correctCount == 0)
        {
            return GradingResult.Wrong(question.Score);
        }

        var score = Math.Round(question.Score * correctCount / statements!.Count, 2, MidpointRounding.AwayFromZero);
        return new GradingResult(correctCount == statements.Count, score, question.Score);
    }

    /// <summary>Lựa chọn Đúng / Sai thí sinh đã chọn rõ cho từng mệnh đề (mã chuẩn hóa theo mã của câu hỏi).</summary>
    public static Dictionary<string, bool> ReadChoices(StudentAnswer answer, IReadOnlyList<string> statements)
    {
        var byCode = statements.ToDictionary(c => c, c => c, StringComparer.OrdinalIgnoreCase);
        var choices = new Dictionary<string, bool>(StringComparer.Ordinal);
        if (TryParseJson(answer.AnswerText, out var json))
        {
            foreach (var (key, value) in json)
            {
                if (byCode.TryGetValue(key, out var code))
                {
                    choices[code] = value;
                }
            }

            return choices;
        }

        foreach (var selected in answer.SelectedOptionCodes)
        {
            if (byCode.TryGetValue(selected, out var code))
            {
                choices[code] = true;
            }
        }

        return choices;
    }

    /// <summary>JSON object chỉ gồm giá trị true / false. Sai dạng thì trả false (không đoán).</summary>
    public static bool TryParseJson(string? text, out IReadOnlyList<(string Key, bool Value)> pairs)
    {
        pairs = [];
        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('{'))
        {
            return false;
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                return false;
            }

            var list = new List<(string, bool)>();
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind is not (System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False))
                {
                    return false;
                }

                list.Add((prop.Name, prop.Value.GetBoolean()));
            }

            pairs = list;
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}

/// <summary>Đúng khi tập đã chọn bằng đúng tập đáp án (không phụ thuộc thứ tự, docs/02-nghiep-vu.md mục 2).</summary>
public sealed class MultipleChoiceGrader : IQuestionGrader
{
    public QuestionType Type => QuestionType.MultipleChoice;

    public GradingResult Grade(GradingQuestion question, StudentAnswer answer)
    {
        var selected = answer.SelectedOptionCodes.ToHashSet(StringComparer.Ordinal);
        if (selected.Count > 0 && selected.SetEquals(question.CorrectOptionCodes))
        {
            return GradingResult.Correct(question.Score);
        }

        if (!question.PartialScoring || question.CorrectOptionCodes.Count == 0)
        {
            return GradingResult.Wrong(question.Score);
        }

        // Chấm từng phần: (số lựa chọn đúng đã chọn − số lựa chọn sai đã chọn) / tổng số đáp án đúng, không âm
        var right = selected.Count(question.CorrectOptionCodes.Contains);
        var wrong = selected.Count - right;
        var ratio = Math.Max(0, right - wrong) / (decimal)question.CorrectOptionCodes.Count;
        var score = Math.Round(question.Score * ratio, 2, MidpointRounding.AwayFromZero);
        return new GradingResult(false, score, question.Score);
    }
}

/// <summary>
/// Tự luận (D-70): không tính điểm và không chấm tay — 0 trên 0, không chờ chấm, không làm chậm việc công bố điểm / xem lại bài.
/// Học viên tự đối chiếu bài làm với đáp án mẫu (phần giải thích) khi xem lại.
/// </summary>
public sealed class EssayGrader : IQuestionGrader
{
    public QuestionType Type => QuestionType.Essay;

    public static readonly GradingResult Ungraded = new(false, 0m, 0m);

    public GradingResult Grade(GradingQuestion question, StudentAnswer answer)
    {
        if (question.IsUngradedEssay)
        {
            return Ungraded;
        }

        if (!answer.IsAnswered)
        {
            return GradingResult.Wrong(question.Score);
        }

        return answer.ManualScore is { } manual
            ? new GradingResult(manual >= question.Score, Math.Min(manual, question.Score), question.Score)
            : new GradingResult(false, 0m, question.Score, NeedsManualGrading: true);
    }
}

/// <summary>Câu điền: TEXT so sánh sau chuẩn hóa với một trong các đáp án chấp nhận; NUMBER so theo sai số.</summary>
public sealed class FillInGrader : IQuestionGrader
{
    public QuestionType Type => QuestionType.FillIn;

    public GradingResult Grade(GradingQuestion question, StudentAnswer answer)
    {
        var correct = question.AnswerDataType switch
        {
            AnswerDataType.Text => !string.IsNullOrWhiteSpace(answer.AnswerText)
                && question.AcceptedAnswers.Any(a =>
                    AnswerNormalizer.AreEquivalent(a, answer.AnswerText, question.CaseSensitive, question.IgnoreAccent)),
            AnswerDataType.Number => question.CorrectAnswerNumber is { } expected
                && ParseNumber(answer) is { } actual
                && NumericAnswerParser.IsWithinTolerance(actual, expected, question.NumericTolerance ?? 0m),
            _ => false,
        };

        return correct ? GradingResult.Correct(question.Score) : GradingResult.Wrong(question.Score);
    }

    private static decimal? ParseNumber(StudentAnswer answer)
    {
        if (answer.AnswerNumber is { } value)
        {
            return value;
        }

        return NumericAnswerParser.TryParse(answer.AnswerText, out var parsed) ? parsed : null;
    }
}

/// <summary>Chọn grader theo loại câu; câu bị hủy (D-11) được điểm tối đa trước khi gọi grader.</summary>
public sealed class GradingEngine
{
    private readonly Dictionary<QuestionType, IQuestionGrader> _graders;

    public GradingEngine(IEnumerable<IQuestionGrader> graders)
    {
        _graders = graders.ToDictionary(g => g.Type);
        var missing = Enum.GetValues<QuestionType>().Where(t => !_graders.ContainsKey(t)).ToList();
        if (missing.Count > 0)
        {
            // Fail fast khi khởi động nếu thêm loại câu mà quên grader
            throw new InvalidOperationException($"Thiếu grader cho: {string.Join(", ", missing)}");
        }
    }

    public static GradingEngine Default { get; } =
        new([new SingleChoiceGrader(), new MultipleChoiceGrader(), new TrueFalseGrader(), new FillInGrader(), new EssayGrader()]);

    public GradingResult Grade(GradingQuestion question, StudentAnswer answer) =>
        // Tự luận không chấm tay thì không tính điểm, kể cả khi bị hủy (D-70)
        question.IsUngradedEssay ? EssayGrader.Ungraded
        : question.IsVoided ? GradingResult.Correct(question.Score)
        : _graders[question.QuestionType].Grade(question, answer);
}

/// <summary>Tổng kết một lượt thi (docs/02-nghiep-vu.md mục 2). Dùng decimal, làm tròn AwayFromZero.</summary>
/// <param name="PendingManualCount">Số câu tự luận chờ chấm tay; khác 0 thì điểm là tạm tính và Passed = null.</param>
public sealed record AttemptScore(
    int TotalQuestion, int AnsweredCount, int CorrectCount, decimal TotalScore, decimal MaxScore, decimal Percentage, bool? Passed,
    int PendingManualCount = 0)
{
    public static AttemptScore Calculate(
        IReadOnlyCollection<(GradingResult Result, bool IsAnswered)> questions, decimal? passPercentage)
    {
        var max = questions.Sum(q => q.Result.MaxScore);
        var total = questions.Sum(q => q.Result.Score);
        var percentage = max == 0 ? 0 : Math.Round(total / max * 100m, 2, MidpointRounding.AwayFromZero);
        var pending = questions.Count(q => q.Result.NeedsManualGrading);
        return new AttemptScore(
            // Số câu xét đúng / sai: không gồm câu tự luận (không tính điểm, D-70)
            questions.Count(q => q.Result != EssayGrader.Ungraded),
            questions.Count(q => q.IsAnswered),
            questions.Count(q => q.Result.IsCorrect),
            total,
            max,
            percentage,
            pending == 0 && passPercentage is { } pass ? percentage >= pass : null,
            pending);
    }
}
