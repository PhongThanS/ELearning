namespace ELearning.Domain.Exams;

/// <summary>Một chỗ cần bốc câu (quy tắc pool, hoặc một mức của ma trận): bốc <paramref name="Count"/> câu trong các câu ứng viên.</summary>
public sealed record DrawDemand<T>(IReadOnlyList<T> Candidates, int Count);

/// <summary>
/// Xếp câu cho nhiều chỗ bốc sao cho không có hai câu cùng nhóm biến thể (D-106). Đây là bài ghép cặp chỗ bốc với nhóm: bốc
/// lần lượt từng chỗ có thể lấy mất nhóm duy nhất mà chỗ sau cần. Lúc bốc, lúc phát hành và ma trận bốc cố định dùng chung
/// hàm này, nên đề đã qua kiểm tra lúc phát hành thì lúc vào thi luôn bốc đủ.
/// </summary>
public static class VariantGroupDraw
{
    /// <summary>
    /// Số câu khác nhóm lấy được là lớn nhất có thể, không phụ thuộc <paramref name="random"/>. Chỗ nào không đủ thì trả ít hơn
    /// số cần.
    /// </summary>
    /// <param name="groupOf">Nhóm biến thể của câu; null thì câu đứng riêng một nhóm, phân biệt bằng chính đối tượng.</param>
    /// <param name="blockedGroups">Nhóm không được bốc nữa vì đề đã có câu cố định thuộc nhóm.</param>
    /// <param name="random">Null khi chỉ cần biết số lượng.</param>
    public static IReadOnlyList<IReadOnlyList<T>> Pick<T>(
        IReadOnlyList<DrawDemand<T>> demands, Func<T, Guid?> groupOf, IReadOnlySet<Guid> blockedGroups, Random? random)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(demands);
        ArgumentNullException.ThrowIfNull(groupOf);
        ArgumentNullException.ThrowIfNull(blockedGroups);

        // Các câu cùng nhóm của một chỗ gộp thành một lựa chọn, để nhóm nhiều câu không dễ trúng hơn câu đứng riêng
        var choices = demands
            .Select(d => d.Candidates
                .Where(c => groupOf(c) is not { } group || !blockedGroups.Contains(group))
                .GroupBy(object (c) => groupOf(c) is { } group ? group : c)
                .ToDictionary(g => g.Key, g => g.ToArray()))
            .ToArray();
        var slots = choices.Select(c => Shuffled(c.Keys, random)).ToArray();
        var owner = new Dictionary<object, int>();
        foreach (var demand in Shuffled(Enumerable.Range(0, demands.Count), random))
        {
            for (var i = 0; i < demands[demand].Count; i++)
            {
                // Đã không tìm được thêm thì các lần sau cũng không: số câu của chỗ này chỉ giữ nguyên
                if (!TryAssign(demand, slots, owner))
                {
                    break;
                }
            }
        }

        var picked = demands.Select(_ => new List<T>()).ToArray();
        for (var demand = 0; demand < demands.Count; demand++)
        {
            foreach (var slot in slots[demand].Where(s => owner.TryGetValue(s, out var o) && o == demand))
            {
                var sameGroup = choices[demand][slot];
                picked[demand].Add(sameGroup.Length == 1 || random is null ? sameGroup[0] : sameGroup[random.Next(sameGroup.Length)]);
            }
        }

        return picked;
    }

    /// <summary>
    /// Lấy thêm một nhóm cho <paramref name="start"/>: nhóm còn trống, hoặc nhóm mà chỗ đang giữ nó đổi được sang nhóm khác
    /// (tìm theo chiều rộng, mỗi chỗ xét một lần).
    /// </summary>
    private static bool TryAssign(int start, object[][] slots, Dictionary<object, int> owner)
    {
        // Chỗ đang xét → (chỗ hỏi nó, nhóm bị hỏi)
        var askedBy = new Dictionary<int, (int Demand, object Slot)>();
        var queue = new Queue<int>([start]);
        while (queue.TryDequeue(out var demand))
        {
            foreach (var slot in slots[demand])
            {
                if (owner.TryGetValue(slot, out var holder))
                {
                    if (holder != start && askedBy.TryAdd(holder, (demand, slot)))
                    {
                        queue.Enqueue(holder);
                    }

                    continue;
                }

                // Chuyền ngược: chỗ này nhận nhóm trống, trả nhóm cũ cho chỗ đã hỏi nó
                var free = slot;
                var receiver = demand;
                while (receiver != start)
                {
                    var (asker, released) = askedBy[receiver];
                    owner[free] = receiver;
                    free = released;
                    receiver = asker;
                }

                owner[free] = start;
                return true;
            }
        }

        return false;
    }

    private static TItem[] Shuffled<TItem>(IEnumerable<TItem> items, Random? random)
    {
        var array = items.ToArray();
        random?.Shuffle(array);
        return array;
    }
}
