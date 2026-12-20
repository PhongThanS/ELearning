using System.Globalization;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Classes;
using ELearning.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Attendance;

/// <summary>
/// Dựng bảng điểm lớp theo tháng (D-74, docs/02-nghiep-vu.md mục 5.2d). Dùng chung cho giáo viên (bảng điểm) và học viên
/// (thẻ Điểm tháng ở trang Thông tin); kiểm tra quyền / phạm vi lớp do nơi gọi làm.
/// </summary>
internal static class ClassGradebookBuilder
{
    private static readonly StringComparer NameComparer = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true);

    public static async Task<ClassGradebookDto> BuildAsync(IAppDbContext db, Classroom classroom, int year, int month, CancellationToken ct)
    {
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1);
        var students = await db.ClassroomStudents.AsNoTracking()
            .Where(s => s.ClassroomId == classroom.Id)
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { u.Id, u.UserName, u.FullName })
            .ToListAsync(ct);
        var ids = students.Select(s => s.Id).ToList();
        var sessions = await db.AttendanceSessions.AsNoTracking()
            .Where(s => s.ClassroomId == classroom.Id && s.SessionDate >= start && s.SessionDate < end)
            .OrderBy(s => s.SessionDate)
            .Select(s => new { s.Id, s.SessionDate, s.Topic })
            .ToListAsync(ct);
        var sessionIds = sessions.Select(s => s.Id).ToList();
        var records = await db.AttendanceRecords.AsNoTracking()
            .Where(r => sessionIds.Contains(r.SessionId) && ids.Contains(r.StudentId))
            .Select(r => new { r.SessionId, r.StudentId, r.Status, r.AssessmentScore, r.HomeworkScore })
            .ToListAsync(ct);
        var lookup = records.ToDictionary(r => (r.SessionId, r.StudentId));
        var finals = await db.MonthlyHomeworkScores.AsNoTracking()
            .Where(s => s.ClassroomId == classroom.Id && s.Year == year && s.Month == month && ids.Contains(s.StudentId))
            .ToDictionaryAsync(s => s.StudentId, s => s.FinalScore, ct);

        var rows = students
            .OrderBy(s => GivenName(s.FullName), NameComparer)
            .ThenBy(s => s.FullName, NameComparer)
            .ThenBy(s => s.UserName, StringComparer.Ordinal)
            .Select((st, index) =>
            {
                var cells = sessions
                    .Select(s => lookup.TryGetValue((s.Id, st.Id), out var r)
                        ? new ClassGradebookCellDto(r.Status, r.AssessmentScore, r.HomeworkScore)
                        : null)
                    .ToList();
                // Buổi vắng bỏ qua; mọi đầu điểm KTĐG và BTVN còn lại góp vào điểm TB buổi
                var present = cells.Where(c => c is not null && !IsAbsent(c.Status)).ToList();
                var values = present.SelectMany(c => new[] { c!.AssessmentScore, c.HomeworkScore }).OfType<decimal>().ToList();
                decimal? average = values.Count > 0 ? Round(values.Average()) : null;
                var final = finals.GetValueOrDefault(st.Id);
                return new ClassGradebookStudentDto(
                    st.Id, st.UserName, st.FullName, index + 1, cells, average, final, MonthScore(average, final), null,
                    cells.Count(c => c is not null && IsAbsent(c.Status)));
            })
            .ToList();

        // Có KT tháng xếp trước, trong mỗi nhóm theo điểm tháng; đồng điểm đồng hạng (1, 2, 2, 4); chưa có điểm tháng thì không hạng
        var ranked = rows.Where(r => r.MonthScore is not null)
            .OrderByDescending(r => r.FinalScore is not null)
            .ThenByDescending(r => r.MonthScore)
            .ToList();
        var ranks = new Dictionary<Guid, int>();
        for (var i = 0; i < ranked.Count; i++)
        {
            var tie = i > 0 && (ranked[i].FinalScore is not null) == (ranked[i - 1].FinalScore is not null)
                && ranked[i].MonthScore == ranked[i - 1].MonthScore;
            ranks[ranked[i].UserId] = tie ? ranks[ranked[i - 1].UserId] : i + 1;
        }

        rows = rows.Select(r => r with { Rank = ranks.TryGetValue(r.UserId, out var k) ? k : null }).ToList();
        var months = rows.Where(r => r.MonthScore is not null).Select(r => r.MonthScore!.Value).ToList();
        return new ClassGradebookDto(
            classroom.Id, classroom.Code, classroom.Name, year, month,
            sessions.Select(s => new ClassGradebookSessionDto(s.SessionDate, s.Topic)).ToList(),
            rows,
            months.Count > 0 ? Round(months.Average()) : null);
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>Điểm tháng của bảng điểm lớp = (TB buổi + KT tháng) ÷ 2; thiếu một trong hai thì lấy cái còn lại.</summary>
    internal static decimal? MonthScore(decimal? sessionAverage, decimal? finalScore) => (sessionAverage, finalScore) switch
    {
        ({ } a, { } f) => Round((a + f) / 2),
        ({ } a, null) => a,
        (null, var f) => f,
    };

    private static bool IsAbsent(AttendanceStatus? status) => status is AttendanceStatus.Excused or AttendanceStatus.Unexcused;

    /// <summary>Tên gọi (từ cuối) để xếp STT theo thói quen Việt Nam.</summary>
    internal static string GivenName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[^1] : fullName;
    }
}
