namespace ELearning.Domain.Enums;

/// <summary>Kiểu giống nhau của hai câu hỏi (D-104). Thứ tự là thứ tự cần xem trước.</summary>
public enum QuestionMatchKind
{
    /// <summary>Đề, hình, phương án giống hệt nhưng đáp án khác: nhiều khả năng một câu sai đáp án.</summary>
    AnswerConflict = 1,

    /// <summary>Đề, hình, phương án và đáp án giống hệt.</summary>
    Exact = 2,

    /// <summary>
    /// Đề, hình, phương án chỉ giống hệt khi bỏ qua hoa thường của lời văn; không xét đáp án. Có thể là một câu gõ hai lần,
    /// có thể là hai câu khác nhau (kiểu gen AA và Aa).
    /// </summary>
    CaseOnly = 3,

    /// <summary>Cùng lời văn, chỉ khác số liệu; ở màn rà gồm cả chỉ khác công thức và chỉ khác hình.</summary>
    SameForm = 4,

    /// <summary>Gần giống theo phần trăm (<c>pg_trgm</c>). Chỉ có ở màn rà câu trùng (D-105), không cảnh báo khi thêm câu.</summary>
    Similar = 5,
}
