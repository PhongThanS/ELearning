using System.Globalization;
using ELearning.Application.Admin;
using ELearning.Application.Audit;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Attendance;
using ELearning.Domain.Classes;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Attendance;

/// <summary>Một cột buổi của bảng tổng hợp: buổi trong tháng có chấm điểm BTVN (B1, B2, …).</summary>
public sealed record HomeworkReportSessionDto(DateOnly SessionDate, string? Topic);

/// <summary>Xếp loại theo điểm TB tháng (docs/02-nghiep-vu.md mục 5.2c).</summary>
public static class HomeworkGrades
{
    public const string Excellent = "EXCELLENT";
    public const string Good = "GOOD";
    public const string Pass = "PASS";
    public const string Weak = "WEAK";

    /// <summary>Chưa có điểm kiểm tra cuối tháng nên chưa có điểm TB tháng.</summary>
    public const string Pending = "PENDING";

    public static string Of(decimal? total) => total switch
    {
        null => Pending,
        >= 8.5m => Excellent,
        >= 7m => Good,
        >= 5m => Pass,
        _ => Weak,
    };
}

/// <summary>
/// Một dòng của bảng tổng hợp: điểm từng buổi (thẳng hàng với <see cref="HomeworkReportDto.Sessions"/>, null = không nộp),
/// TB BTVN = tổng ÷ số buổi của tháng (buổi không nộp tính 0), KT tháng (giáo viên nhập), TB tháng = (TB BTVN + KT) ÷ 2,
/// xếp loại và hạng (đồng điểm đồng hạng).
/// </summary>
public sealed record HomeworkReportStudentDto(
    Guid UserId,
    string UserName,
    string FullName,
    string? ParentName,
    string? ParentPhone,
    int Rank,
    IReadOnlyList<decimal?> Scores,
    int SubmittedCount,
    decimal TotalHomework,
    decimal? HomeworkAverage,
    decimal? FinalScore,
    decimal? Total,
    string Grade);

public sealed record HomeworkReportDto(
    Guid ClassroomId,
    string ClassroomCode,
    string ClassroomName,
    string? TeacherName,
    string? TeacherUserName,
    int Year,
    int Month,
    IReadOnlyList<HomeworkReportSessionDto> Sessions,
    IReadOnlyList<HomeworkReportStudentDto> Students,
    decimal? ClassAverage);

public sealed record HomeworkReportQuery
{
    /// <summary>Tháng dạng yyyy-MM; bỏ trống = tháng hiện tại theo múi giờ nghiệp vụ.</summary>
    public string? Month { get; init; }
}

/// <summary>Nhập / xóa điểm cuối tháng (null = xóa).</summary>
public sealed record SetMonthlyHomeworkScoreRequest(decimal? FinalScore);

public interface IHomeworkReportExporter
{
    byte[] Export(HomeworkReportDto report);
}

public interface IHomeworkReportService
{
    Task<Result<HomeworkReportDto>> GetAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct);

    /// <summary>Lưu điểm KT cuối tháng của một học sinh; trả lại cả bảng tổng hợp (đã tính lại TB tháng, xếp loại, hạng).</summary>
    Task<Result<HomeworkReportDto>> SetFinalScoreAsync(
        Guid classroomId, int year, int month, Guid studentId, SetMonthlyHomeworkScoreRequest request, CancellationToken ct);

    Task<Result<ExportFile>> ExportAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct);

    /// <summary>Bảng điểm lớp theo tháng: KTĐG + BTVN từng buổi, điểm TB buổi, KT tháng, điểm tháng, hạng (D-74).</summary>
    Task<Result<ClassGradebookDto>> GetGradebookAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct);
}

