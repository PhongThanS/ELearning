using System.Globalization;
using ELearning.Application.Admin;
using ELearning.Application.Audit;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Attendance;
using ELearning.Domain.Classes;
using ELearning.Domain.Identity;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Attendance;

/// <summary>Một buổi có điểm BTVN của học sinh trong tháng.</summary>
public sealed record HomeworkReportItemDto(DateOnly SessionDate, string? Topic, decimal Score);

/// <summary>
/// Học sinh trong báo cáo BTVN tháng: điểm từng buổi, ĐTB BTVN = tổng ÷ số buổi có điểm, điểm cuối tháng (giáo viên nhập)
/// và điểm tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2 (chỉ có khi đủ cả hai).
/// </summary>
public sealed record HomeworkReportStudentDto(
    Guid UserId,
    string UserName,
    string FullName,
    IReadOnlyList<HomeworkReportItemDto> Items,
    decimal TotalHomework,
    decimal? HomeworkAverage,
    decimal? FinalScore,
    decimal? Total);

public sealed record HomeworkReportDto(
    Guid ClassroomId,
    string ClassroomCode,
    string ClassroomName,
    int Year,
    int Month,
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

    /// <summary>Lưu điểm cuối tháng của một học sinh; trả lại dòng báo cáo của học sinh đó (đã tính lại điểm tổng kết).</summary>
    Task<Result<HomeworkReportStudentDto>> SetFinalScoreAsync(
        Guid classroomId, int year, int month, Guid studentId, SetMonthlyHomeworkScoreRequest request, CancellationToken ct);

    Task<Result<ExportFile>> ExportAsync(Guid classroomId, HomeworkReportQuery query, CancellationToken ct);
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

        var students = await LoadStudentsAsync(classroomId, null, year, month, ct);
        var ordered = students
            .OrderBy(s => s.Total is null)
            .ThenByDescending(s => s.Total)
            .ThenBy(s => s.HomeworkAverage is null)
            .ThenByDescending(s => s.HomeworkAverage)
            .ThenBy(s => s.FullName, NameComparer)
            .ThenBy(s => s.UserName, StringComparer.Ordinal)
            .ToList();
        var totals = ordered.Where(s => s.Total is not null).Select(s => s.Total!.Value).ToList();
        decimal? classAverage = totals.Count > 0 ? Round(totals.Average()) : null;
        return new HomeworkReportDto(classroom.Id, classroom.Code, classroom.Name, year, month, ordered, classAverage);
    }

    public async Task<Result<HomeworkReportStudentDto>> SetFinalScoreAsync(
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

        return (await LoadStudentsAsync(classroomId, studentId, year, month, ct)).Single();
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

    /// <summary>Điểm tổng kết = (ĐTB BTVN + điểm cuối tháng) ÷ 2; thiếu một trong hai thì chưa có.</summary>
    internal static decimal? Total(decimal? homeworkAverage, decimal? finalScore) =>
        homeworkAverage is { } a && finalScore is { } f ? Round((a + f) / 2) : null;

    private async Task<List<HomeworkReportStudentDto>> LoadStudentsAsync(Guid classroomId, Guid? onlyStudent, int year, int month, CancellationToken ct)
    {
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1);

        var membersQuery = db.ClassroomStudents.AsNoTracking().Where(s => s.ClassroomId == classroomId);
        if (onlyStudent is { } only)
        {
            membersQuery = membersQuery.Where(s => s.UserId == only);
        }

        var students = await membersQuery
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { u.Id, u.UserName, u.FullName })
            .ToListAsync(ct);
        var ids = students.Select(s => s.Id).ToList();

        // Mọi điểm BTVN của các buổi trong tháng
        var scores = await db.AttendanceSessions.AsNoTracking()
            .Where(s => s.ClassroomId == classroomId && s.SessionDate >= from && s.SessionDate < to)
            .SelectMany(s => s.Records
                .Where(r => r.HomeworkScore != null && ids.Contains(r.StudentId))
                .Select(r => new { r.StudentId, s.SessionDate, s.Topic, Score = r.HomeworkScore!.Value }))
            .ToListAsync(ct);
        var finals = await db.MonthlyHomeworkScores.AsNoTracking()
            .Where(s => s.ClassroomId == classroomId && s.Year == year && s.Month == month && ids.Contains(s.StudentId))
            .ToDictionaryAsync(s => s.StudentId, s => s.FinalScore, ct);

        return students.Select(st =>
        {
            var items = scores.Where(x => x.StudentId == st.Id)
                .OrderBy(x => x.SessionDate)
                .Select(x => new HomeworkReportItemDto(x.SessionDate, x.Topic, x.Score))
                .ToList();
            var sum = items.Sum(i => i.Score);
            decimal? average = items.Count > 0 ? Round(sum / items.Count) : null;
            var final = finals.GetValueOrDefault(st.Id);
            return new HomeworkReportStudentDto(st.Id, st.UserName, st.FullName, items, sum, average, final, Total(average, final));
        }).ToList();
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
