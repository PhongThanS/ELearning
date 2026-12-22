using System.Globalization;
using System.Text;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Grading;

namespace ELearning.Application.Submissions;

/// <summary>
/// Nội dung bài nộp để ghi ra file .md và email (D-80). <see cref="Key"/> là phần chỉ dành cho người có quyền xem đáp án;
/// null thì không có gì ở đây cho biết đúng / sai, nên hai mẫu không thể lẫn nhau.
/// </summary>
internal sealed record SubmissionDocument(
    string ExamName,
    string StudentName,
    string StudentUserName,
    string? ClassNames,
    DateTime SubmittedAtLocal,
    bool AutoSubmitted,
    bool IsShuffled,
    IReadOnlyList<SubmissionQuestion> Questions,
    SubmissionKey? Key)
{
    public int AnsweredCount => Questions.Count(q => q.IsAnswered);

    public int ImageCount => Questions.Sum(q => q.ImageCount);

    public bool HasEssay => Questions.Any(q => q.Part == SubmissionPart.Essay);
}

internal enum SubmissionPart
{
    Choice,
    TrueFalse,
    ShortAnswer,
    Essay,
}

/// <param name="Number">Số câu học sinh nhìn thấy.</param>
/// <param name="Answer">Câu trả lời dạng chữ; rỗng khi bỏ trống. Câu đúng / sai nhiều mệnh đề dùng <paramref name="Statements"/>.</param>
/// <param name="Statements">Lựa chọn Đúng / Sai từng mệnh đề theo thứ tự hiển thị; null = bỏ trống mệnh đề đó.</param>
internal sealed record SubmissionQuestion(
    int Number, SubmissionPart Part, bool IsAnswered, string Answer, IReadOnlyList<bool?> Statements, int ImageCount);

/// <summary>Điểm và đáp án: chỉ dựng cho người nhận có Attempt.View.</summary>
internal sealed record SubmissionKey(
    decimal AutoScore, decimal AutoMaxScore, bool EssaysGraded, IReadOnlyDictionary<int, SubmissionQuestionKey> Questions);

internal sealed record SubmissionQuestionKey(
    bool IsCorrect, bool IsVoided, decimal Score, decimal MaxScore, string CorrectAnswer, IReadOnlyList<bool> CorrectStatements, bool IsPending);

/// <summary>Dựng <see cref="SubmissionDocument"/> từ lượt thi và snapshot đề (D-01).</summary>
internal static class SubmissionDocumentBuilder
{
    public static SubmissionDocument Build(
        ExamAttempt attempt,
        string examName,
        ExamVersion version,
        IReadOnlyDictionary<Guid, ExamQuestion> snapshot,
        (string FullName, string UserName) student,
        string? classNames,
        TimeZoneInfo zone,
        bool includeKey)
    {
        var rows = attempt.Questions.OrderBy(q => q.QuestionOrder).Select(q => (Attempt: q, Snapshot: snapshot[q.ExamQuestionId])).ToList();
        SubmissionKey? key = null;
        if (includeKey)
        {
            var auto = rows.Where(r => r.Snapshot.QuestionType != QuestionType.Essay).ToList();
            key = new SubmissionKey(
                auto.Sum(r => r.Attempt.Answer.Score ?? 0m),
                auto.Sum(r => r.Snapshot.Score),
                version.EssayGradingMode == EssayGradingMode.Manual,
                rows.ToDictionary(r => r.Attempt.QuestionOrder, r => KeyOf(r.Attempt, r.Snapshot)));
        }

        return new SubmissionDocument(
            OneLine(examName),
            OneLine(student.FullName),
            OneLine(student.UserName),
            string.IsNullOrWhiteSpace(classNames) ? null : OneLine(classNames),
            TimeZoneInfo.ConvertTimeFromUtc(attempt.SubmittedAt ?? attempt.CancelledAt ?? attempt.ExpiredAt, zone),
            attempt.Status == AttemptStatus.AutoSubmitted,
            version.ShuffleQuestions || version.ShuffleOptions,
            rows.ConvertAll(r => QuestionOf(r.Attempt, r.Snapshot)),
            key);
    }

