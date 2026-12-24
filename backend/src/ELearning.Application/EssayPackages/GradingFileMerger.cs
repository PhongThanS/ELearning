using System.Globalization;
using System.Text.RegularExpressions;

namespace ELearning.Application.EssayPackages;

/// <summary>Một bài sau khi gộp mọi file .md; <paramref name="Code"/> null khi mã sai dạng. Trường có hai giá trị khác nhau thì là null.</summary>
internal sealed record GradingEntry(
    string? Code,
    string RawCode,
    string FileName,
    int Line,
    GradingValue<decimal>? Score,
    string? Comment,
    IReadOnlyList<GradingIssue> Errors,
    IReadOnlyList<GradingIssue> Warnings);

internal static partial class GradingFileMerger
{
    /// <summary>
    /// Gộp theo mã bài: điểm ở file này, nhận xét ở file khác đều được. Cùng một trường mà hai giá trị khác nhau, hoặc một mã lặp lại
    /// trong cùng một file, thì chỉ bài đó lỗi.
    /// </summary>
    public static List<GradingEntry> Merge(IEnumerable<GradingBlock> blocks)
    {
        var entries = new List<GradingEntry>();
        foreach (var group in blocks.GroupBy(b => b.Code ?? $"?{b.RawCode}", StringComparer.Ordinal))
        {
            var first = group.First();
            var errors = group.SelectMany(b => b.Errors).ToList();
            if (first.Code is null)
            {
                errors.Add(first.Issue($"\"{first.RawCode}\" không phải mã bài.", first.Line));
            }

            foreach (var file in group.GroupBy(b => b.FileName, StringComparer.Ordinal))
            {
                errors.AddRange(file.Skip(1).Select(b => b.Issue($"Mã bài lặp lại, đã có ở dòng {file.First().Line}.", b.Line)));
            }

            entries.Add(new GradingEntry(
                first.Code,
                first.RawCode,
                first.FileName,
                first.Line,
                SingleValue(errors, group.SelectMany(b => b.Scores).ToList(), "Điểm"),
                SingleValue(errors, group.SelectMany(b => b.Comments).ToList(), "Nhận xét")?.Value,
                errors,
                group.SelectMany(b => b.Warnings).ToList()));
        }

        return entries;
    }

    /// <summary>Tên ảnh đã chữa <c>MÃ_t1.jpg</c>, có thể thêm hậu tố; bỏ thư mục. null nếu không đúng dạng hoặc trang ngoài 1-10.</summary>
    public static (string Code, int Page)? ParseImageName(string path)
    {
        var match = ImageName().Match(path[(path.LastIndexOfAny(['/', '\\']) + 1)..]);
        return match.Success
            && EssayItemCode.Normalize(match.Groups[1].Value) is { } code
            && int.Parse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture) is >= 1 and <= Domain.Attempts.AttemptAnswerImage.MaxPerAnswer and var page
                ? (code, page)
                : null;
    }

    private static GradingValue<T>? SingleValue<T>(List<GradingIssue> errors, List<GradingValue<T>> values, string field)
    {
        var first = values.FirstOrDefault();
        var others = values.Where(v => !EqualityComparer<T>.Default.Equals(v.Value, first!.Value)).ToList();
        errors.AddRange(others.Select(v => new GradingIssue($"{field} khác với giá trị ở {first!.FileName} dòng {first.Line}.", v.FileName, v.Line)));
        return others.Count == 0 ? first : null;
    }

    [GeneratedRegex(@"^([0-9A-Za-z]{8})_[tT]([0-9]{1,2})(?:[^0-9].*)?\.(?:[jJ][pP][eE]?[gG]|[pP][nN][gG])$", RegexOptions.CultureInvariant)]
    private static partial Regex ImageName();
}
