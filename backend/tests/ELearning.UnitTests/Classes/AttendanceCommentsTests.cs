using ELearning.Application.Attendance;
using ELearning.Application.Common.Options;

namespace ELearning.UnitTests.Classes;

/// <summary>Quy tắc nhận xét của một học sinh trong một buổi (D-77, AC-117).</summary>
public class AttendanceCommentsTests
{
    private static readonly string?[] Levels = [" Nhóm một ", null, "", null, null];

    [Theory]
    [InlineData("2026-12-31", false)]
    [InlineData("2027-01-01", true)]
    [InlineData("2027-01-02", true)]
    public void Cutoff_day_itself_is_a_new_session(string date, bool expected) =>
        new AppOptions { CombinedCommentFrom = new DateOnly(2027, 1, 1) }
            .Combines(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);

    [Theory]
    // Chưa chọn nhóm: luôn là nhận xét riêng
    [InlineData(true, null, "Riêng", "Riêng")]
    [InlineData(false, null, "Riêng", "Riêng")]
    [InlineData(true, null, null, null)]
    // Buổi mới: đủ hai phần, chỉ nhóm, chỉ riêng, không phần nào
    [InlineData(true, 1, " Riêng ", "Riêng\nNhóm một")]
    [InlineData(true, 1, null, "Nhóm một")]
    [InlineData(true, 1, "  ", "Nhóm một")]
    [InlineData(true, 2, "Riêng", "Riêng")]
    [InlineData(true, 3, null, null)]
    // Buổi cũ: nhận xét riêng của học sinh đã chọn nhóm vẫn ẩn
    [InlineData(false, 1, "Riêng", "Nhóm một")]
    [InlineData(false, 2, "Riêng", null)]
    public void Individual_note_comes_before_group_comment(bool combines, int? level, string? note, string? expected) =>
        AttendanceComments.Compose(combines, level, note, Levels).Should().Be(expected);
}
