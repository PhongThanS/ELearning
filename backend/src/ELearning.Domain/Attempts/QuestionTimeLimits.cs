using ELearning.Domain.Enums;

namespace ELearning.Domain.Attempts;

/// <summary>
/// Ngưỡng "làm lâu" của một câu khi xem lại bài (docs/02-nghiep-vu.md mục 6.8), theo loại câu và mức độ của câu gốc:
/// Đúng / sai 10 phút; Trả lời ngắn mức 3 → 5 phút, mức 4 trở lên → 10 phút; Chọn đáp án mức 1–2 → 1 phút,
/// mức 3 → 5 phút, mức 4 trở lên → 10 phút. Các trường hợp còn lại (tự luận, trả lời ngắn mức 1–2, câu chưa có mức) không nhắc.
/// </summary>
public static class QuestionTimeLimits
{
    public static int? SlowThresholdSeconds(QuestionType type, QuestionDifficulty? difficulty)
    {
        var level = difficulty is { } d ? (int)d : (int?)null;
        return type switch
        {
            QuestionType.TrueFalse => 10 * 60,
            QuestionType.FillIn => level switch
            {
                3 => 5 * 60,
                >= 4 => 10 * 60,
                _ => null,
            },
            QuestionType.SingleChoice or QuestionType.MultipleChoice => level switch
            {
                1 or 2 => 60,
                3 => 5 * 60,
                >= 4 => 10 * 60,
                _ => null,
            },
            _ => null,
        };
    }
}
