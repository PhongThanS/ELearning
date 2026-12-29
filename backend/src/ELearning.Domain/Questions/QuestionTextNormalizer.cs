using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ELearning.Domain.Questions;

/// <param name="Exact">Văn bản sau chuẩn hóa, giữ hoa thường, dùng để so giống hệt.</param>
/// <param name="Folded">Như <paramref name="Exact"/> nhưng lời văn thành chữ thường; công thức và mã nguồn vẫn giữ hoa thường.</param>
/// <param name="Form">Như <paramref name="Folded"/> nhưng mọi số thành <c>#</c>, dấu cộng trừ trong công thức thành <c>±</c>.</param>
/// <param name="Outline">
/// Như <paramref name="Folded"/> nhưng cả công thức thành một ký hiệu; null khi không có công thức hoặc lời văn quá ngắn (đề
/// "Tính $…$" sẽ khớp với mọi câu tính toán).
/// </param>
/// <param name="Images">Đích của các ảnh theo thứ tự xuất hiện, không lặp lại.</param>
internal sealed record NormalizedQuestionText(string Exact, string Folded, string Form, string? Outline, IReadOnlyList<string> Images);

/// <summary>
/// Chuẩn hóa đề và phương án để tìm câu trùng (docs/02-nghiep-vu.md mục 1.7, D-104). Chỉ bỏ những khác biệt chắc chắn không
/// đổi nghĩa; đổi quy tắc ở đây thì phải tăng <see cref="QuestionFingerprint.CurrentRuleVersion"/> để câu cũ được tính lại.
/// </summary>
internal static partial class QuestionTextNormalizer
{
    // Ký tự điều khiển bị bỏ khỏi nội dung ngay từ đầu nên dùng làm dấu riêng được, không lẫn với chữ của đề
    private const char MathSlot = '\u0001';
    private const char MathEnd = '\u0002';
    private const char CodeSlot = '\u0003';
    private const char CodeEnd = '\u0004';

    /// <summary>Lời văn phải có ít nhất chừng này từ thì mới coi hai đề chỉ khác công thức là cùng dạng.</summary>
    private const int MinOutlineWords = 10;

    private const string NumberMask = "#";
    private const string SignMask = "±";

    private static readonly HashSet<string> IgnoredCommands = new(StringComparer.Ordinal)
    {
        @"\left", @"\right", @"\displaystyle", @"\,", @"\;", @"\:", @"\!", @"\ ", "~", @"\quad", @"\qquad",
    };

    private static readonly Dictionary<string, string> CommandAliases = new(StringComparer.Ordinal)
    {
        [@"\dfrac"] = @"\frac",
        [@"\tfrac"] = @"\frac",
        [@"\leq"] = @"\le",
        [@"\geq"] = @"\ge",
        [@"\neq"] = @"\ne",
    };

    private static readonly Dictionary<char, string> SymbolWords = new()
    {
        ['+'] = "cong",
        ['='] = "bang",
        ['<'] = "nho",
        ['>'] = "lon",
        ['*'] = "nhan",
        ['×'] = "nhan",
        ['/'] = "chia",
        ['÷'] = "chia",
        ['^'] = "mu",
        ['!'] = "giaithua",
        ['['] = "vuong",
        [']'] = "vuong",
        ['%'] = "phantram",
        ['≤'] = "le",
        ['≥'] = "ge",
        ['≠'] = "ne",
    };

    /// <summary>Lệnh có tham số là chữ thường: khoảng trắng bên trong có nghĩa.</summary>
    private static readonly HashSet<string> TextCommands = new(StringComparer.Ordinal)
    {
        @"\text", @"\textbf", @"\textit", @"\textrm", @"\mbox",
    };

    /// <param name="isStem">Đề bài: bỏ thêm nhãn "Câu 12:" ở đầu.</param>
    public static NormalizedQuestionText Normalize(string? content, bool isStem)
    {
        var images = new List<string>();
        var text = ImageReference().Replace(CleanCharacters(content ?? string.Empty), match =>
        {
            var target = match.Groups["target"].Value;
            if (!images.Contains(target))
            {
                images.Add(target);
            }

            return string.Empty;
        });

        var (skeleton, slots) = SplitSegments(text);
        skeleton = NormalizeProse(skeleton, isStem);
        var folded = skeleton.ToLowerInvariant();
        return new NormalizedQuestionText(
            Fill(skeleton, slots, masked: false),
            Fill(folded, slots, masked: false),
            Fill(NumberInText().Replace(folded, NumberMask), slots, masked: true),
            folded.Contains(MathSlot, StringComparison.Ordinal) && Word().Count(folded) >= MinOutlineWords
                ? Fill(folded, slots.ConvertAll(s => s with { Exact = s.IsMath ? string.Empty : s.Exact }), masked: false)
                : null,
            images);
    }

