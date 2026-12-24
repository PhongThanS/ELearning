using System.Globalization;
using System.Text.RegularExpressions;
using ELearning.Domain.Exams;
using ELearning.Domain.Grading;
using ELearning.Shared;
using ELearning.Shared.Results;

namespace ELearning.Application.EssayPackages;

/// <summary>Giá trị một trường của khối bài, kèm nơi đọc được để báo lỗi.</summary>
internal sealed record GradingValue<T>(T Value, string FileName, int Line);

/// <param name="Line">null khi lỗi không nằm ở một dòng nào.</param>
internal sealed record GradingIssue(string Message, string? FileName = null, int? Line = null);

/// <summary>Một khối <c>## mã bài</c>; <paramref name="Code"/> null khi mã sai dạng.</summary>
internal sealed record GradingBlock(string? Code, string RawCode, string FileName, int Line)
{
    public List<GradingValue<decimal>> Scores { get; } = [];

    public List<GradingValue<string>> Comments { get; } = [];

    public List<GradingIssue> Errors { get; } = [];

    public List<GradingIssue> Warnings { get; } = [];

    public GradingIssue Issue(string message, int line) => new(message, FileName, line);
}

internal sealed record GradingFile(Guid ExamId, IReadOnlyList<GradingBlock> Blocks);

/// <summary>
/// Bộ đọc cố định cho định dạng <c>elearning-grading/1</c> (D-95). Dòng bắt đầu bằng <c>&gt; </c> là bài làm của học sinh, luôn bỏ qua.
/// </summary>
internal static partial class GradingFileParser
{
    private const string Version = "1";

    /// <summary>File không có dòng định dạng nào là file khác của gói (de-bai.md, HUONG-DAN.md), không phải lỗi.</summary>
    public static bool IsGradingFile(string content) => Lines(content).Exists(l => FormatHeader().IsMatch(l.Text.Trim()));

    public static Result<GradingFile> Parse(string fileName, string content)
    {
        var lines = Lines(content);
        if (FormatVersion(lines) != Version)
        {
            return Invalid($"File {fileName}: dòng đầu phải là \"{EssayPackageText.FormatLine}\".");
        }

        Guid? examId = null;
        var blocks = new List<GradingBlock>();
        List<string>? comment = null;
        var commentLine = 0;

        void CloseComment()
        {
            if (comment is not null)
            {
                AddComment(blocks[^1], string.Join('\n', comment), commentLine);
                comment = null;
            }
        }

        foreach (var (raw, number) in lines)
        {
            var line = raw.Trim();
            if (line == ">" || line.StartsWith("> ", StringComparison.Ordinal))
            {
                continue;
            }

            if (BlockHeader().Match(line) is { Success: true } header)
            {
                CloseComment();
                var code = header.Groups[1].Value.Trim('*', '`', ':');
                blocks.Add(new GradingBlock(EssayItemCode.Normalize(code), code.Length == 0 ? "(trống)" : Shorten(code), fileName, number));
            }
            else if (FieldLine().Match(line) is { Success: true } field)
            {
                CloseComment();
                var (name, value) = (field.Groups[1].Value.ToLowerInvariant(), field.Groups[2].Value.Trim());
                if (name == "exam" && blocks.Count == 0)
                {
                    if (!Guid.TryParse(value, out var id))
                    {
                        return Invalid($"File {fileName}, dòng {number}: mã đề ở @exam không hợp lệ.");
                    }

                    examId = id;
                }
                else if (blocks.Count == 0)
                {
                    continue;
                }
                else if (name == "score")
                {
                    AddScore(blocks[^1], value, number);
                }
                else if (name == "comment")
                {
                    (comment, commentLine) = ([value], number);
                }
                else if (name is not ("question" or "max" or "pages" or "missing"))
                {
                    blocks[^1].Warnings.Add(blocks[^1].Issue($"Bỏ qua trường lạ @{Shorten(field.Groups[1].Value)}.", number));
                }
            }
            else if (comment is not null)
            {
                comment.Add(raw.TrimEnd());
            }
            else if (line.Length > 0 && blocks.Count > 0)
            {
                blocks[^1].Warnings.Add(blocks[^1].Issue("Bỏ qua dòng không thuộc trường nào.", number));
            }
        }

        CloseComment();
        return examId is { } exam
            ? new GradingFile(exam, blocks)
            : Invalid($"File {fileName}: thiếu dòng @exam ở đầu file.");
    }

