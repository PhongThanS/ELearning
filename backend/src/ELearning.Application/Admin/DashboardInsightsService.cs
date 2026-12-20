using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Admin;

public sealed record WatchStudentDto(
    Guid StudentId,
    string FullName,
    string UserName,
    Guid ClassroomId,
    string ClassCode,
    decimal? AssessmentAverage,
    decimal? HomeworkAverage,
    decimal? MonthlyScore,
    int Absences,
    int Sessions,
    DateTime FlaggedAt);

public sealed record TopStudentDto(Guid StudentId, string FullName, string UserName, decimal Average);

public sealed record TopClassDto(Guid ClassroomId, string ClassCode, IReadOnlyList<TopStudentDto> Top);

public sealed record NewStudentDto(
    Guid StudentId,
    string FullName,
    string UserName,
    IReadOnlyList<string> ClassCodes,
    string? StudentPhone,
    string? ParentName,
    string? ParentPhone,
    DateTime CreatedAt);

/// <summary>Phần "Tổng quan" theo tháng (D-73): số liệu chung, học sinh cần chú ý, top theo lớp, học viên mới 30 ngày.</summary>
public sealed record DashboardInsightsDto(
    int Year,
    int Month,
    int ActiveStudents,
    int ActiveClasses,
    int TotalExams,
    int TotalQuestions,
    IReadOnlyList<WatchStudentDto> Watchlist,
    IReadOnlyList<TopClassDto> TopByClass,
    IReadOnlyList<NewStudentDto> NewStudents);

public interface IDashboardInsightsService
{
    Task<Result<DashboardInsightsDto>> GetAsync(int? year, int? month, CancellationToken ct);
}

/// <summary>
/// Tổng quan theo tháng (D-73, docs/02-nghiep-vu.md mục 5.6). Điểm lấy từ điểm danh: ĐTB ĐGĐG = trung bình điểm KTĐG; ĐTB BTVN = trung bình điểm BTVN các buổi
/// của tháng trong lớp đó; điểm kiểm tra tháng = điểm cuối tháng của báo cáo BTVN; số buổi nghỉ = vắng có / không phép.
/// Top theo lớp xếp theo điểm tổng kết tháng = (ĐTB BTVN + điểm cuối tháng) ÷ 2, chưa có điểm cuối tháng thì lấy ĐTB BTVN.
/// </summary>
internal sealed class DashboardInsightsService(IAppDbContext db, TimeProvider time, IOptions<AppOptions> appOptions) : IDashboardInsightsService
{
    public const int TopCount = 5;
    public const int MaxWatchlist = 200;
    public const int MaxNewStudents = 100;
    public const int NewStudentDays = 30;

