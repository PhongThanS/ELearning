namespace ELearning.Domain.Questions;

/// <summary>
/// Dữ liệu so trùng của một câu hỏi (D-104), 1–1 với <see cref="Question"/>. Bảng riêng để tính bù cho câu cũ không đổi
/// <c>RowVersion</c> của câu: đổi thì mọi bản nháp báo nhầm "Câu gốc đã thay đổi".
/// </summary>
public sealed class QuestionFingerprint
{
    /// <summary>Tăng khi đổi quy tắc trong <see cref="QuestionTextNormalizer"/> hoặc <see cref="QuestionContentKeys"/>: job nền tự tính lại câu cũ.</summary>
    public const int CurrentRuleVersion = 4;

    private QuestionFingerprint()
    {
    }

    internal QuestionFingerprint(QuestionContentKeys keys) => Set(keys);

    public Guid QuestionId { get; private set; }

    public int RuleVersion { get; private set; }

    public Guid StemHash { get; private set; }

    public Guid FormHash { get; private set; }

    /// <summary>Đề sau khi thay cả công thức bằng một ký hiệu; null khi không áp dụng.</summary>
    public Guid? OutlineHash { get; private set; }

    public Guid TextHash { get; private set; }

    public Guid FoldedTextHash { get; private set; }

    public Guid ContentHash { get; private set; }

    public Guid AnswerHash { get; private set; }

    public Guid? ImageHash { get; private set; }

    public int ImageCount { get; private set; }

    /// <summary>Dấu nội dung (D-105), xem <see cref="QuestionContentKeys.StampHash"/>.</summary>
    public Guid StampHash { get; private set; }

    /// <summary>Văn bản đem đo độ giống bằng <c>pg_trgm</c>.</summary>
    public string CompareText { get; private set; } = string.Empty;

    /// <summary>Lần dò cặp câu giống gần nhất (D-105). Null: câu mới, vừa sửa nội dung hoặc cần dò lại; job nền sẽ dò.</summary>
    public DateTime? PairsScannedAt { get; private set; }

    internal void Set(QuestionContentKeys keys)
    {
        if (RuleVersion != CurrentRuleVersion || StampHash != keys.StampHash)
        {
            PairsScannedAt = null;
        }

        RuleVersion = CurrentRuleVersion;
        StemHash = keys.StemHash;
        FormHash = keys.FormHash;
        OutlineHash = keys.OutlineHash;
        TextHash = keys.TextHash;
        FoldedTextHash = keys.FoldedTextHash;
        ContentHash = keys.ContentHash;
        AnswerHash = keys.AnswerHash;
        ImageHash = keys.ImageHash;
        ImageCount = keys.ImageCount;
        StampHash = keys.StampHash;
        CompareText = keys.CompareText;
    }
}