    /// <summary>
    /// Văn bản để đo độ giống bằng <c>pg_trgm</c>. Hàm đó bỏ qua mọi ký hiệu nên phép toán phải thành từ, nếu không
    /// "x+1" và "x-1" giống nhau 100%.
    /// </summary>
    /// <param name="folded">Kết quả <see cref="NormalizedQuestionText.Folded"/>.</param>
    public static string ToCompareText(string folded)
    {
        var sb = new StringBuilder(folded.Length + 32);
        var inMath = false;
        for (var i = 0; i < folded.Length; i++)
        {
            var c = folded[i];
            inMath = c == MathSlot || (inMath && c != MathEnd);
            var isMinus = c == '-' && (inMath || (i + 1 < folded.Length && char.IsDigit(folded[i + 1])));
            if (isMinus)
            {
                sb.Append(" tru ");
            }
            else if (SymbolWords.TryGetValue(c, out var word))
            {
                sb.Append(' ').Append(word).Append(' ');
            }
            else
            {
                sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
            }
        }

        return Whitespace().Replace(sb.ToString(), " ").Trim();
    }

    /// <summary>
    /// Phần lời văn, chữ thường, bỏ công thức và mã nguồn. Giữ công thức chỉ có một ký tự vì đề hay viết chữ cái của
    /// phương án thành <c>$A$</c>.
    /// </summary>
    public static string ProseOf(string normalized) =>
        SlotContent().Replace(normalized, m => m.Groups["body"].Length == 1 ? m.Groups["body"].Value : " ").ToLowerInvariant();

    /// <summary>NFC, xuống dòng về \n, bỏ ký tự ẩn; các kiểu gạch ngang và dấu nháy về một kiểu.</summary>
    private static string CleanCharacters(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var c in value.ReplaceLineEndings("\n"))
        {
            // Zero-width, BOM, dấu hướng chữ, gạch nối mềm đều thuộc nhóm Format
            if ((char.IsControl(c) && c is not ('\n' or '\t')) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                continue;
            }

            sb.Append(c switch
            {
                >= '\u2010' and <= '\u2015' or '\u2212' or '\uFE63' or '\uFF0D' => '-',
                '\u201C' or '\u201D' or '\u201E' or '\u201F' => '"',
                '\u2018' or '\u2019' or '\u201A' or '\u201B' => '\'',
                _ => c,
            });
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    // ------------------------------------------------------------------ Tách chữ, công thức, mã nguồn

    private readonly record struct Slot(string Exact, string Form, bool IsMath);

    /// <summary>Thay mỗi công thức / đoạn mã bằng một ký tự giữ chỗ. Thiếu dấu đóng thì coi là chữ.</summary>
    private static (string Skeleton, List<Slot> Slots) SplitSegments(string text)
    {
        var sb = new StringBuilder(text.Length);
        var slots = new List<Slot>();
        // Dấu mở không có dấu đóng thì các vị trí sau cũng không có: nhớ lại để không dò lại từ đầu
        var unclosed = new HashSet<string>(StringComparer.Ordinal);
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] is '$' or '\\')
            {
                sb.Append(text[i + 1] == '$' ? "$" : @"\\");
                i += 2;
                continue;
            }

            var (open, close) = Delimiters(text, i);
            if (open is null || close is null)
            {
                sb.Append(c);
                i++;
                continue;
            }

            var start = i + open.Length;
            var end = unclosed.Contains(close) ? -1 : FindClose(text, start, close);
            if (end < 0)
            {
                unclosed.Add(close);
                sb.Append(open);
                i = start;
                continue;
            }

            var body = text[start..end];
            i = end + close.Length;
            if (open[0] == '`')
            {
                var code = NormalizeCode(body);
                sb.Append(CodeSlot);
                slots.Add(new Slot(code, NumberInText().Replace(code, NumberMask), IsMath: false));
                continue;
            }

            var tokens = Tokenize(body);
            var exact = Render(ReduceBraces(tokens));
            if (PlainNumber().IsMatch(exact))
            {
                // "$5$" và "5" là một
                sb.Append(exact);
                continue;
            }

