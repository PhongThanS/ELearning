using ELearning.Domain.Common;

namespace ELearning.Domain.Attendance;

/// <summary>
/// Điểm cuối tháng giáo viên nhập cho một học sinh của lớp (báo cáo BTVN tháng, docs/02-nghiep-vu.md mục 5.2c):
/// điểm tổng kết = (ĐTB BTVN của tháng + điểm cuối tháng) ÷ 2. Một dòng mỗi (lớp, học sinh, tháng); xóa điểm = để trống.
/// </summary>
public sealed class MonthlyHomeworkScore : Entity
{
    public const decimal MaxScore = 10m;

    private MonthlyHomeworkScore()
    {
    }

    public MonthlyHomeworkScore(Guid classroomId, Guid studentId, int year, int month)
    {
        if (year is < 2000 or > 9999 || month is < 1 or > 12)
        {
            throw new DomainException(DomainErrorCodes.InvalidAttendance, "Tháng không hợp lệ.");
        }

        ClassroomId = classroomId;
        StudentId = studentId;
        Year = year;
        Month = month;
    }

    public Guid ClassroomId { get; private set; }

    public Guid StudentId { get; private set; }

    public int Year { get; private set; }

    public int Month { get; private set; }

    /// <summary>Điểm cuối tháng 0–10, tối đa 2 chữ số thập phân; null = chưa nhập.</summary>
    public decimal? FinalScore { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public static bool IsValidScore(decimal score) => score is >= 0 and <= MaxScore && decimal.Round(score, 2) == score;

    public void SetFinalScore(decimal? score, Guid updatedBy, DateTime now)
    {
        if (score is { } s && !IsValidScore(s))
        {
            throw new DomainException(DomainErrorCodes.InvalidAttendance, "Điểm cuối tháng từ 0 đến 10, tối đa 2 chữ số thập phân.");
        }

        FinalScore = score;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }
}
