using ELearning.Domain.Enums;

namespace ELearning.Domain.Exams;

/// <summary>Chọn câu cho đề luyện cá nhân (D-64): rải đều mức độ từ dễ đến khó.</summary>
public static class PracticeQuestionPicker
{
    /// <summary>
    /// Bốc ngẫu nhiên tối đa <paramref name="count"/> câu, trả về theo thứ tự dễ → khó (câu chưa gắn mức độ xếp cuối).
    /// Ngân hàng có nhiều mức hơn số câu: lấy các mức cách đều, luôn gồm mức dễ nhất và khó nhất.
    /// Ít mức hơn: lấy xoay vòng từng mức cho đến đủ số câu.
    /// </summary>
    public static IReadOnlyList<T> Pick<T>(
        IReadOnlyList<T> candidates, Func<T, QuestionDifficulty?> difficulty, int count, Random random)
    {
        var shuffled = candidates.ToArray();
        random.Shuffle(shuffled);
        var levels = shuffled
            .Where(q => difficulty(q) is not null)
            .GroupBy(q => difficulty(q)!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new Queue<T>(g))
            .ToList();

        var picked = new List<T>(count);
        if (levels.Count > count && count > 1)
        {
            for (var i = 0; i < count; i++)
            {
                var index = (int)Math.Round(i * (levels.Count - 1) / (double)(count - 1), MidpointRounding.AwayFromZero);
                picked.Add(levels[index].Dequeue());
            }
        }
        else
        {
            while (picked.Count < count && levels.Exists(l => l.Count > 0))
            {
                foreach (var level in levels.Where(l => l.Count > 0))
                {
                    if (picked.Count < count)
                    {
                        picked.Add(level.Dequeue());
                    }
                }
            }
        }

        // Thiếu câu có mức độ thì bù bằng câu chưa phân mức
        picked.AddRange(shuffled.Where(q => difficulty(q) is null).Take(count - picked.Count));
        return picked.OrderBy(q => difficulty(q) ?? (QuestionDifficulty)int.MaxValue).ToList();
    }
}
