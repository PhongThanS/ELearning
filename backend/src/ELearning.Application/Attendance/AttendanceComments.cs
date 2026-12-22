using ELearning.Application.Common.Options;
using ELearning.Domain.Attendance;

namespace ELearning.Application.Attendance;

/// <summary>
/// Nhận xét của một học sinh trong một buổi, dùng chung cho báo cáo tháng, cổng học viên và tin Zalo (D-77).
/// </summary>
public static class AttendanceComments
{
    /// <summary>
    /// Buổi học từ mốc <c>App:CombinedCommentFrom</c>: học sinh đã chọn nhóm có cả nhận xét riêng lẫn nhận xét nhóm.
    /// Buổi trước mốc giữ cách cũ (D-55): nhận xét riêng của học sinh đã chọn nhóm vẫn ẩn.
    /// </summary>
    public static bool Combines(this AppOptions options, DateOnly sessionDate) => sessionDate >= options.CombinedCommentFrom;

    /// <summary>
    /// Chưa chọn nhóm: nhận xét riêng. Đã chọn nhóm: nhận xét riêng (chỉ khi <paramref name="combines"/>) rồi tới nhận xét chung
    /// của nhóm, mỗi phần một dòng; thiếu phần nào bỏ phần đó, không có phần nào thì null.
    /// </summary>
    public static string? Compose(bool combines, int? level, string? note, IReadOnlyList<string?> levelComments)
    {
        if (level is not (>= 1 and <= AttendanceSession.LevelCount))
        {
            return note;
        }

        string?[] parts = [combines ? note : null, levelComments[level.Value - 1]];
        var text = string.Join('\n', parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return text.Length == 0 ? null : text;
    }
}
