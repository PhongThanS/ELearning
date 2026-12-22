using ELearning.Application.Admin;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Attempts;
using ELearning.Domain.Exams;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Submissions;

/// <summary>File bài làm học sinh tự tải sau khi nộp (D-80).</summary>
public interface ISubmissionFileService
{
    /// <summary>
    /// Chỉ gồm câu trả lời của chính học sinh; không có đáp án, đúng / sai, điểm hay lời giải ở mọi chính sách xem lại.
    /// </summary>
    Task<Result<ExportFile>> GetForStudentAsync(Guid userId, Guid attemptId, CancellationToken ct);
}

internal sealed class SubmissionFileService(SubmissionLoader loader, IAppDbContext db) : ISubmissionFileService
{
    public async Task<Result<ExportFile>> GetForStudentAsync(Guid userId, Guid attemptId, CancellationToken ct)
    {
        if (!await db.ExamAttempts.AnyAsync(a => a.Id == attemptId && a.UserId == userId, ct))
        {
            return Error.NotFound(ErrorCodes.AttemptNotFound, "Không tìm thấy lượt thi.");
        }

        var submission = await loader.LoadAsync(attemptId, ct);
        if (submission.Attempt.IsInProgress)
        {
            return Error.Business(ErrorCodes.ResultNotAvailable, "Lượt thi chưa được nộp.");
        }

        var doc = submission.ToDocument(classNames: null, includeKey: false);
        return new ExportFile(
            FileName("bai-lam", doc), "text/markdown; charset=utf-8", System.Text.Encoding.UTF8.GetBytes(SubmissionMarkdown.Render(doc, images: null)));
    }

    /// <summary>Ví dụ <c>ket-qua_hs01_20261222.md</c>; tên đăng nhập chỉ giữ ký tự an toàn cho tên file.</summary>
    internal static string FileName(string prefix, SubmissionDocument doc)
    {
        var user = string.Concat(doc.StudentUserName.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}_{user}_{doc.SubmittedAtLocal:yyyyMMdd}.md");
    }
}

/// <summary>Lượt thi kèm snapshot đề, đủ để dựng file và email.</summary>
internal sealed record LoadedSubmission(
    ExamAttempt Attempt,
    string ExamName,
    ExamVersion Version,
    IReadOnlyDictionary<Guid, ExamQuestion> Snapshot,
    string StudentName,
    string StudentUserName,
    TimeZoneInfo Zone)
{
    public SubmissionDocument ToDocument(string? classNames, bool includeKey) =>
        SubmissionDocumentBuilder.Build(Attempt, ExamName, Version, Snapshot, (StudentName, StudentUserName), classNames, Zone, includeKey);
}

internal sealed class SubmissionLoader(IAppDbContext db, IOptions<AppOptions> appOptions)
{
    public async Task<LoadedSubmission> LoadAsync(Guid attemptId, CancellationToken ct)
    {
        var attempt = await db.ExamAttempts.AsNoTracking()
            .Include(a => a.Questions).ThenInclude(q => q.Answer).ThenInclude(a => a.SelectedOptions)
            .SingleAsync(a => a.Id == attemptId, ct);
        var version = await db.ExamVersions.AsNoTracking().SingleAsync(v => v.Id == attempt.ExamVersionId, ct);
        var snapshot = await db.ExamQuestions.AsNoTracking().AsSplitQuery()
            .Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .Where(q => q.ExamVersionId == attempt.ExamVersionId)
            .ToDictionaryAsync(q => q.Id, ct);
        var examName = await db.Exams.Where(e => e.Id == attempt.ExamId).Select(e => e.Name).SingleAsync(ct);
        var student = await db.Users.Where(u => u.Id == attempt.UserId).Select(u => new { u.FullName, u.UserName }).SingleAsync(ct);
        return new LoadedSubmission(
            attempt, examName, version, snapshot, student.FullName, student.UserName,
            TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone));
    }
}