    public async Task<Result<DashboardInsightsDto>> GetAsync(int? year, int? month, CancellationToken ct)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone);
        var nowUtc = time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone));
        var (y, m) = (year ?? today.Year, month ?? today.Month);
        if (y is < 2000 or > 2100 || m is < 1 or > 12)
        {
            return Error.Validation("PERIOD_INVALID", "Tháng không hợp lệ.", "month");
        }

        var start = new DateOnly(y, m, 1);
        var end = start.AddMonths(1);

        var activeClasses = db.Classrooms.AsNoTracking().Where(c => c.IsActive);
        var activeStudents = await db.Users.AsNoTracking()
            .CountAsync(u => u.IsActive && u.AnonymizedAt == null && u.Roles.Any(r => r.Role.Code == Role.StudentCode), ct);
        var classCount = await activeClasses.CountAsync(ct);
        var examCount = await db.Exams.AsNoTracking().CountAsync(ct);
        var questionCount = await db.Questions.AsNoTracking().CountAsync(q => q.IsActive, ct);

        // Điểm BTVN và buổi nghỉ của tháng, theo (lớp, học sinh)
        var monthRecords = await (
                from s in db.AttendanceSessions.AsNoTracking()
                join c in activeClasses on s.ClassroomId equals c.Id
                where s.SessionDate >= start && s.SessionDate < end
                from r in s.Records
                select new { s.ClassroomId, r.StudentId, r.HomeworkScore, r.AssessmentScore, r.Status })
            .ToListAsync(ct);
        var stats = monthRecords
            .GroupBy(r => (r.ClassroomId, r.StudentId))
            .ToDictionary(
                g => g.Key,
                g => (
                    AssessmentAverage: g.Any(r => r.AssessmentScore != null)
                        ? decimal.Round(g.Where(r => r.AssessmentScore != null).Average(r => r.AssessmentScore!.Value), 2)
                        : (decimal?)null,
                    Average: g.Any(r => r.HomeworkScore != null) ? decimal.Round(g.Where(r => r.HomeworkScore != null).Average(r => r.HomeworkScore!.Value), 2) : (decimal?)null,
                    Absences: g.Count(r => r.Status is AttendanceStatus.Excused or AttendanceStatus.Unexcused),
                    Sessions: g.Count(r => r.Status != null)));
        var finals = await db.MonthlyHomeworkScores.AsNoTracking()
            .Where(f => f.Year == y && f.Month == m && f.FinalScore != null)
            .Select(f => new { f.ClassroomId, f.StudentId, f.FinalScore })
            .ToDictionaryAsync(f => (f.ClassroomId, f.StudentId), f => f.FinalScore, ct);

        var watch = await (
                from f in db.AttentionFlags.AsNoTracking()
                join c in activeClasses on f.ClassroomId equals c.Id
                join u in db.Users.AsNoTracking() on f.StudentId equals u.Id
                where u.IsActive && u.AnonymizedAt == null
                      && db.ClassroomStudents.Any(cs => cs.ClassroomId == c.Id && cs.UserId == u.Id)
                orderby f.FlaggedAt descending
                select new { u.Id, u.FullName, u.UserName, ClassId = c.Id, c.Code, f.FlaggedAt })
            .Take(MaxWatchlist)
            .ToListAsync(ct);
        var watchlist = watch
            .Select(w =>
            {
                var st = stats.GetValueOrDefault((w.ClassId, w.Id));
                return new WatchStudentDto(
                    w.Id, w.FullName, w.UserName, w.ClassId, w.Code, st.AssessmentAverage, st.Average, finals.GetValueOrDefault((w.ClassId, w.Id)),
                    st.Absences, st.Sessions, w.FlaggedAt);
            })
            .ToList();

        var classes = await activeClasses.OrderBy(c => c.Code).Select(c => new { c.Id, c.Code }).ToListAsync(ct);
        var scoredIds = stats.Keys.Select(k => k.StudentId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => scoredIds.Contains(u.Id) && u.IsActive && u.AnonymizedAt == null)
            .Select(u => new { u.Id, u.FullName, u.UserName })
            .ToDictionaryAsync(u => u.Id, ct);
        var topByClass = classes
            .Select(c => new TopClassDto(
                c.Id,
                c.Code,
                stats.Where(s => s.Key.ClassroomId == c.Id && s.Value.Average != null && names.ContainsKey(s.Key.StudentId))
                    .Select(s =>
                    {
                        var final = finals.GetValueOrDefault(s.Key);
                        var total = final is { } f ? decimal.Round((s.Value.Average!.Value + f) / 2, 2) : s.Value.Average!.Value;
                        var n = names[s.Key.StudentId];
                        return new TopStudentDto(n.Id, n.FullName, n.UserName, total);
                    })
                    .OrderByDescending(t => t.Average)
                    .ThenBy(t => t.FullName, StringComparer.CurrentCulture)
                    .Take(TopCount)
                    .ToList()))
            .Where(c => c.Top.Count > 0)
            .ToList();

        var since = nowUtc.AddDays(-NewStudentDays);
        var fresh = await (
                from u in db.Users.AsNoTracking()
                where u.CreatedAt >= since && u.IsActive && u.AnonymizedAt == null && u.Roles.Any(r => r.Role.Code == Role.StudentCode)
                join ct2 in db.StudentContacts.AsNoTracking() on u.Id equals ct2.UserId into cts
                from contact in cts.DefaultIfEmpty()
                orderby u.CreatedAt descending
                select new
                {
                    u.Id,
                    u.FullName,
                    u.UserName,
                    u.CreatedAt,
                    StudentPhone = contact != null ? contact.StudentPhone : null,
                    ParentName = contact != null ? contact.ParentName : null,
                    ParentPhone = contact != null ? contact.ParentPhone : null,
                })
            .Take(MaxNewStudents)
            .ToListAsync(ct);
        var freshIds = fresh.Select(f => f.Id).ToList();
        var freshClasses = (await (
                    from cs in db.ClassroomStudents.AsNoTracking()
                    join c in activeClasses on cs.ClassroomId equals c.Id
                    where freshIds.Contains(cs.UserId)
                    select new { cs.UserId, c.Code })
                .ToListAsync(ct))
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.Code).Order(StringComparer.OrdinalIgnoreCase).ToList());
        var newStudents = fresh
            .Select(f => new NewStudentDto(f.Id, f.FullName, f.UserName, freshClasses.GetValueOrDefault(f.Id) ?? [], f.StudentPhone, f.ParentName, f.ParentPhone, f.CreatedAt))
            .ToList();

        return new DashboardInsightsDto(y, m, activeStudents, classCount, examCount, questionCount, watchlist, topByClass, newStudents);
    }
}