    private static SubmissionQuestion QuestionOf(AttemptQuestion q, ExamQuestion eq)
    {
        var codes = DisplayedCodes(q, eq);
        var answer = q.Answer.ToStudentAnswer();
        return eq.QuestionType switch
        {
            QuestionType.TrueFalse => new SubmissionQuestion(
                q.QuestionOrder, SubmissionPart.TrueFalse, q.Answer.IsAnswered, string.Empty, ChosenStatements(answer, codes), 0),
            QuestionType.FillIn => new SubmissionQuestion(
                q.QuestionOrder, SubmissionPart.ShortAnswer, q.Answer.IsAnswered, q.Answer.AnswerText ?? string.Empty, [], 0),
            QuestionType.Essay => new SubmissionQuestion(
                q.QuestionOrder, SubmissionPart.Essay, q.Answer.IsAnswered, q.Answer.AnswerText ?? string.Empty, [], q.Answer.ImageCount),
            _ => new SubmissionQuestion(
                q.QuestionOrder, SubmissionPart.Choice, q.Answer.IsAnswered, Letters(codes, answer.SelectedOptionCodes), [], 0),
        };
    }

    private static SubmissionQuestionKey KeyOf(AttemptQuestion q, ExamQuestion eq)
    {
        var codes = DisplayedCodes(q, eq);
        var correct = eq.Options.Where(o => o.IsCorrect).Select(o => o.OptionCode).ToHashSet(StringComparer.Ordinal);
        var text = eq.QuestionType switch
        {
            QuestionType.SingleChoice or QuestionType.MultipleChoice => Letters(codes, correct),
            QuestionType.FillIn => eq.CorrectAnswerNumber is { } number
                ? SubmissionMarkdown.Number(number) + (eq.NumericTolerance is > 0m and var t ? $" (±{SubmissionMarkdown.Number(t)})" : string.Empty)
                : string.Join(" / ", eq.AcceptedAnswers.OrderBy(a => a.DisplayOrder).Select(a => a.AnswerText)),
            _ => string.Empty,
        };
        IReadOnlyList<bool> statements = eq.QuestionType != QuestionType.TrueFalse ? []
            : TrueFalseGrader.IsClassic(codes) ? [correct.Contains(Domain.Questions.Question.TrueCode)]
            : codes.ConvertAll(correct.Contains);
        return new SubmissionQuestionKey(
            q.Answer.IsCorrect == true,
            eq.IsVoided,
            q.Answer.Score ?? 0m,
            eq.Score,
            text,
            statements,
            eq.QuestionType == QuestionType.Essay && !eq.IsVoided && q.Answer.IsAnswered && q.Answer.ManualScore is null);
    }

    /// <summary>Mã lựa chọn theo đúng thứ tự học sinh nhìn thấy (đề có thể xáo đáp án).</summary>
    private static List<string> DisplayedCodes(AttemptQuestion q, ExamQuestion eq)
    {
        var codes = eq.Options.OrderBy(o => o.DisplayOrder).Select(o => o.OptionCode).ToList();
        if (string.IsNullOrEmpty(q.OptionOrder))
        {
            return codes;
        }

        var order = q.OptionOrder.Split(',');
        return [.. codes.OrderBy(c => Array.IndexOf(order, c))];
    }

    /// <summary>Chữ cái A, B, C… theo vị trí hiển thị, như màn làm bài.</summary>
    private static string Letters(List<string> displayed, IReadOnlyCollection<string> selected) =>
        string.Join(", ", displayed.Select((code, i) => (code, Letter: ((char)('A' + i)).ToString())).Where(x => selected.Contains(x.code)).Select(x => x.Letter));

    private static List<bool?> ChosenStatements(StudentAnswer answer, List<string> codes)
    {
        if (TrueFalseGrader.IsClassic(codes))
        {
            var choice = answer.SelectedOptionCodes.Count == 1 ? answer.SelectedOptionCodes.First() : null;
            return [choice is null ? null : string.Equals(choice, Domain.Questions.Question.TrueCode, StringComparison.OrdinalIgnoreCase)];
        }

        var choices = TrueFalseGrader.ReadChoices(answer, codes);
        return codes.ConvertAll(c => choices.TryGetValue(c, out var chosen) ? chosen : (bool?)null);
    }

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>Ghi bài nộp ra Markdown, theo mẫu trong file thiết kế cổng học viên.</summary>
internal static class SubmissionMarkdown
{
    private const string Blank = "—";

    private static readonly NumberFormatInfo Vietnamese = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = string.Empty };

