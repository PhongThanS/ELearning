using System.ComponentModel.DataAnnotations;

namespace ELearning.Application.Common.Options;

/// <summary>Tìm câu trùng trong ngân hàng (D-104). Section "QuestionSimilarity".</summary>
public sealed class QuestionSimilarityOptions
{
    public const string SectionName = "QuestionSimilarity";

    /// <summary>
    /// Tắt thì câu có từ trước D-104 không được tính dữ liệu so trùng (câu mới vẫn tính lúc lưu) và màn "Rà câu trùng" không có
    /// thêm cặp mới.
    /// </summary>
    public bool WorkerEnabled { get; init; } = true;

    /// <summary>Số câu tính bù mỗi lô.</summary>
    [Range(1, 1000)]
    public int BatchSize { get; init; } = 100;

    /// <summary>Nghỉ ít nhất chừng này giữa hai lô (mili giây).</summary>
    [Range(0, 60_000)]
    public int BatchPauseMs { get; init; } = 200;

    /// <summary>
    /// Sau mỗi lô nghỉ gấp chừng này lần thời gian lô vừa chạy, để job chỉ dùng một phần nhỏ CPU của PostgreSQL: nghỉ gấp 9 là
    /// khoảng 1/10 một nhân. Máy càng bận thì lô càng lâu và càng nghỉ nhiều. 0 = chỉ nghỉ <see cref="BatchPauseMs"/>.
    /// Đo với PostgreSQL một CPU, 300 học sinh: xem docs/09-van-hanh.md mục 5.11.
    /// </summary>
    [Range(0, 100)]
    public int RestFactor { get; init; } = 9;

    /// <summary>Chu kỳ tìm câu chưa có dữ liệu so trùng hoặc chưa dò cặp (giây). Cặp mới hiện trên màn rà chậm nhất sau chu kỳ này.</summary>
    [Range(1, 86_400)]
    public int PollSeconds { get; init; } = 60;

    /// <summary>
    /// Số câu dò cặp mỗi lô; nặng hơn tính dữ liệu so trùng nên lô nhỏ hơn. Nhỏ nữa thì không tốt hơn: đo với 5 câu mỗi lô,
    /// các đợt chạy dày hơn làm bài thi chậm hơn.
    /// </summary>
    [Range(1, 200)]
    public int PairBatchSize { get; init; } = 20;

    /// <summary>
    /// Từ chừng này lượt đang làm bài trở lên thì mỗi <see cref="PollSeconds"/> chỉ dò cặp cho một câu. Giãn nhịp thôi chưa đủ: đo
    /// với PostgreSQL một CPU và 300 học sinh, một lô dò 20 câu vẫn có lúc làm việc lưu bài dồn lại hơn 10 giây.
    /// </summary>
    [Range(1, 100_000)]
    public int BusyAttemptCount { get; init; } = 30;

    /// <summary>
    /// Cặp "gần giống" được lưu từ phần trăm này; màn rà lọc tiếp từ 80%. Đổi số này chỉ áp cho câu được dò sau đó
    /// (docs/09-van-hanh.md mục 5.11).
    /// </summary>
    [Range(50, 99)]
    public int MinSimilarity { get; init; } = 70;

    /// <summary>Thời gian nghỉ sau một lô chạy mất <paramref name="elapsed"/>.</summary>
    public TimeSpan RestAfter(TimeSpan elapsed)
    {
        var minimum = TimeSpan.FromMilliseconds(BatchPauseMs);
        var rest = elapsed * RestFactor;
        return rest > minimum ? rest : minimum;
    }
}
