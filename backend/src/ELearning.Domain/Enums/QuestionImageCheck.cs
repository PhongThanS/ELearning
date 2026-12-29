namespace ELearning.Domain.Enums;

/// <summary>Kết quả so hình của hai câu hỏi (D-104).</summary>
public enum QuestionImageCheck
{
    /// <summary>Cả hai câu không có hình.</summary>
    None = 1,

    Same = 2,

    Different = 3,

    /// <summary>Có hình chưa đính kèm hoặc trình duyệt không gửi mã băm: chưa so được.</summary>
    Unknown = 4,
}
