using System.Globalization;
using ELearning.Application.Admin;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Enums;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Classes;

/// <summary>Báo cáo điểm trung bình theo tháng của lớp (docs/02-nghiep-vu.md mục 5.1a).</summary>
public sealed record ClassScoreReportQuery
{
    /// <summary>Tháng dạng yyyy-MM; bỏ trống = tháng hiện tại theo múi giờ nghiệp vụ.</summary>
    public string? Month { get; init; }
}

/// <summary>Một bài thi của học sinh trong tháng: điểm gốc và điểm quy về thang 10; <c>SubmittedDate</c> là ngày nộp theo giờ nghiệp vụ.</summary>
public sealed record ClassScoreItemDto(
    Guid ExamId,
    string ExamCode,
    string ExamName,
    Guid AttemptId,
    DateTime SubmittedAt,
    DateOnly SubmittedDate,
    decimal TotalScore,
    decimal MaxScore,
    decimal Score10,
    bool PendingManual);

/// <summary>Học sinh: các bài đã làm trong tháng (cũ → mới) và điểm trung bình (null = chưa có bài nào được tính).</summary>
public sealed record ClassScoreStudentDto(
    Guid UserId,
    string UserName,
    string FullName,
    IReadOnlyList<ClassScoreItemDto> Items,
    int CountedExams,
    decimal TotalScore10,
    decimal? Average10);

public sealed record ClassScoreReportDto(
    Guid ClassroomId,
    string ClassroomCode,
    string ClassroomName,
    int Year,
    int Month,
    IReadOnlyList<ClassScoreStudentDto> Students,
    decimal? ClassAverage10);

public interface IClassScoreExporter
{
    byte[] Export(ClassScoreReportDto report);
}

public interface IClassScoreReportService
{
    Task<Result<ClassScoreReportDto>> GetAsync(Guid classroomId, ClassScoreReportQuery query, CancellationToken ct);

    Task<Result<ExportFile>> ExportAsync(Guid classroomId, ClassScoreReportQuery query, CancellationToken ct);
}

