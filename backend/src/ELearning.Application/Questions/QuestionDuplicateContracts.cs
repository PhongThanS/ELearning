using ELearning.Domain.Enums;

namespace ELearning.Application.Questions;

public enum QuestionMatchSource
{
    /// <summary>Câu đã có trong ngân hàng.</summary>
    Bank = 1,

    /// <summary>Câu đứng trước trong cùng file đang nhập.</summary>
    File = 2,
}

/// <summary>
/// Một câu giống câu đang xét (D-104). Không có nội dung câu: người có quyền thêm câu chưa chắc có quyền xem ngân hàng.
/// </summary>
/// <param name="QuestionId">Null khi <paramref name="Source"/> là FILE, như <paramref name="Code"/> và <paramref name="IsActive"/>.</param>
/// <param name="FileIndex">Chỉ có khi <paramref name="Source"/> là FILE: số thứ tự câu (Markdown) hoặc số dòng (Excel).</param>
public sealed record QuestionMatch(
    QuestionMatchSource Source,
    Guid? QuestionId,
    string? Code,
    bool? IsActive,
    int? FileIndex,
    QuestionMatchKind Kind,
    QuestionImageCheck ImageCheck);

/// <param name="Ready">False: còn câu trong kho chưa tính xong dữ liệu so trùng, kết quả có thể thiếu.</param>
/// <param name="Total">Tổng số câu giống, kể cả câu không nêu trong <paramref name="Matches"/>.</param>
public sealed record DuplicateCheckResult(bool Ready, int Total, IReadOnlyList<QuestionMatch> Matches);

/// <param name="FileIndex">Số thứ tự câu hoặc số dòng trong file.</param>
public sealed record DuplicateCandidate(int FileIndex, QuestionInput Input);

public sealed record DuplicateMatches(int Total, IReadOnlyList<QuestionMatch> Items)
{
    public static DuplicateMatches None { get; } = new(0, []);

    /// <summary>Có câu giống hệt, kể cả khác đáp án hoặc chỉ khác hoa thường; "cùng dạng" không tính.</summary>
    public bool HasDuplicate => Items.Any(m => m.Kind is QuestionMatchKind.Exact or QuestionMatchKind.AnswerConflict or QuestionMatchKind.CaseOnly);
}

/// <summary>Kết quả so cả file; chỉ gồm các câu có câu giống.</summary>
public sealed record FileDuplicateReport(bool Ready, IReadOnlyDictionary<int, DuplicateMatches> Matches)
{
    /// <summary>Số câu của file có ít nhất một câu giống hệt hoặc chỉ khác hoa thường.</summary>
    public int DuplicateCount => Matches.Values.Count(m => m.HasDuplicate);

    public DuplicateMatches For(int fileIndex) => Matches.GetValueOrDefault(fileIndex, DuplicateMatches.None);
}
