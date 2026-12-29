using ELearning.Domain.Common;
using ELearning.Domain.Enums;

namespace ELearning.Domain.Questions;

/// <summary>
/// Hai câu giống nhau do job nền dò ra (D-105), mỗi cặp một dòng, câu có Id nhỏ đứng bên trái. Job ghi phần kết quả dò; người
/// soạn chỉ ghi quyết định "không trùng".
/// </summary>
public sealed class QuestionPair : Entity
{
    private QuestionPair()
    {
    }

    public Guid LeftQuestionId { get; private set; }

    public Guid RightQuestionId { get; private set; }

    public QuestionMatchKind Kind { get; private set; }

    /// <summary>Phần trăm giống nhau; chỉ hai câu có đề, hình và phương án giống hệt mới là 100.</summary>
    public int Similarity { get; private set; }

    public QuestionImageCheck ImageCheck { get; private set; }

    /// <summary>
    /// False: hai câu không còn giống nhau hoặc một câu vừa sửa và chưa dò lại. Dòng chỉ được giữ để quyết định "không trùng" có
    /// hiệu lực trở lại nếu nội dung về như cũ.
    /// </summary>
    public bool IsDetected { get; private set; }

    /// <summary>Khác null: đã đánh dấu "không trùng".</summary>
    public DateTime? DismissedAt { get; private set; }

    /// <summary>Null khi tài khoản đã bị xóa (D-41).</summary>
    public Guid? DismissedBy { get; private set; }

    /// <summary>Dấu nội dung của câu trái lúc quyết định; khác dấu hiện tại thì cặp được xét lại.</summary>
    public Guid? LeftStamp { get; private set; }

    public Guid? RightStamp { get; private set; }

    /// <summary>Đang có quyết định "không trùng" còn hiệu lực: nội dung hai câu vẫn như lúc quyết định.</summary>
    public bool IsDismissedFor(Guid? leftStamp, Guid? rightStamp) =>
        DismissedAt is not null && LeftStamp == leftStamp && RightStamp == rightStamp;

    public void Dismiss(Guid leftStamp, Guid rightStamp, Guid by, DateTime now)
    {
        LeftStamp = leftStamp;
        RightStamp = rightStamp;
        DismissedBy = by;
        DismissedAt = now;
    }

    public void Reopen()
    {
        LeftStamp = null;
        RightStamp = null;
        DismissedBy = null;
        DismissedAt = null;
    }
}