internal sealed class ClassScoreReportService(
    IAppDbContext db,
    TimeProvider time,
    IOptions<AppOptions> appOptions,
    IClassScoreExporter exporter) : IClassScoreReportService
{
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public async Task<Result<ClassScoreReportDto>> GetAsync(Guid classroomId, ClassScoreReportQuery query, CancellationToken ct)
    {
        var classroom = await db.Classrooms.AsNoTracking()
            .Where(c => c.Id == classroomId)
            .Select(c => new { c.Id, c.Code, c.Name })
            .SingleOrDefaultAsync(ct);
        if (classroom is null)
        {
            return Error.NotFound(ErrorCodes.ClassroomNotFound, "Không tìm thấy lớp học.");
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone);
        if (!TryParseMonth(query.Month, zone, out var year, out var month))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Tháng không hợp lệ (định dạng yyyy-MM).", "month");
        }

        // Ranh giới tháng theo giờ nghiệp vụ, đổi sang UTC để so với SubmittedAt
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified), zone);
        var toUtc = TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMonths(1), zone);

        var students = await db.ClassroomStudents.AsNoTracking()
            .Where(s => s.ClassroomId == classroomId)
            .Join(db.Users, s => s.UserId, u => u.Id, (s, u) => new { u.Id, u.UserName, u.FullName })
            .ToListAsync(ct);
        var studentIds = students.Select(s => s.Id).ToList();

        // Đề đã phát hành gán cho lớp; bài nộp trong tháng của học sinh đang ở lớp
        var exams = await db.Exams.AsNoTracking()
            .Where(e => e.Status != ExamStatus.Draft && e.Assignments.Any(a => a.ClassroomId == classroomId))
            .Select(e => new { e.Id, e.Code, e.Name, e.RetakeScoringPolicy })
            .ToListAsync(ct);
        var examIds = exams.Select(e => e.Id).ToList();
        var examById = exams.ToDictionary(e => e.Id);

        var results = await db.ExamResults.AsNoTracking()
            .Where(r => studentIds.Contains(r.UserId) && examIds.Contains(r.ExamId) && r.SubmittedAt >= fromUtc && r.SubmittedAt < toUtc)
            .Select(r => new { r.UserId, r.ExamId, r.AttemptId, r.SubmittedAt, r.TotalScore, r.MaxScore, r.PendingManualCount })
            .ToListAsync(ct);

        var rows = new List<ClassScoreStudentDto>(students.Count);
        foreach (var student in students)
        {
            var items = results
                .Where(r => r.UserId == student.Id)
                .GroupBy(r => r.ExamId)
                .Select(all =>
                {
                    var exam = examById[all.Key];
                    // Có lượt đã có điểm thì không lấy lượt còn chờ chấm tự luận (điểm đang tạm tính, D-80)
                    var scored = all.Where(r => r.PendingManualCount == 0).ToList();
                    var g = scored.Count > 0 ? scored : [.. all];
                    // Làm lại nhiều lần trong tháng: lấy theo chính sách tính điểm của đề (cao nhất / lần cuối)
                    var chosen = exam.RetakeScoringPolicy == RetakeScoringPolicy.Highest
                        ? g.OrderByDescending(r => r.MaxScore > 0 ? r.TotalScore / r.MaxScore : 0).ThenByDescending(r => r.SubmittedAt).First()
                        : g.OrderByDescending(r => r.SubmittedAt).First();
                    return new ClassScoreItemDto(
                        exam.Id,
                        exam.Code,
                        exam.Name,
                        chosen.AttemptId,
                        chosen.SubmittedAt,
                        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(chosen.SubmittedAt, DateTimeKind.Utc), zone)),
                        chosen.TotalScore,
                        chosen.MaxScore,
                        ToScale10(chosen.TotalScore, chosen.MaxScore),
                        chosen.PendingManualCount > 0);
                })
                .OrderBy(i => i.SubmittedAt)
                .ToList();

            // Bài còn câu tự luận chờ chấm chưa có điểm chính thức: hiện nhưng không tính vào trung bình
            var counted = items.Where(i => !i.PendingManual).ToList();
            var total = counted.Sum(i => i.Score10);
            decimal? average = counted.Count > 0 ? Math.Round(total / counted.Count, 2, MidpointRounding.AwayFromZero) : null;
            rows.Add(new ClassScoreStudentDto(student.Id, student.UserName, student.FullName, items, counted.Count, total, average));
        }

        var culture = CultureInfo.GetCultureInfo("vi-VN");
        var ordered = rows
            .OrderBy(r => r.Average10 is null)
            .ThenByDescending(r => r.Average10)
            .ThenBy(r => r.FullName, StringComparer.Create(culture, ignoreCase: true))
            .ThenBy(r => r.UserName, StringComparer.Ordinal)
            .ToList();
        var averages = ordered.Where(r => r.Average10 is not null).Select(r => r.Average10!.Value).ToList();
        decimal? classAverage = averages.Count > 0 ? Math.Round(averages.Average(), 2, MidpointRounding.AwayFromZero) : null;

        return new ClassScoreReportDto(classroom.Id, classroom.Code, classroom.Name, year, month, ordered, classAverage);
    }

    public async Task<Result<ExportFile>> ExportAsync(Guid classroomId, ClassScoreReportQuery query, CancellationToken ct)
    {
        var report = await GetAsync(classroomId, query, ct);
        if (!report.IsSuccess)
        {
            return Result<ExportFile>.Failure(report.Errors);
        }

        var r = report.Value;
        var fileName = $"diem-trung-binh-{r.ClassroomCode}-{r.Year}-{r.Month:00}.xlsx";
        return new ExportFile(fileName, XlsxContentType, exporter.Export(r));
    }

    /// <summary>Quy điểm về thang 10, làm tròn 2 chữ số (đề có tổng điểm khác nhau vẫn cộng được).</summary>
    internal static decimal ToScale10(decimal score, decimal max) =>
        max <= 0 ? 0 : Math.Round(score / max * 10m, 2, MidpointRounding.AwayFromZero);

    private bool TryParseMonth(string? value, TimeZoneInfo zone, out int year, out int month)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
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
