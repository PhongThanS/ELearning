namespace ELearning.Domain.Exams;

/// <summary>
/// Thang điểm trong đề (D-82): từ 0,01 đến 100, tối đa 2 chữ số thập phân. Dùng chung cho câu trong đề, quy tắc pool,
/// <c>@score</c> của file nhập và chấm tay; validator ở tầng Application gọi lại các hàm này.
/// </summary>
public static class ExamScore
{
    public const decimal Min = 0.01m;
    public const decimal Max = 100m;

    /// <summary>Giá trị lưu ở câu trong đề khi giáo viên chưa cho điểm.</summary>
    public const decimal Missing = 0m;

    /// <summary>Phần chung của mọi thông báo lỗi điểm.</summary>
    public const string Rule = "từ 0,01 đến 100, tối đa 2 chữ số thập phân";

    public static bool IsValid(decimal score) => score is >= Min and <= Max && HasTwoDecimals(score);

    /// <summary>Tối đa 2 chữ số thập phân; số 0 ở cuối (0,200) không tính.</summary>
    public static bool HasTwoDecimals(decimal score) => decimal.Round(score, 2) == score;
}