    public static string Number(decimal value) => value.ToString("0.####", Vietnamese);

    public static string ImageFileName(int questionNumber, int page, string contentType) =>
        string.Create(CultureInfo.InvariantCulture, $"cau{questionNumber}_trang{page}.{(contentType == "image/png" ? "png" : "jpg")}");

    public static string Time(DateTime local) => local.ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <param name="images">
    /// Tên file ảnh đính kèm theo số câu (email); null khi ảnh không đi cùng file (file của học sinh, hoặc ảnh quá dung lượng).
    /// </param>
    public static string Render(SubmissionDocument doc, IReadOnlyDictionary<int, IReadOnlyList<string>>? images)
    {
        var md = new StringBuilder();
        void Line(string text = "") => md.Append(text).Append('\n');

        Line($"# Bài nộp: {Inline(doc.ExamName)}");
        Line();
        Line($"- **Học sinh:** {Inline(doc.StudentName)} ({Inline(doc.StudentUserName)}){(doc.ClassNames is null ? string.Empty : $" — Lớp {Inline(doc.ClassNames)}")}");
        Line($"- **Nộp lúc:** {Time(doc.SubmittedAtLocal)}{(doc.AutoSubmitted ? " (hệ thống tự nộp)" : string.Empty)}");
        Line($"- **Đã trả lời:** {doc.AnsweredCount}/{doc.Questions.Count} câu");
        if (doc.Key is { } key)
        {
            Line($"- **Điểm phần tự động chấm:** {Number(key.AutoScore)} / {Number(key.AutoMaxScore)}");
        }

        if (doc.HasEssay)
        {
            Line($"- **Tự luận:** {doc.ImageCount} ảnh");
        }

        if (doc.IsShuffled)
        {
            Line("- **Lưu ý:** đề có xáo trộn; số câu và chữ cái lựa chọn theo đúng thứ tự học sinh nhìn thấy");
        }

        RenderSimple(doc, SubmissionPart.Choice, "Phần I. Trắc nghiệm nhiều phương án", "Học sinh chọn", Line);
        RenderTrueFalse(doc, Line);
        RenderSimple(doc, SubmissionPart.ShortAnswer, "Phần III. Trả lời ngắn", "Học sinh trả lời", Line);
        RenderEssays(doc, images, Line);
        return md.ToString();
    }

    private static List<SubmissionQuestion> Part(SubmissionDocument doc, SubmissionPart part) => doc.Questions.Where(q => q.Part == part).ToList();

    private static void RenderSimple(SubmissionDocument doc, SubmissionPart part, string title, string answerHeader, Action<string> line)
    {
        var questions = Part(doc, part);
        if (questions.Count == 0)
        {
            return;
        }

        line(string.Empty);
        if (doc.Key is not { } key)
        {
            line($"## {title}");
            line(string.Empty);
            line($"| Câu | {answerHeader} |");
            line("|:-:|:-:|");
            questions.ForEach(q => line($"| {q.Number} | {Cell(q.Answer)} |"));
            return;
        }

        line($"## {title} ({questions.Count(q => key.Questions[q.Number].IsCorrect)}/{questions.Count} câu đúng)");
        line(string.Empty);
        line($"| Câu | {answerHeader} | Đáp án | Kết quả |");
        line("|:-:|:-:|:-:|:-:|");
        foreach (var q in questions)
        {
            var k = key.Questions[q.Number];
            var result = k.IsVoided ? "Câu đã hủy, được trọn điểm" : !q.IsAnswered ? "Bỏ trống" : k.IsCorrect ? "✓ Đúng" : "✗ Sai";
            line($"| {q.Number} | {Cell(q.Answer)} | {Cell(k.CorrectAnswer)} | {result} |");
        }
    }

