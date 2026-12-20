using System.Globalization;
using ELearning.Application.Attempts;
using ELearning.Application.Attendance;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Enums;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Students;

/// <summary>Một học sinh trong top 3 của lớp: chỉ họ tên và điểm tháng (D-75).</summary>
public sealed record StudentTopDto(int Rank, string FullName, decimal MonthScore);

/// <summary>
/// Thẻ "Điểm tháng" ở trang Thông tin của học viên (D-75): số liệu của chính mình trong bảng điểm lớp (D-74) và top 3 lớp.
/// </summary>
public sealed record StudentMonthSummaryDto(
    Guid ClassroomId,
    string ClassroomCode,
    string ClassroomName,
    int Year,
    int Month,
    decimal? MonthScore,
    decimal? FinalScore,
    decimal? AssessmentAverage,
    decimal? HomeworkAverage,
    int? Rank,
    int StudentCount,
    IReadOnlyList<StudentTopDto> Top);

/// <summary>Một dòng bảng xếp hạng tháng của Phòng luyện: số đề đã làm và điểm TB (thang 10) các bài được xem điểm.</summary>
public sealed record LeaderboardEntryDto(int Rank, Guid StudentId, string FullName, int ExamCount, decimal? AverageScore);

public sealed record StudentLeaderboardDto(int Year, int Month, IReadOnlyList<LeaderboardEntryDto> Top, LeaderboardEntryDto? Me, int StudentCount);

public sealed record StudentMonthQuery
{
    /// <summary>Tháng dạng yyyy-MM; bỏ trống = tháng hiện tại theo múi giờ nghiệp vụ.</summary>
    public string? Month { get; init; }
}

public interface IStudentInsightsService
{
    Task<Result<StudentMonthSummaryDto>> GetMonthSummaryAsync(Guid classroomId, StudentMonthQuery query, CancellationToken ct);

    Task<Result<StudentLeaderboardDto>> GetLeaderboardAsync(StudentMonthQuery query, CancellationToken ct);
}

