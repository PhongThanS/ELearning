using System.Globalization;
using System.Text;
using ELearning.Application.Media;
using ELearning.Application.Submissions;

namespace ELearning.Application.EssayPackages;

/// <summary>Một bài trong cham-diem.md.</summary>
/// <param name="Missing">Tên ảnh có trong CSDL nhưng mất file trên đĩa.</param>
internal sealed record PackageItem(
    string Code, string QuestionCode, decimal MaxScore, string? AnswerText, IReadOnlyList<string> Pages, IReadOnlyList<string> Missing);

/// <summary>Một câu trong de-bai.md; nội dung còn tham chiếu <c>media:</c>.</summary>
internal sealed record PackageQuestion(string Code, decimal MaxScore, string Content, string? Explanation, string? TheoryBasis)
{
    public IReadOnlyList<Guid> MediaIds => MediaLinks.ExtractIds([Content, Explanation, TheoryBasis]);
}

/// <summary>Dựng các file .md của gói; thuần chuỗi, không đọc CSDL hay đĩa.</summary>
internal static class EssayPackageText
{
    public const string FormatLine = "# elearning-grading/1";
    public const string NoAnswerNote = "Chưa có đáp án mẫu. Tự giải trước rồi mới chấm, và ghi thang điểm đã dùng vào nhận xét.";

    public static string Grading(Guid examId, IEnumerable<PackageItem> items)
    {
        var sb = new StringBuilder();
        sb.Append(FormatLine).Append('\n').Append("@exam: ").Append(examId.ToString("D")).Append('\n');
        foreach (var item in items)
        {
            sb.Append("\n## ").Append(item.Code).Append('\n')
                .Append("@question: ").Append(item.QuestionCode).Append('\n')
                .Append("@max: ").Append(item.MaxScore.ToString("0.##", CultureInfo.InvariantCulture)).Append('\n')
                .Append("@pages: ").AppendJoin(", ", item.Pages).Append('\n');
            foreach (var name in item.Missing)
            {
                sb.Append("@missing: ").Append(name).Append('\n');
            }

            // Mỗi dòng của học sinh có "> " ở đầu nên không bao giờ thành @score hay ## khi nạp lại
            foreach (var line in string.IsNullOrWhiteSpace(item.AnswerText) ? [] : Lines(item.AnswerText))
            {
                sb.Append("> ").Append(line).Append('\n');
            }

            sb.Append("@score:\n@comment:\n");
        }

        return sb.ToString();
    }

    /// <param name="mediaPaths">Đường dẫn trong gói theo câu và id hình.</param>
    /// <param name="missingMedia">Đường dẫn các hình mất file.</param>
    public static string Questions(
        string examCode,
        IEnumerable<PackageQuestion> questions,
        IReadOnlyDictionary<(string QuestionCode, Guid MediaId), string> mediaPaths,
        IReadOnlySet<string> missingMedia)
    {
        var sb = new StringBuilder();
        sb.Append("# Đề: ").Append(examCode).Append('\n');
        foreach (var question in questions)
        {
            string Local(string text)
            {
                foreach (var id in question.MediaIds)
                {
                    text = text.Replace($"{MediaLinks.Scheme}{id:D}", mediaPaths[(question.Code, id)], StringComparison.OrdinalIgnoreCase);
                }

                return text.ReplaceLineEndings("\n").Trim();
            }

            sb.Append("\n## Câu ").Append(question.Code).Append(" (tối đa ").Append(SubmissionMarkdown.Number(question.MaxScore)).Append(" điểm)\n")
                .Append("### Đề bài\n").Append(Local(question.Content)).Append('\n')
                .Append("### Đáp án / hướng dẫn chấm\n")
                .Append(string.IsNullOrWhiteSpace(question.Explanation) ? NoAnswerNote : Local(question.Explanation)).Append('\n');
            if (!string.IsNullOrWhiteSpace(question.TheoryBasis))
            {
                sb.Append("### Gợi ý\n").Append(Local(question.TheoryBasis)).Append('\n');
            }

            var missing = question.MediaIds.Select(id => mediaPaths[(question.Code, id)]).Where(missingMedia.Contains).ToList();
            if (missing.Count > 0)
            {
                sb.Append("Hình không còn trên hệ thống: ").AppendJoin(", ", missing).Append('\n');
            }
        }

        return sb.ToString();
    }

    public static string FileName(string examCode, int part, int partCount)
    {
        var safe = string.Concat(examCode.Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'));
        return string.Create(CultureInfo.InvariantCulture, $"cham-tu-luan_{safe}_phan-{part}-{partCount}.zip");
    }

    /// <summary>Tách theo mọi kiểu xuống dòng Unicode, để dòng nào của học sinh cũng có "> ".</summary>
    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Replace('\v', '\n').Split('\n');
}