    private static Error Invalid(string message) => Error.Validation(ErrorCodes.GradingFileInvalid, message, "files");

    private static void AddScore(GradingBlock block, string value, int line)
    {
        if (value.Length == 0)
        {
            return;
        }

        // Regex trước khi parse: decimal.Parse("1,25") với InvariantCulture ra 125 (docs/10-bay-ky-thuat.md mục 3)
        if (!ScoreValue().IsMatch(value))
        {
            block.Errors.Add(block.Issue($"Điểm \"{Shorten(value)}\" không hợp lệ, chỉ ghi một số từ 0 đến điểm của câu.", line));
            return;
        }

        var score = decimal.Parse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (!ExamScore.HasTwoDecimals(score))
        {
            block.Errors.Add(block.Issue($"Điểm {value} có quá 2 chữ số thập phân.", line));
            return;
        }

        block.Scores.Add(new GradingValue<decimal>(score, block.FileName, line));
    }

    private static void AddComment(GradingBlock block, string text, int line)
    {
        var comment = AnswerNormalizer.CleanContent(text);
        if (comment.Length > EssayPackageLimits.MaxCommentLength)
        {
            block.Errors.Add(block.Issue($"Nhận xét dài {comment.Length} ký tự, tối đa {EssayPackageLimits.MaxCommentLength}.", line));
        }
        else if (comment.Length > 0)
        {
            block.Comments.Add(new GradingValue<string>(comment, block.FileName, line));
        }
    }

    /// <summary>Các dòng kèm số dòng trong file gốc, đã bỏ BOM và hàng rào ``` bọc cả file.</summary>
    private static List<(string Text, int Number)> Lines(string content)
    {
        var lines = content.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n')
            .Select((text, i) => (Text: text, Number: i + 1)).ToList();
        lines.RemoveRange(0, Math.Max(0, lines.FindIndex(l => !string.IsNullOrWhiteSpace(l.Text))));
        if (lines[0].Text.TrimStart().StartsWith("```", StringComparison.Ordinal))
        {
            lines.RemoveAt(0);
            var last = lines.FindLastIndex(l => !string.IsNullOrWhiteSpace(l.Text));
            if (last >= 0 && lines[last].Text.Trim() == "```")
            {
                lines.RemoveAt(last);
            }
        }

        return lines;
    }

    private static string? FormatVersion(List<(string Text, int Number)> lines)
    {
        var first = lines.Find(l => !string.IsNullOrWhiteSpace(l.Text)).Text;
        return first is not null && FormatHeader().Match(first.Trim()) is { Success: true } match ? match.Groups[1].Value : null;
    }

    private static string Shorten(string text) => text.Length <= 20 ? text : $"{text[..(char.IsHighSurrogate(text[19]) ? 19 : 20)]}...";

    [GeneratedRegex(@"^#*\s*elearning-grading/(\S+)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FormatHeader();

    [GeneratedRegex(@"^##(?!#)\s*(\S*)", RegexOptions.CultureInvariant)]
    private static partial Regex BlockHeader();

    [GeneratedRegex(@"^@([A-Za-z_]+)\s*:(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex FieldLine();

    [GeneratedRegex(@"^[0-9]{1,4}([.,][0-9]{1,10})?$", RegexOptions.CultureInvariant)]
    private static partial Regex ScoreValue();
}
