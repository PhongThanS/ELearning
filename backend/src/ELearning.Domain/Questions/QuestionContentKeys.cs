using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ELearning.Domain.Enums;
using ELearning.Domain.Grading;

namespace ELearning.Domain.Questions;

/// <summary>Một ảnh khi so câu trùng. <c>Key</c> giống nhau là cùng một ảnh.</summary>
/// <param name="IsKnown">False: chưa xác định được là ảnh nào trong kho (chưa đính kèm, thiếu mã băm).</param>
public readonly record struct QuestionImageKey(string Key, bool IsKnown);

/// <summary>
/// Các mã băm để so hai câu hỏi (docs/02-nghiep-vu.md mục 1.7, D-104). Không gồm mã, chuyên đề, độ khó, tag, lời giải, gợi ý.
/// Loại câu nằm trong mã băm nên hai câu khác loại không bao giờ khớp.
/// </summary>
/// <param name="StemHash">Đề, không tính hình và hoa thường của lời văn: đề chỉ khác hoa thường không phải "khác số liệu".</param>
/// <param name="FormHash">Đề sau khi thay mọi số bằng một ký hiệu: khớp nhau mà <paramref name="StemHash"/> khác là "cùng dạng, khác số liệu".</param>
/// <param name="OutlineHash">
/// Đề sau khi thay cả công thức bằng một ký hiệu; null khi không có công thức hoặc lời văn quá ngắn. Chỉ dùng ở màn rà câu trùng.
/// </param>
/// <param name="TextHash">Đề và phương án, không tính hình.</param>
/// <param name="FoldedTextHash">Như <paramref name="TextHash"/> nhưng không tính hoa thường của lời văn.</param>
/// <param name="ContentHash">Đề, phương án và hình.</param>
/// <param name="AnswerHash">Đáp án.</param>
/// <param name="ImageHash">Danh sách hình; null khi câu không có hình.</param>
/// <param name="CompareText">Đề và phương án để đo độ giống bằng <c>pg_trgm</c>; rỗng khi đề chỉ có hình.</param>
public sealed partial record QuestionContentKeys(
    Guid StemHash,
    Guid FormHash,
    Guid? OutlineHash,
    Guid TextHash,
    Guid FoldedTextHash,
    Guid ContentHash,
    Guid AnswerHash,
    Guid? ImageHash,
    int ImageCount,
    bool HasUnknownImage,
    bool HasUnknownOptionImage,
    string CompareText)
{
    /// <summary>
    /// Dấu của mọi thứ làm nên hai câu "không trùng" (D-105): đề, hình, phương án, đáp án, phân biệt hoa thường. Đổi thì quyết
    /// định "không trùng" hết hiệu lực.
    /// </summary>
    public Guid StampHash { get; } = Hash(ContentHash.ToString("N"), AnswerHash.ToString("N"));

    private const string MediaScheme = "media:";

    /// <summary>Số chữ số thập phân của đáp án số trong database.</summary>
    private const int AnswerDecimals = 10;

    // Nội dung sau chuẩn hóa không còn ký tự điều khiển này
    private const char ItemSeparator = '\u001E';
    private const char FieldSeparator = '\u001F';

    /// <param name="resolveImage">Đổi đích của ảnh (<c>media:…</c>, tên file) thành khóa so sánh; null thì dùng <see cref="ResolveStoredImage"/>.</param>
    public static QuestionContentKeys Compute(QuestionData data, Func<string, QuestionImageKey>? resolveImage = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        resolveImage ??= ResolveStoredImage;
        var type = data.QuestionType.ToString();
        var stem = QuestionTextNormalizer.Normalize(data.Content, isStem: true);
        var stemImages = stem.Images.Select(resolveImage).Distinct().ToList();
        var options = data.Options.Select(o => ToOptionKey(o, resolveImage)).ToList();

        var foldedOptions = options.Select(o => o.Folded).ToList();

        // "Cả A và B" chỉ đúng nghĩa khi các phương án giữ nguyên chỗ
        if (!options.Exists(o => RefersToOtherOptions(o.Folded)))
        {
            // Xếp riêng: thứ tự của "AA", "Ab" khác thứ tự của "aa", "Ab"
            foldedOptions.Sort(StringComparer.Ordinal);
            options = [.. options.OrderBy(o => o.Text, StringComparer.Ordinal).ThenBy(o => o.Images, StringComparer.Ordinal)];
        }

        var stemImageKeys = Join(stemImages.Select(i => i.Key));
        var optionImages = options.SelectMany(o => o.ImageKeys).ToList();
        var imageCount = stemImages.Count + optionImages.Count;
        return new QuestionContentKeys(
            Hash(type, stem.Folded),
            Hash(type, stem.Form),
            stem.Outline is null ? null : Hash(type, stem.Outline),
            Hash([type, stem.Exact, .. options.Select(o => o.Text)]),
            Hash([type, stem.Folded, .. foldedOptions]),
            Hash([type, stem.Exact, stemImageKeys, .. options.Select(o => o.Key)]),
            HashAnswer(data, options),
            imageCount == 0
                ? null
                : Hash([stemImageKeys, .. options.Select(o => o.Images).Where(i => i.Length > 0).Order(StringComparer.Ordinal)]),
            imageCount,
            stemImages.Exists(i => !i.IsKnown) || optionImages.Exists(i => !i.IsKnown),
            optionImages.Exists(i => !i.IsKnown),
            // Đề chụp ảnh, phương án ghi "A", "B", "C", "D": chữ của phương án không nói câu hỏi gì, đừng so bằng chữ
            QuestionTextNormalizer.ToCompareText(stem.Folded).Length == 0
                ? string.Empty
                : QuestionTextNormalizer.ToCompareText(string.Join(' ', [stem.Folded, .. foldedOptions])));
    }

    /// <summary>Ảnh đã lưu so theo mã <c>media:&lt;id&gt;</c>: cùng một file luôn có cùng mã (D-27). Đích khác thì chưa so được.</summary>
    public static QuestionImageKey ResolveStoredImage(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.StartsWith(MediaScheme, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(target.AsSpan(MediaScheme.Length), out var id)
            ? StoredImage(id)
            : new QuestionImageKey("?" + target.ToLowerInvariant(), IsKnown: false);
    }

    public static QuestionImageKey StoredImage(Guid mediaId) => new(mediaId.ToString("D"), IsKnown: true);

    /// <summary>Phương án nhắc tới phương án khác. Nhận nhầm chỉ làm hạ mức cảnh báo nên bắt rộng.</summary>
    private static bool RefersToOtherOptions(string normalizedOption) =>
        OptionReference().IsMatch(QuestionTextNormalizer.ProseOf(normalizedOption));

    private static OptionKey ToOptionKey(OptionData option, Func<string, QuestionImageKey> resolveImage)
    {
        var text = QuestionTextNormalizer.Normalize(option.Content, isStem: false);
        var images = text.Images.Select(resolveImage).Distinct().ToList();
        return new OptionKey(text.Exact, text.Folded, Join(images.Select(i => i.Key)), images, option.IsCorrect);
    }

    private static Guid HashAnswer(QuestionData data, List<OptionKey> options)
    {
        switch (data.QuestionType)
        {
            case QuestionType.FillIn when data.AnswerDataType == AnswerDataType.Number:
                return Hash("NUMBER", Number(data.CorrectAnswerNumber), Number(data.NumericTolerance));
            case QuestionType.FillIn:
                var accepted = data.AcceptedAnswers
                    .Select(a => AnswerNormalizer.Normalize(a, data.CaseSensitive, data.IgnoreAccent))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal);
                return Hash(["TEXT", data.CaseSensitive ? "1" : "0", data.IgnoreAccent ? "1" : "0", .. accepted]);
            case QuestionType.Essay:
                return Hash("ESSAY");
            default:
                // Nội dung của phương án đúng, không phải chữ cái
                return Hash(["OPTIONS", .. options.Where(o => o.IsCorrect).Select(o => o.Key).Order(StringComparer.Ordinal)]);
        }
    }

    /// <summary>3,50 và 3.5 là một; làm tròn như cột trong database để câu sắp lưu khớp với câu đã lưu.</summary>
    private static string Number(decimal? value)
    {
        var rounded = Math.Round(value ?? 0m, AnswerDecimals, MidpointRounding.AwayFromZero);
        return rounded == 0 ? "0" : rounded.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    private static string Join(IEnumerable<string> keys) => string.Join(FieldSeparator, keys);

    /// <summary>128 bit đầu của SHA-256: đủ để coi như không trùng ngẫu nhiên, vừa một cột <c>uuid</c>.</summary>
    private static Guid Hash(params IEnumerable<string> parts) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(ItemSeparator, parts))).AsSpan(0, 16), bigEndian: true);

    private sealed record OptionKey(string Text, string Folded, string Images, IReadOnlyList<QuestionImageKey> ImageKeys, bool IsCorrect)
    {
        public string Key => $"{Text}{FieldSeparator}{Images}";
    }

    [GeneratedRegex(
        """
        (?<![\p{L}\p{N}])(?:
            (?:cả|chỉ|chỉ\s+có|gồm|đáp\s+án|phương\s+án|lựa\s+chọn|mệnh\s+đề|khẳng\s+định|phát\s+biểu|câu|ý)\s+[a-j](?![\p{L}\p{N}])
          | [a-j]\s*(?:,|và|hoặc|hay)\s*[a-j](?![\p{L}\p{N}])
          | [a-j]\s+(?:đúng|sai|đều)(?!\p{L})
          | (?:đáp\s+án|phương\s+án|lựa\s+chọn|mệnh\s+đề|khẳng\s+định|phát\s+biểu|câu|ý)\s+(?:ở\s+)?(?:trên|dưới|còn\s+lại|khác|kia)(?!\p{L})
          | cả\s+(?:hai|ba|bốn|năm|\d+)\s+(?:đáp\s+án|phương\s+án|lựa\s+chọn|mệnh\s+đề|khẳng\s+định|phát\s+biểu|câu|ý|đều|trên)(?!\p{L})
          | (?:(?:ở|nêu|kể)\s+trên|trên\s+đây)(?!\p{L})
        )
        """,
        RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex OptionReference();
}