/// <summary>Số liệu tháng cho cổng học viên (D-75, docs/02-nghiep-vu.md mục 5.2e). Lớp không phải của mình → 404.</summary>
internal sealed class StudentInsightsService(IAppDbContext db, ICurrentUser currentUser, TimeProvider time, IOptions<AppOptions> appOptions)
    : IStudentInsightsService
{
    public const int LeaderboardSize = 5;

    private static readonly StringComparer NameComparer = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true);

    public async Task<Result<StudentMonthSummaryDto>> GetMonthSummaryAsync(Guid classroomId, StudentMonthQuery query, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        var classroom = await db.Classrooms.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == classroomId && c.IsActive && db.ClassroomStudents.Any(s => s.ClassroomId == c.Id && s.UserId == userId), ct);
        if (classroom is null)
        {
            return Error.NotFound(ErrorCodes.ClassroomNotFound, "Không tìm thấy lớp học.");
        }

        if (!TryParseMonth(query.Month, out var year, out var month))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ (định dạng yyyy-MM).", "month");
        }

        var book = await ClassGradebookBuilder.BuildAsync(db, classroom, year, month, ct);
        var me = book.Students.Single(s => s.UserId == userId);
        var present = me.Cells.Where(c => c is not null && c.Status is not (AttendanceStatus.Excused or AttendanceStatus.Unexcused)).ToList();
        var top = book.Students
            .Where(s => s.Rank is <= 3 && s.MonthScore is not null)
            .OrderBy(s => s.Rank)
            .ThenBy(s => s.Order)
            .Select(s => new StudentTopDto(s.Rank!.Value, s.FullName, s.MonthScore!.Value))
            .ToList();
        return new StudentMonthSummaryDto(
            classroom.Id, classroom.Code, classroom.Name, year, month, me.MonthScore, me.FinalScore,
            Average(present.Select(c => c!.AssessmentScore)), Average(present.Select(c => c!.HomeworkScore)),
            me.Rank, book.Students.Count, top);
    }

    public async Task<Result<StudentLeaderboardDto>> GetLeaderboardAsync(StudentMonthQuery query, CancellationToken ct)
    {
        if (!TryParseMonth(query.Month, out var year, out var month))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ (định dạng yyyy-MM).", "month");
        }

        var userId = currentUser.RequiredUserId;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone);
        var startLocal = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal.AddMonths(1), zone);

        // Chỉ so với các bạn cùng lớp (lớp đang hoạt động mình đang học), không lộ học viên lớp khác
        var myClasses = db.ClassroomStudents.Where(s => s.UserId == userId).Select(s => s.ClassroomId);
        var mates = await db.ClassroomStudents.AsNoTracking()
            .Where(s => myClasses.Contains(s.ClassroomId) && db.Classrooms.Any(c => c.Id == s.ClassroomId && c.IsActive))
            .Join(db.Users.Where(u => u.IsActive), s => s.UserId, u => u.Id, (s, u) => new { u.Id, u.FullName })
            .Distinct()
            .ToListAsync(ct);
        var ids = mates.Select(m => m.Id).Append(userId).Distinct().ToList();

        // Như lịch sử thi: bỏ lượt đã hủy, bài còn chờ chấm và đề tự luyện cá nhân
        var rows = await (
            from r in db.ExamResults.AsNoTracking()
            join a in db.ExamAttempts on r.AttemptId equals a.Id
            join e in db.Exams on r.ExamId equals e.Id
            join v in db.ExamVersions on a.ExamVersionId equals v.Id
            where ids.Contains(r.UserId) && r.SubmittedAt >= startUtc && r.SubmittedAt < endUtc
                && r.PendingManualCount == 0 && a.Status != AttemptStatus.Cancelled && e.OwnerUserId == null
            select new { r.UserId, r.ExamId, r.Percentage, a.Status, v.ScoreVisibility, v.ReviewPolicy, e.EndAt })
            .ToListAsync(ct);

        var now = time.GetUtcNow().UtcDateTime;
        var names = mates.ToDictionary(m => m.Id, m => m.FullName);
        if (!names.ContainsKey(userId))
        {
            names[userId] = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).SingleAsync(ct);
        }

        var stats = rows
            .GroupBy(r => r.UserId)
            .Select(g =>
            {
                // Điểm TB chỉ gồm các bài học viên đó được xem điểm (D-09)
                var visible = g.Where(r => ResultPolicy.Evaluate(r.Status, r.ScoreVisibility, r.ReviewPolicy, r.EndAt, 0, int.MaxValue, now).ScoreVisible)
                    .Select(r => r.Percentage / 10m)
                    .ToList();
                return new
                {
                    StudentId = g.Key,
                    FullName = names.GetValueOrDefault(g.Key) ?? string.Empty,
                    ExamCount = g.Select(r => r.ExamId).Distinct().Count(),
                    Average = visible.Count > 0 ? Math.Round(visible.Average(), 2, MidpointRounding.AwayFromZero) : (decimal?)null,
                };
            })
            .OrderByDescending(s => s.ExamCount)
            .ThenByDescending(s => s.Average ?? -1)
            .ThenBy(s => s.FullName, NameComparer)
            .ToList();

        var ranked = new List<LeaderboardEntryDto>(stats.Count);
        for (var i = 0; i < stats.Count; i++)
        {
            var s = stats[i];
            var tie = i > 0 && stats[i - 1].ExamCount == s.ExamCount && stats[i - 1].Average == s.Average;
            ranked.Add(new LeaderboardEntryDto(tie ? ranked[i - 1].Rank : i + 1, s.StudentId, s.FullName, s.ExamCount, s.Average));
        }

        var me = ranked.FirstOrDefault(r => r.StudentId == userId);
        return new StudentLeaderboardDto(year, month, ranked.Take(LeaderboardSize).ToList(), me, ids.Count);
    }

    private static decimal? Average(IEnumerable<decimal?> values)
    {
        var list = values.OfType<decimal>().ToList();
        return list.Count > 0 ? Math.Round(list.Average(), 2, MidpointRounding.AwayFromZero) : null;
    }

    private bool TryParseMonth(string? value, out int year, out int month)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone);
            var today = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
            (year, month) = (today.Year, today.Month);
            return true;
        }

        if (DateOnly.TryParseExact(value.Trim() + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            && parsed.Year >= 2000)
        {
            (year, month) = (parsed.Year, parsed.Month);
            return true;
        }

        (year, month) = (0, 0);
        return false;
    }
}
