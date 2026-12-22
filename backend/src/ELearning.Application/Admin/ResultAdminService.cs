using ELearning.Application.Audit;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Admin;

public interface IResultAdminService
{
    Task<Result<PagedResult<AdminResultRowDto>>> ListAsync(Guid examId, AdminResultQuery query, CancellationToken ct);

    Task<Result<ExportFile>> ExportAsync(Guid examId, bool officialOnly, CancellationToken ct);

    Task<Result<ResultMatrixDto>> GetMatrixAsync(Guid examId, ResultMatrixQuery query, CancellationToken ct);
}

/// <summary>Danh sách và export kết quả (docs/05-api.md mục 6.8). Lượt bị hủy không bao giờ là điểm chính thức.</summary>
internal sealed class ResultAdminService(
    IAppDbContext db, IResultExporter exporter, IAuditService audit, TimeProvider time) : IResultAdminService
{
    public const int MaxExportRows = 20_000;

    public async Task<Result<PagedResult<AdminResultRowDto>>> ListAsync(Guid examId, AdminResultQuery query, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var rows = await LoadRowsAsync(exam, query.Keyword, ct);
        if (query.Official)
        {
            rows = rows.Where(r => r.IsOfficial).ToList();
        }

        IEnumerable<AdminResultRowDto> sorted = (query.SortBy?.ToLowerInvariant(), query.SortDescending) switch
        {
            ("totalscore", false) => rows.OrderBy(r => r.TotalScore),
            ("totalscore", true) => rows.OrderByDescending(r => r.TotalScore),
            ("username", true) => rows.OrderByDescending(r => r.UserName, StringComparer.OrdinalIgnoreCase),
            ("username", false) => rows.OrderBy(r => r.UserName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.AttemptNumber),
            ("submittedat", false) => rows.OrderBy(r => r.SubmittedAt),
            _ => rows.OrderByDescending(r => r.SubmittedAt),
        };

        var list = sorted.ToList();
        return new PagedResult<AdminResultRowDto>(
            list.Skip(query.Skip).Take(query.PageSize).ToList(), query.Page, query.PageSize, list.Count);
    }

    public async Task<Result<ExportFile>> ExportAsync(Guid examId, bool officialOnly, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var rows = await LoadRowsAsync(exam, null, ct);
        if (officialOnly)
        {
            rows = rows.Where(r => r.IsOfficial).ToList();
        }

        rows = [.. rows.OrderBy(r => r.UserName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.AttemptNumber).Take(MaxExportRows)];
        var content = exporter.Export(exam.Code, exam.Name, rows);
        audit.Write(AuditActions.ResultsExported, nameof(Exam), exam.Id, newValue: new { officialOnly, Rows = rows.Count });
        await db.SaveChangesAsync(ct);

        var stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture);
        return new ExportFile(
            $"ket-qua-{exam.Code}-{stamp}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            content);
    }

    public async Task<Result<ResultMatrixDto>> GetMatrixAsync(Guid examId, ResultMatrixQuery query, CancellationToken ct)
    {
        var sortBy = query.SortBy?.ToLowerInvariant() ?? "totalscore";
        if (sortBy is not ("totalscore" or "username"))
        {
            return Error.Validation("SORT_INVALID", "Chỉ sắp xếp được theo totalScore hoặc userName.", "sortBy");
        }

        var exam = await db.Exams.AsNoTracking().SingleOrDefaultAsync(e => e.Id == examId, ct);
        if (exam is null)
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var versions = await db.ExamVersions.AsNoTracking()
            .Where(v => v.ExamId == examId && v.Status != ExamVersionStatus.Draft)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new { v.Id, v.VersionNumber, v.Status, v.EssayGradingMode })
            .ToListAsync(ct);
        var version = query.VersionId is { } id
            ? versions.Find(v => v.Id == id)
            : versions.Find(v => v.Status == ExamVersionStatus.Published) ?? versions.FirstOrDefault();
        if (version is null)
        {
            return Error.NotFound(message: "Không tìm thấy phiên bản đề.");
        }

        // Một học viên một lượt chính thức cho cả đề (D-08); lượt đó chỉ hiện ở phiên bản đã làm
        var official = (await LoadRowsAsync(exam, null, ct)).Where(r => r.IsOfficial).ToList();
        var officialIds = official.Select(r => r.AttemptId).ToList();
        var versionByAttempt = await db.ExamAttempts.AsNoTracking()
            .Where(a => officialIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.ExamVersionId, ct);
        var inVersion = official.Where(r => versionByAttempt[r.AttemptId] == version.Id)
            .OrderBy(r => r.UserName, StringComparer.OrdinalIgnoreCase).ToList();
        IEnumerable<AdminResultRowDto> sorted = sortBy == "username"
            ? query.SortDescending ? inVersion.AsEnumerable().Reverse() : inVersion
            : string.Equals(query.SortDir, "asc", StringComparison.OrdinalIgnoreCase)
                ? inVersion.OrderBy(r => r.TotalScore)
                : inVersion.OrderByDescending(r => r.TotalScore);
        var page = sorted.Skip(query.Skip).Take(query.PageSize).ToList();

        var questions = await db.ExamQuestions.AsNoTracking()
            .Where(q => q.ExamVersionId == version.Id)
            .OrderBy(q => q.QuestionOrder)
            .Select(q => new { q.Id, q.QuestionOrder, q.QuestionType, q.IsVoided, Preview = q.Content.Substring(0, 200) })
            .ToListAsync(ct);

        // Tổng tính ở database trên mọi lượt chính thức của phiên bản, không chỉ trang đang xem
        var allIds = inVersion.Select(r => r.AttemptId).ToList();
        var totals = await db.AttemptQuestions.AsNoTracking()
            .Where(q => allIds.Contains(q.AttemptId))
            .Select(q => new { q.ExamQuestionId, Correct = q.Answer.IsCorrect == true ? 1 : 0, q.TimeSpentSeconds })
            .GroupBy(q => q.ExamQuestionId)
            .Select(g => new
            {
                g.Key,
                Count = g.Count(),
                Correct = g.Sum(q => q.Correct),
                AverageTime = g.Average(q => (double?)q.TimeSpentSeconds),
            })
            .ToDictionaryAsync(g => g.Key, ct);

        var pageIds = page.Select(r => r.AttemptId).ToList();
        var cells = (await db.AttemptQuestions.AsNoTracking()
            .Where(q => pageIds.Contains(q.AttemptId))
            .Select(q => new { q.AttemptId, q.ExamQuestionId, q.TimeSpentSeconds, q.Answer.IsAnswered, q.Answer.IsCorrect, q.Answer.Score, q.Answer.ManualScore })
            .ToListAsync(ct))
            .ToDictionary(q => (q.AttemptId, q.ExamQuestionId));

        var essaysGraded = version.EssayGradingMode == EssayGradingMode.Manual;
        var columns = questions.Select(q =>
        {
            var total = totals.GetValueOrDefault(q.Id);
            return new ResultMatrixQuestionDto(
                q.Id, q.QuestionOrder, q.QuestionType, q.IsVoided, q.Preview, total?.Count ?? 0,
                q.IsVoided || (q.QuestionType == QuestionType.Essay && !essaysGraded) ? null : total?.Correct ?? 0,
                total?.AverageTime is { } average ? (int)Math.Round(average, MidpointRounding.AwayFromZero) : null);
        }).ToList();

        var rows = page.Select(r => new ResultMatrixRowDto(
            r.AttemptId, r.UserId, r.UserName, r.FullName, r.AttemptNumber, r.SubmittedAt, r.DurationSeconds, r.TotalScore, r.MaxScore,
            questions.Select(q => cells.TryGetValue((r.AttemptId, q.Id), out var c)
                ? new ResultMatrixCellDto(
                    StateOf(q.QuestionType, essaysGraded, c.IsAnswered, c.IsCorrect, c.ManualScore),
                    c.TimeSpentSeconds,
                    q.QuestionType == QuestionType.Essay && essaysGraded && (c.ManualScore is not null || q.IsVoided) ? c.Score : null)
                : null).ToList())).ToList();

        var counts = versionByAttempt.Values.CountBy(v => v).ToDictionary();
        return new ResultMatrixDto(
            version.Id,
            version.VersionNumber,
            versions.Select(v => new ResultMatrixVersionDto(v.Id, v.VersionNumber, counts.GetValueOrDefault(v.Id))).ToList(),
            columns,
            new PagedResult<ResultMatrixRowDto>(rows, query.Page, query.PageSize, inVersion.Count));
    }

    private static ResultCellState StateOf(QuestionType type, bool essaysGraded, bool isAnswered, bool? isCorrect, decimal? manualScore) =>
        // Tự luận: chỉ xét đúng / sai khi đề chấm tay (D-80) và đã rõ kết quả; chờ chấm hoặc được một phần điểm thì vẫn là ESSAY
        type == QuestionType.Essay && (!essaysGraded || (isAnswered && isCorrect != true && manualScore != 0)) ? ResultCellState.Essay
        : isCorrect == true ? ResultCellState.Correct
        : isAnswered ? ResultCellState.Wrong
        : ResultCellState.Blank;

    /// <summary>Mọi kết quả của đề; đánh dấu điểm chính thức theo RetakeScoringPolicy (D-08).</summary>
    private async Task<List<AdminResultRowDto>> LoadRowsAsync(Exam exam, string? keyword, CancellationToken ct)
    {
        var query = db.ExamResults.AsNoTracking().Where(r => r.ExamId == exam.Id)
            .Join(db.ExamAttempts, r => r.AttemptId, a => a.Id, (r, a) => new { r, a })
            .Join(db.Users, x => x.r.UserId, u => u.Id, (x, u) => new { x.r, x.a, u });
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = Common.Like.Contains(keyword);
            query = query.Where(x => EF.Functions.ILike(x.u.UserName, kw) || EF.Functions.ILike(x.u.FullName, kw));
        }

        var raw = await query.Select(x => new
        {
            x.r.AttemptId,
            x.u.Id,
            x.u.UserName,
            x.u.FullName,
            x.u.Email,
            x.a.AttemptNumber,
            x.a.Status,
            x.r.StartedAt,
            x.r.SubmittedAt,
            x.r.DurationSeconds,
            x.r.TotalScore,
            x.r.MaxScore,
            x.r.Percentage,
            x.r.CorrectCount,
            x.r.TotalQuestion,
            x.r.Passed,
            x.r.PendingManualCount,
        }).ToListAsync(ct);

        var official = raw
            // Còn câu tự luận chờ chấm thì chưa phải điểm chính thức (D-80), như phía học viên
            .Where(r => r.Status != AttemptStatus.Cancelled && r.PendingManualCount == 0)
            .GroupBy(r => r.Id)
            .Select(g => exam.RetakeScoringPolicy == RetakeScoringPolicy.Highest
                ? g.OrderByDescending(r => r.TotalScore).ThenByDescending(r => r.SubmittedAt).First().AttemptId
                : g.OrderByDescending(r => r.SubmittedAt).First().AttemptId)
            .ToHashSet();

        return raw.Select(r => new AdminResultRowDto(
            r.AttemptId, r.Id, r.UserName, r.FullName, r.Email, r.AttemptNumber, r.Status, r.StartedAt, r.SubmittedAt,
            r.DurationSeconds, r.TotalScore, r.MaxScore, r.Percentage, r.CorrectCount, r.TotalQuestion, r.Passed,
            official.Contains(r.AttemptId), r.PendingManualCount)).ToList();
    }
}
