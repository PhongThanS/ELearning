using ELearning.Domain.Enums;

namespace ELearning.Application.Attempts;

/// <summary>Học viên thấy gì với một lượt thi đã nộp.</summary>
public sealed record ResultVisibility(bool ScoreVisible, bool ReviewAvailable, DateTime? ReviewAvailableAt);

/// <summary>
/// Khi nào "xem sau khi đóng đề" được mở (D-78): giờ đóng cuối của đề đã qua và không còn lượt nào đang làm.
/// </summary>
public readonly record struct ReviewWindow(DateTime? LastCloseAt, bool HasInProgress)
{
    public bool IsOpen(DateTime now) => !HasInProgress && LastCloseAt is { } at && at <= now;
}

/// <summary>
/// Chính sách hiển thị điểm và xem lại bài (D-09, docs/02-nghiep-vu.md mục 7).
/// Xem lại bài luôn kèm điểm: phải thỏa cả hai chính sách.
/// </summary>
public static class ResultPolicy
{
    /// <summary>
    /// Học viên thuộc nhiều lớp được gán đề (D-65): chỉ cần một chính sách cho xem lại là được xem.
    /// <paramref name="reviewPolicies"/> không được rỗng.
    /// </summary>
    public static ResultVisibility EvaluateAny(
        AttemptStatus status,
        ScoreVisibility scoreVisibility,
        IReadOnlyCollection<ReviewPolicy> reviewPolicies,
        DateTime? examEndAt,
        ReviewWindow window,
        int usedAttempts,
        int allowedAttempts,
        DateTime now)
    {
        var all = reviewPolicies
            .Select(p => Evaluate(status, scoreVisibility, p, examEndAt, usedAttempts, allowedAttempts, now, window))
            .ToList();
        return all.Find(v => v.ReviewAvailable) ?? all.Find(v => v.ReviewAvailableAt is not null) ?? all[0];
    }

    /// <summary>
    /// Điểm theo giờ đóng chung <paramref name="examEndAt"/>, xem lại theo <paramref name="window"/>. Bỏ trống
    /// <paramref name="window"/> thì xem lại cũng theo giờ chung: chỉ dùng khi nơi gọi chỉ cần <c>ScoreVisible</c>.
    /// </summary>
    public static ResultVisibility Evaluate(
        AttemptStatus status,
        ScoreVisibility scoreVisibility,
        ReviewPolicy reviewPolicy,
        DateTime? examEndAt,
        int usedAttempts,
        int allowedAttempts,
        DateTime now,
        ReviewWindow? window = null)
    {
        if (status is not (AttemptStatus.Submitted or AttemptStatus.AutoSubmitted))
        {
            return new ResultVisibility(false, false, null);
        }

        var ended = examEndAt is { } end && end <= now;
        var scoreVisible = scoreVisibility switch
        {
            ScoreVisibility.Immediate => true,
            ScoreVisibility.AfterExamEnd => ended,
            _ => false,
        };

        var review = window ?? new ReviewWindow(examEndAt, false);
        var reviewOpen = review.IsOpen(now);
        var reviewAllowed = reviewPolicy switch
        {
            ReviewPolicy.AfterSubmit => true,
            ReviewPolicy.AfterExamEnd => reviewOpen,
            ReviewPolicy.AfterLastAttempt => reviewOpen || usedAttempts >= allowedAttempts,
            _ => false,
        };

        var reviewAvailable = scoreVisible && reviewAllowed;

        // Thời điểm sẽ được xem lại: mốc muộn nhất trong các mốc còn phải chờ. Chỉ còn chờ lượt đang làm (không biết khi nào xong)
        // hoặc mốc chưa có giờ thì để trống.
        DateTime? reviewAt = null;
        if (!reviewAvailable && reviewPolicy != ReviewPolicy.Never && scoreVisibility != ScoreVisibility.Hidden)
        {
            var waits = new List<DateTime?>();
            if (!scoreVisible)
            {
                waits.Add(examEndAt);
            }

            if (!reviewAllowed && !(review.LastCloseAt <= now))
            {
                waits.Add(review.LastCloseAt);
            }

            reviewAt = waits.Contains(null) || waits.Count == 0 ? null : waits.Max();
        }

        return new ResultVisibility(scoreVisible, reviewAvailable, reviewAt);
    }
}