    private static void RenderTrueFalse(SubmissionDocument doc, Action<string> line)
    {
        var questions = Part(doc, SubmissionPart.TrueFalse);
        if (questions.Count == 0)
        {
            return;
        }

        var columns = questions.Max(q => q.Statements.Count);
        var headers = columns == 1 ? "Học sinh chọn" : string.Join(" | ", Enumerable.Range(0, columns).Select(StatementLabel));
        var key = doc.Key;
        line(string.Empty);
        line("## Phần II. Đúng / Sai");
        line(string.Empty);
        line($"| Câu | {headers} |{(key is null ? string.Empty : " Số ý đúng | Điểm |")}");
        line($"|:-:|{string.Concat(Enumerable.Repeat(":-:|", columns + (key is null ? 0 : 2)))}");
        foreach (var q in questions)
        {
            var k = key?.Questions[q.Number];
            var cells = Enumerable.Range(0, columns).Select(i =>
            {
                if (i >= q.Statements.Count)
                {
                    return " ";
                }

                return q.Statements[i] is not { } chosen ? Blank
                    : Letter(chosen) + (k is null ? string.Empty : chosen == k.CorrectStatements[i] ? " ✓" : " ✗");
            });
            var tail = k is null ? string.Empty
                : $" {q.Statements.Where((chosen, i) => chosen == k.CorrectStatements[i]).Count()}/{q.Statements.Count} |"
                    + $" {Number(k.Score)}{(k.IsVoided ? " (câu đã hủy)" : string.Empty)} |";
            line($"| {q.Number} | {string.Join(" | ", cells)} |{tail}");
        }

        if (key is not null)
        {
            line(string.Empty);
            foreach (var q in questions)
            {
                var statements = key.Questions[q.Number].CorrectStatements;
                var answers = statements.Count == 1
                    ? Letter(statements[0])
                    : string.Join(", ", statements.Select((s, i) => $"{StatementLabel(i)}) {Letter(s)}"));
                line($"- *Đáp án câu {q.Number}: {answers}*");
            }
        }
    }

    private static void RenderEssays(SubmissionDocument doc, IReadOnlyDictionary<int, IReadOnlyList<string>>? images, Action<string> line)
    {
        var questions = Part(doc, SubmissionPart.Essay);
        if (questions.Count == 0)
        {
            return;
        }

        line(string.Empty);
        line($"## Phần IV. Tự luận{(images is null ? string.Empty : " (ảnh đính kèm email)")}");
        line(string.Empty);
        foreach (var q in questions)
        {
            var files = images is not null && images.TryGetValue(q.Number, out var names) ? names : [];
            var pictures = q.ImageCount == 0 ? "không nộp ảnh" : files.Count > 0 ? string.Join(", ", files) : $"{q.ImageCount} ảnh";
            line($"- **Câu {q.Number}:** {pictures}{EssayScore(doc.Key, q)}");
            if (!string.IsNullOrWhiteSpace(q.Answer))
            {
                line(string.Empty);
                foreach (var text in q.Answer.ReplaceLineEndings("\n").Split('\n'))
                {
                    line($"  > {Inert(text)}".TrimEnd());
                }

                line(string.Empty);
            }
        }
    }

    private static string EssayScore(SubmissionKey? key, SubmissionQuestion q)
    {
        if (key is null)
        {
            return string.Empty;
        }

        var k = key.Questions[q.Number];
        return !key.EssaysGraded ? " · không tính điểm"
            : k.IsVoided ? " · câu đã hủy, được trọn điểm"
            : k.IsPending ? $" · chờ giáo viên chấm (tối đa {Number(k.MaxScore)} điểm)"
            : !q.IsAnswered ? $" · bỏ trống (0 / {Number(k.MaxScore)} điểm)"
            : $" · {Number(k.Score)} / {Number(k.MaxScore)} điểm";
    }

    private static string StatementLabel(int index) => ((char)('a' + index)).ToString();

    private static string Letter(bool value) => value ? "Đ" : "S";

    private static string Cell(string text) => string.IsNullOrWhiteSpace(text) ? Blank : Inline(text.ReplaceLineEndings(" ").Trim());

    /// <summary>Chữ do người dùng nhập đặt trong một dòng hay một ô bảng: không phá được bảng, không chèn được HTML hay ảnh.</summary>
    private static string Inline(string text) => Inert(text).Replace("|", "\\|", StringComparison.Ordinal);

    /// <summary>Vô hiệu HTML và ảnh nhúng từ xa trong chữ học sinh gõ, giữ nguyên công thức toán.</summary>
    private static string Inert(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var next = i + 1 < text.Length ? text[i + 1] : ' ';
            if ((text[i] == '<' && (char.IsAsciiLetter(next) || next is '/' or '!')) || (text[i] == '!' && next == '['))
            {
                result.Append('\\');
            }

            result.Append(text[i]);
        }

        return result.ToString();
    }
}