            sb.Append(MathSlot);
            slots.Add(new Slot(exact, Render(ReduceBraces(MaskNumbers(tokens))), IsMath: true));
        }

        return (sb.ToString(), slots);
    }

    private static (string? Open, string? Close) Delimiters(string text, int i)
    {
        switch (text[i])
        {
            case '`':
                var length = 1;
                while (i + length < text.Length && text[i + length] == '`')
                {
                    length++;
                }

                var fence = new string('`', length);
                return (fence, fence);
            case '$':
                return i + 1 < text.Length && text[i + 1] == '$' ? ("$$", "$$") : ("$", "$");
            case '\\' when i + 1 < text.Length && text[i + 1] == '(':
                return (@"\(", @"\)");
            case '\\' when i + 1 < text.Length && text[i + 1] == '[':
                return (@"\[", @"\]");
            default:
                return (null, null);
        }
    }

    private static int FindClose(string text, int start, string close)
    {
        for (var at = text.IndexOf(close, start, StringComparison.Ordinal); at >= 0; at = text.IndexOf(close, at + 1, StringComparison.Ordinal))
        {
            // "\$" trong công thức là ký tự đô la; chuỗi ` dài hơn dấu mở không phải dấu đóng
            var escaped = close[0] == '$' && at > start && text[at - 1] == '\\';
            var longerFence = close[0] == '`'
                && ((at > start && text[at - 1] == '`') || (at + close.Length < text.Length && text[at + close.Length] == '`'));
            if (!escaped && !longerFence)
            {
                return at;
            }
        }

        return -1;
    }

    private static string NormalizeCode(string code) =>
        string.Join('\n', code.Split('\n').Select(line => line.TrimEnd())).Trim('\n');

    // ------------------------------------------------------------------ Chữ

    private static string NormalizeProse(string skeleton, bool isStem)
    {
        var text = BoldMarks().Replace(skeleton, "$1");
        text = Whitespace().Replace(text, " ");
        text = SpaceBeforePunctuation().Replace(text, "$1").Trim();
        if (isStem)
        {
            text = QuestionLabel().Replace(text, string.Empty);
        }

        // Không bỏ "!" (giai thừa). Phương án chỉ gồm dấu câu thì giữ nguyên, nếu không "," và "." thành một
        var trimmed = text.TrimEnd('.', ',', ';', ':', '?', ' ');
        return trimmed.Length == 0 ? text : trimmed;
    }

    private static string Fill(string skeleton, List<Slot> slots, bool masked)
    {
        if (slots.Count == 0)
        {
            return skeleton;
        }

        var sb = new StringBuilder(skeleton.Length);
        var next = 0;
        foreach (var c in skeleton)
        {
            sb.Append(c);
            if (c is MathSlot or CodeSlot)
            {
                var slot = slots[next++];
                sb.Append(masked ? slot.Form : slot.Exact).Append(c == MathSlot ? MathEnd : CodeEnd);
            }
        }

        return sb.ToString();
    }

    // ------------------------------------------------------------------ Công thức

    /// <summary>Tách LaTeX thành lệnh hoặc ký tự, bỏ khoảng trắng và các lệnh chỉ để trình bày.</summary>
    private static List<string> Tokenize(string math)
    {
        var tokens = new List<string>(math.Length);
        var i = 0;
        while (i < math.Length)
        {
            var start = i++;
            if (math[start] == '\\' && i < math.Length)
            {
                if (char.IsAsciiLetter(math[i]))
                {
                    while (i < math.Length && char.IsAsciiLetter(math[i]))
                    {
                        i++;
                    }
                }
                else
                {
                    i++;
                }
            }
            else if (char.IsWhiteSpace(math[start]))
            {
                continue;
            }

            var token = math[start..i];
            if (TextCommands.Contains(token) && ReadGroup(math, i) is { } groupEnd)
            {
                tokens.Add(token + Whitespace().Replace(math[i..groupEnd], " "));
                i = groupEnd;
                continue;
            }

            if (token.Length == 2 && token[0] == '\\' && char.IsWhiteSpace(token[1]))
            {
                token = @"\ ";
            }

            if (!IgnoredCommands.Contains(token))
            {
                tokens.Add(CommandAliases.GetValueOrDefault(token, token));
            }
        }

        return tokens;
    }

    /// <summary>Vị trí ngay sau <c>}</c> đóng của nhóm bắt đầu tại <paramref name="start"/>; null nếu không có nhóm.</summary>
    private static int? ReadGroup(string math, int start)
    {
        if (start >= math.Length || math[start] != '{')
        {
            return null;
        }

        var depth = 0;
        for (var i = start; i < math.Length; i++)
        {
            switch (math[i])
            {
                case '\\':
                    i++;
                    break;
                case '{':
                    depth++;
                    break;
                case '}' when --depth == 0:
                    return i + 1;
            }
        }

        return null;
    }

    /// <summary>Bỏ ngoặc nhọn chỉ bao một ký tự hoặc một lệnh: <c>x^{2}</c> → <c>x^2</c>, <c>{,}</c> → <c>,</c>.</summary>
    private static List<string> ReduceBraces(List<string> tokens)
    {
        var result = new List<string>(tokens.Count);
        foreach (var token in tokens)
        {
            if (token == "}" && result.Count >= 2 && result[^2] == "{" && result[^1] is not ("{" or "}"))
            {
                result.RemoveAt(result.Count - 2);
                continue;
            }

            result.Add(token);
        }

        return result;
    }

    /// <summary>
    /// Mỗi số thành một <c>#</c>. LaTeX chỉ lấy một chữ số không có ngoặc làm tham số, nên <c>\frac12</c> là hai số còn
    /// <c>x^{12}</c> là một.
    /// </summary>
    private static List<string> MaskNumbers(List<string> source)
    {
        // "3{,}5" → "3,5" trước, để nhận đúng dấu phẩy thập phân
        var tokens = new List<string>(source.Count);
        foreach (var token in source)
        {
            if (token == "}" && tokens.Count >= 2 && tokens[^1] == "," && tokens[^2] == "{")
            {
                tokens.RemoveAt(tokens.Count - 2);
                continue;
            }

            tokens.Add(token);
        }

        var result = new List<string>(tokens.Count);
        var singleDigits = 0;
        var i = 0;
        while (i < tokens.Count)
        {
            var token = tokens[i];
            if (IsDigit(token))
            {
                result.Add(NumberMask);
                i++;
                if (singleDigits > 0)
                {
                    singleDigits--;
                    continue;
                }

                i = SkipDigits(tokens, i);
                if (i + 1 < tokens.Count && tokens[i] is "." or "," && IsDigit(tokens[i + 1]))
                {
                    i = SkipDigits(tokens, i + 1);
                }

                continue;
            }

            singleDigits = token switch
            {
                @"\frac" => 2,
                "^" or "_" or @"\sqrt" => 1,
                _ => 0,
            };
            result.Add(token switch
            {
                "+" or "-" => SignMask,
                { Length: > 1 } => NumberInText().Replace(token, NumberMask),
                _ => token,
            });
            i++;
        }

        return result;
    }

    private static int SkipDigits(List<string> tokens, int i)
    {
        while (i < tokens.Count && IsDigit(tokens[i]))
        {
            i++;
        }

        return i;
    }

    private static bool IsDigit(string token) => token.Length == 1 && char.IsDigit(token[0]);

    /// <summary>Ghép lại, chỉ giữ khoảng trắng ở chỗ cần để <c>\sin x</c> khác <c>\sinx</c>.</summary>
    private static string Render(List<string> tokens)
    {
        var sb = new StringBuilder();
        var afterCommand = false;
        foreach (var token in tokens)
        {
            if (afterCommand && char.IsAsciiLetter(token[0]))
            {
                sb.Append(' ');
            }

            sb.Append(token);
            afterCommand = token.Length > 1 && token[0] == '\\' && char.IsAsciiLetter(token[^1]);
        }

        return sb.ToString();
    }

    // Giống ExamMarkdownParser.ImageRefs (tầng Application)
    [GeneratedRegex(@"!\[[^\]]*\]\((?<target>[^)\s]+)(?:\s+""[^""]*"")?\)", RegexOptions.CultureInvariant)]
    private static partial Regex ImageReference();

    [GeneratedRegex(@"\*\*(.+?)\*\*", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex BoldMarks();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    [GeneratedRegex(@" ([,.;:?)])", RegexOptions.CultureInvariant)]
    private static partial Regex SpaceBeforePunctuation();

    /// <summary>"Bài 3.5" không phải nhãn.</summary>
    [GeneratedRegex(@"^(?:câu|bài) ?\d+[:.](?!\d) ?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex QuestionLabel();

    [GeneratedRegex(@"^[+-]?\d+(?:[.,]\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainNumber();

    [GeneratedRegex(@"[\u0001\u0003](?<body>[^\u0002\u0004]*)[\u0002\u0004]", RegexOptions.CultureInvariant)]
    private static partial Regex SlotContent();

    [GeneratedRegex(@"\p{L}[\p{L}\p{M}\p{N}]*", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    [GeneratedRegex(@"\d+(?:[.,]\d+)*", RegexOptions.CultureInvariant)]
    private static partial Regex NumberInText();
}
