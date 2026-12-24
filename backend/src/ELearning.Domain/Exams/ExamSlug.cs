using System.Globalization;
using System.Text;

namespace ELearning.Domain.Exams;

/// <summary>Địa chỉ trang đề theo tên (D-91, docs/02-nghiep-vu.md mục 4.9). Tách khỏi phần bỏ dấu của chấm điểm.</summary>
public static class ExamSlug
{
    /// <summary>Độ dài cột: slug gốc cộng tiền tố và số thứ tự khi trùng.</summary>
    public const int MaxLength = 120;

    /// <summary>Độ dài tối đa của phần lấy từ tên đề.</summary>
    public const int MaxNameLength = 100;

    private const string Fallback = "de-thi";
    private const string ReservedPrefix = "de-";

    // Trùng route cố định của trang học viên: /student/exams/assigned, /student/exams/sections/{id}
    private static readonly string[] Reserved = ["assigned", "sections"];

    /// <summary>Slug gốc theo tên đề, chưa xét trùng; tên không có ký tự dùng được thì lấy theo mã đề.</summary>
    public static string Create(string name, string code)
    {
        var slug = Convert(name);
        if (slug.Length == 0)
        {
            slug = Convert(code);
        }

        if (slug.Length == 0)
        {
            return Fallback;
        }

        // Địa chỉ mở được bằng cả mã dài nên slug không được đọc thành GUID
        return Reserved.Contains(slug, StringComparer.OrdinalIgnoreCase) || Guid.TryParse(slug, out _) ? ReservedPrefix + slug : slug;
    }

    /// <summary>Slug gốc nếu còn trống, không thì thêm số nhỏ nhất còn trống từ 2. <paramref name="taken"/> ở dạng chữ thường.</summary>
    public static string MakeUnique(string slug, IReadOnlySet<string> taken)
    {
        var candidate = slug;
        for (var number = 2; taken.Contains(Normalize(candidate)); number++)
        {
            candidate = string.Create(CultureInfo.InvariantCulture, $"{slug}-{number}");
        }

        return candidate;
    }

    /// <summary>Dạng để tra và so trùng (không phân biệt hoa / thường).</summary>
    public static string Normalize(string slug) => slug.ToLowerInvariant();

    /// <summary>Chuỗi trên URL có thể là slug không; chuỗi quá dài hoặc có ký tự lạ thì không cần tra database.</summary>
    public static bool IsValid(string? value) =>
        value is { Length: > 0 and <= MaxLength } && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static string Convert(string text)
    {
        var slug = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormKD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            // Các chữ này không tách dấu được bằng Unicode
            var letter = c switch
            {
                'đ' or 'ð' => 'd',
                'Đ' or 'Ð' or 'Ɖ' => 'D',
                _ => c,
            };
            if (char.IsAsciiLetterOrDigit(letter))
            {
                slug.Append(letter);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        return Shorten(slug.ToString().TrimEnd('-'));
    }

    /// <summary>Cắt ở cuối từ gần nhất; một từ dài quá thì cắt thẳng.</summary>
    private static string Shorten(string slug)
    {
        if (slug.Length <= MaxNameLength)
        {
            return slug;
        }

        var end = slug.LastIndexOf('-', MaxNameLength);
        return slug[..(end > 0 ? end : MaxNameLength)];
    }
}
