namespace ELearning.Application.EssayPackages;

internal sealed record PlannedItem(Guid AttemptQuestionId, Guid AnswerId, Guid ExamQuestionId, int AnswerChars, int ImageCount, long ImageBytes);

internal static class EssayPackagePlanner
{
    /// <summary>Chia theo thứ tự cho trước; mỗi phần có ít nhất một bài và không tách một bài ra hai phần.</summary>
    public static List<List<PlannedItem>> Split(IEnumerable<PlannedItem> items)
    {
        var parts = new List<List<PlannedItem>>();
        var (bytes, chars) = (0L, 0);
        foreach (var item in items)
        {
            if (parts.Count == 0
                || parts[^1].Count >= EssayPackageLimits.MaxItemsPerPart
                || bytes + item.ImageBytes > EssayPackageLimits.MaxImageBytesPerPart
                || chars + item.AnswerChars > EssayPackageLimits.MaxAnswerCharsPerPart)
            {
                parts.Add([]);
                (bytes, chars) = (0, 0);
            }

            parts[^1].Add(item);
            bytes += item.ImageBytes;
            chars += item.AnswerChars;
        }

        return parts;
    }
}
