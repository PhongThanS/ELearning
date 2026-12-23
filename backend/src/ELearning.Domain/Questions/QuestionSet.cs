using System.Text;
using ELearning.Domain.Common;

namespace ELearning.Domain.Questions;

/// <summary>
/// "Ngân hàng nhỏ" (D-81): các câu của một lần nhập file đề, để lập pool ngẫu nhiên chỉ từ file đó. Câu vẫn nằm trong
/// ngân hàng chung; mỗi câu thuộc tối đa một ngân hàng nhỏ (<see cref="Question.QuestionSetId"/>).
/// </summary>
public sealed class QuestionSet : Entity
{
    public const int MaxNameLength = 300;
    public const int MaxFileNameLength = 255;

    private QuestionSet()
    {
    }

    /// <summary>Tên lấy theo thứ tự: tiêu đề trong file, tên file bỏ đuôi, <paramref name="fallbackName"/>.</summary>
    public QuestionSet(string? title, string? fileName, string fallbackName, Guid createdBy, DateTime createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fallbackName);
        var file = BaseName(fileName);
        SourceFileName = Clean(file, MaxFileNameLength);
        Name = Clean(title, MaxNameLength) ?? Clean(Path.GetFileNameWithoutExtension(file), MaxNameLength) ?? fallbackName;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public string Name { get; private set; } = null!;

    public string? SourceFileName { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    /// <summary>Bỏ thư mục phía trước; client có thể chạy Windows trong khi server chạy Linux nên tách cả hai dấu.</summary>
    private static string? BaseName(string? fileName) => fileName?[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>NFC, bỏ ký tự điều khiển và khoảng trắng thừa, cắt theo độ dài cột; rỗng thì null.</summary>
    private static string? Clean(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var visible = string.Concat(text.Normalize(NormalizationForm.FormC).Select(c => char.IsControl(c) ? ' ' : c));
        var cleaned = string.Join(' ', visible.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (cleaned.Length > maxLength)
        {
            // Không cắt giữa một cặp surrogate: PostgreSQL từ chối chuỗi UTF-16 hỏng
            var end = char.IsHighSurrogate(cleaned[maxLength - 1]) ? maxLength - 1 : maxLength;
            cleaned = cleaned[..end].TrimEnd();
        }

        return cleaned.Length == 0 ? null : cleaned;
    }
}