/// <summary>
/// Báo cáo BTVN tháng của lớp (docs/02-nghiep-vu.md mục 5.2c). Cùng phạm vi với điểm danh: giáo viên chủ nhiệm lớp mình,
/// Attendance.ManageAll mọi lớp; lớp ngoài phạm vi → 404.
/// </summary>
internal sealed class HomeworkReportService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    IUserAccessService userAccess,
    IHomeworkReportExporter exporter,
    IAttemptLock attemptLock,
    IOptions<AppOptions> appOptions,
    TimeProvider time) : IHomeworkReportService
{
    private static readonly Error ClassroomNotFound = Error.NotFound(ErrorCodes.ClassroomNotFound, "Không tìm thấy lớp học.");

    private static readonly StringComparer NameComparer = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true);

    public async Task<Result<HomeworkReportDto>> GetAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct)
    {
        var classroom = await FindClassAsync(classroomId, ct);
        if (classroom is null)
        {
            return ClassroomNotFound;
        }

        if (!TryParseMonth(query.Month, out var year, out var month))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ (định dạng yyyy-MM).", "month");
        }

        return await BuildAsync(classroom, year, month, ct);
    }

    public async Task<Result<HomeworkReportDto>> SetFinalScoreAsync(
        Guid classroomId, int year, int month, Guid studentId, SetMonthlyHomeworkScoreRequest request, CancellationToken ct)
    {
        var classroom = await FindClassAsync(classroomId, ct);
        if (classroom is null)
        {
            return ClassroomNotFound;
        }

        if (year is < 2000 or > 9999 || month is < 1 or > 12)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ.", "month");
        }

        if (request.FinalScore is { } score && !MonthlyHomeworkScore.IsValidScore(score))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Điểm cuối tháng từ 0 đến 10, tối đa 2 chữ số thập phân.", "finalScore");
        }

        if (!await db.ClassroomStudents.AnyAsync(s => s.ClassroomId == classroomId && s.UserId == studentId, ct))
        {
            return Error.NotFound(ErrorCodes.NotFound, "Học sinh không thuộc lớp học này.");
        }

        var row = await db.MonthlyHomeworkScores
            .SingleOrDefaultAsync(s => s.ClassroomId == classroomId && s.StudentId == studentId && s.Year == year && s.Month == month, ct);
        var old = row?.FinalScore;
        var isNew = row is null;
        if (row is null)
        {
            row = new MonthlyHomeworkScore(classroomId, studentId, year, month);
            db.MonthlyHomeworkScores.Add(row);
        }

        if (isNew || old != request.FinalScore)
        {
            row.SetFinalScore(request.FinalScore, currentUser.RequiredUserId, time.GetUtcNow().UtcDateTime);
            audit.Write(
                AuditActions.MonthlyHomeworkScoreUpdated,
                nameof(MonthlyHomeworkScore),
                row.Id,
                new { FinalScore = old },
                new { classroomId, studentId, year, month, request.FinalScore });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (attemptLock.IsUniqueViolation(ex))
            {
                // Hai lần lưu cùng lúc cho học sinh chưa có dòng: lần sau đụng UQ_MonthlyHomeworkScores_Class_Month_Student
                return Error.Conflict(ErrorCodes.ConcurrencyConflict, "Điểm cuối tháng vừa được lưu ở nơi khác. Mở lại báo cáo rồi nhập lại.");
            }
        }

        return await BuildAsync(classroom, year, month, ct);
    }

    public async Task<Result<ExportFile>> ExportAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct)
    {
        var report = await GetAsync(classroomId, query, ct);
        if (!report.IsSuccess)
        {
            return Result<ExportFile>.Failure(report.Errors);
        }

        var r = report.Value;
        return new ExportFile(
            $"btvn-{r.ClassroomCode}-{r.Year}-{r.Month:00}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            exporter.Export(r));
    }

    internal static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>TB tháng = (TB BTVN + KT tháng) ÷ 2; thiếu một trong hai thì chưa có.</summary>
    internal static decimal? Total(decimal? homeworkAverage, decimal? finalScore) =>
        homeworkAverage is { } a && finalScore is { } f ? Round((a + f) / 2) : null;

    /// <summary>
    /// Dựng bảng tổng hợp tháng: cột = các buổi trong tháng có chấm điểm BTVN (ít nhất một học sinh có điểm); mỗi học sinh hiện tại
    /// của lớp một dòng. Xếp TB tháng cao → thấp (chưa có TB tháng xuống cuối, theo TB BTVN), đồng điểm đồng hạng.
    /// </summary>
    private async Task<HomeworkReportDto> BuildAsync(Classroom classroom, int year, int month, CancellationToken ct)
    {
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1);

        var students = await db.ClassroomStudents.AsNoTracking()
            .Where(s => s.ClassroomId == classroom.Id)
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { u.Id, u.UserName, u.FullName })
            .ToListAsync(ct);
        var ids = students.Select(s => s.Id).ToList();
        var contacts = await db.StudentContacts.AsNoTracking()
            .Where(c => ids.Contains(c.UserId))
            .ToDictionaryAsync(c => c.UserId, c => new { c.ParentName, c.ParentPhone }, ct);
        var teacher = classroom.HomeroomTeacherId is { } teacherId
            ? await db.Users.AsNoTracking().Where(u => u.Id == teacherId).Select(u => new { u.FullName, u.UserName }).SingleOrDefaultAsync(ct)
            : null;

        // Mọi điểm BTVN của các buổi trong tháng (buổi chưa ai có điểm không thành cột)
        var scores = await db.AttendanceSessions.AsNoTracking()
            .Where(s => s.ClassroomId == classroom.Id && s.SessionDate >= from && s.SessionDate < to)
            .SelectMany(s => s.Records
                .Where(r => r.HomeworkScore != null && ids.Contains(r.StudentId))
                .Select(r => new { r.StudentId, s.SessionDate, s.Topic, Score = r.HomeworkScore!.Value }))
            .ToListAsync(ct);
        var sessions = scores
            .GroupBy(x => x.SessionDate)
            .OrderBy(g => g.Key)
            .Select(g => new HomeworkReportSessionDto(g.Key, g.First().Topic))
            .ToList();
        var finals = await db.MonthlyHomeworkScores.AsNoTracking()
            .Where(s => s.ClassroomId == classroom.Id && s.Year == year && s.Month == month && ids.Contains(s.StudentId))
            .ToDictionaryAsync(s => s.StudentId, s => s.FinalScore, ct);

        var rows = students.Select(st =>
        {
            var byDate = scores.Where(x => x.StudentId == st.Id).ToDictionary(x => x.SessionDate, x => x.Score);
            var cells = sessions.Select(s => byDate.TryGetValue(s.SessionDate, out var v) ? v : (decimal?)null).ToList();
            var sum = byDate.Values.Sum();
            // Buổi không nộp tính 0: chia cho số buổi của tháng, không chỉ số buổi có điểm
            decimal? average = sessions.Count > 0 ? Round(sum / sessions.Count) : null;
            var final = finals.GetValueOrDefault(st.Id);
            var total = Total(average, final);
            var contact = contacts.GetValueOrDefault(st.Id);
            return new HomeworkReportStudentDto(
                st.Id, st.UserName, st.FullName, contact?.ParentName, contact?.ParentPhone, 0, cells, byDate.Count, sum, average, final, total,
                HomeworkGrades.Of(total));
        });

        var ordered = rows
            .OrderBy(s => s.Total is null)
            .ThenByDescending(s => s.Total)
            .ThenBy(s => s.HomeworkAverage is null)
            .ThenByDescending(s => s.HomeworkAverage)
            .ThenBy(s => s.FullName, NameComparer)
            .ThenBy(s => s.UserName, StringComparer.Ordinal)
            .ToList();

        // Hạng kiểu thi đấu: cùng TB tháng thì đồng hạng, hạng sau nhảy cóc (1, 2, 2, 4); chưa có TB tháng thì xét TB BTVN
        for (var i = 0; i < ordered.Count; i++)
        {
            var (cur, prev) = (ordered[i], i > 0 ? ordered[i - 1] : null);
            var tie = prev is not null && (cur.Total is not null
                ? cur.Total == prev.Total
                : prev.Total is null && cur.HomeworkAverage is not null && cur.HomeworkAverage == prev.HomeworkAverage);
            ordered[i] = ordered[i] with { Rank = tie ? ordered[i - 1].Rank : i + 1 };
        }

        var totals = ordered.Where(s => s.Total is not null).Select(s => s.Total!.Value).ToList();
        decimal? classAverage = totals.Count > 0 ? Round(totals.Average()) : null;
        return new HomeworkReportDto(
            classroom.Id, classroom.Code, classroom.Name, teacher?.FullName, teacher?.UserName, year, month, sessions, ordered, classAverage);
    }

    public async Task<Result<ClassGradebookDto>> GetGradebookAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct)
    {
        var classroom = await FindClassAsync(classroomId, ct);
        if (classroom is null)
        {
            return ClassroomNotFound;
        }

        if (!TryParseMonth(query.Month, out var year, out var month))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ (định dạng yyyy-MM).", "month");
        }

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

    /// <summary>Điểm tháng của bảng điểm lớp = (TB buổi + KT tháng) ÷ 2; thiếu một trong hai thì lấy cái còn lại.</summary>
    internal static decimal? MonthScore(decimal? sessionAverage, decimal? finalScore) => (sessionAverage, finalScore) switch
    {
        ({ } a, { } f) => Round((a + f) / 2),
        ({ } a, null) => a,
        (null, var f) => f,
    };

    private static bool IsAbsent(AttendanceStatus? status) => status is AttendanceStatus.Excused or AttendanceStatus.Unexcused;

    /// <summary>Tên gọi (từ cuối) để xếp STT theo thói quen Việt Nam.</summary>
    private static string GivenName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[^1] : fullName;
    }

    private async Task<Classroom?> FindClassAsync(Guid classroomId, CancellationToken ct)
    {
        var classes = db.Classrooms.AsNoTracking();
        var canManageAll = (await userAccess.GetAsync(currentUser.RequiredUserId, ct))?.Permissions.Contains(Permissions.AttendanceManageAll) == true;
        if (!canManageAll)
        {
            var userId = currentUser.RequiredUserId;
            classes = classes.Where(c => c.HomeroomTeacherId == userId);
        }

        return await classes.SingleOrDefaultAsync(c => c.Id == classroomId, ct);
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
