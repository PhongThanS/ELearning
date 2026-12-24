using System.Globalization;
using System.IO.Compression;
using System.Text;
using ELearning.Application.AnswerImages;
using ELearning.Application.Audit;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Media;
using ELearning.Domain.Exams;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.EssayPackages;

/// <summary>
/// Gói tải về không có họ tên, tên đăng nhập, lớp hay mã tài khoản vì được đưa ra dịch vụ bên ngoài; chỉ có mã bài (D-95).
/// </summary>
internal sealed class EssayPackageService(
    IAppDbContext db, IAnswerImageStore answerImages, IMediaStore media, IAuditService audit) : IEssayPackageService
{
    private const string All = "ALL";
    private const string Pending = "PENDING";

    public async Task<Result<EssayPackageSummaryDto>> SummaryAsync(Guid examId, EssayPackageQuery query, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var items = await PlanAsync(examId, StatusOf(query), ct);
        var questionIds = items.Select(i => i.ExamQuestionId).Distinct().ToList();
        var withoutAnswer = await db.ExamQuestions
            .CountAsync(q => questionIds.Contains(q.Id) && (q.Explanation == null || q.Explanation.Trim() == string.Empty), ct);
        return new EssayPackageSummaryDto(
            items.Count, items.Sum(i => i.ImageCount), items.Sum(i => i.ImageBytes), EssayPackagePlanner.Split(items).Count, withoutAnswer,
            EssayPackageGuide.Text);
    }

    public async Task<Result<EssayPackageFile>> CreateAsync(Guid examId, EssayPackageQuery query, CancellationToken ct)
    {
        var examCode = await db.Exams.Where(e => e.Id == examId).Select(e => e.Code).SingleOrDefaultAsync(ct);
        if (examCode is null)
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var status = StatusOf(query);
        var parts = EssayPackagePlanner.Split(await PlanAsync(examId, status, ct));
        if (parts.Count == 0)
        {
            return Error.Business(ErrorCodes.GradingPackageEmpty, "Không có bài tự luận nào để tải về.");
        }

        if (query.Part < 1 || query.Part > parts.Count)
        {
            return Error.Business(ErrorCodes.GradingPackageEmpty, "Phần này không còn bài nào. Hãy mở lại hộp thoại tải về để xem số phần hiện tại.");
        }

        var part = parts[query.Part - 1];
        // File tạm thay cho bộ nhớ: một phần thường tới 25 MB, một bài lớn có thể tới 100 MB
        var file = new FileStream(
            Path.Combine(Path.GetTempPath(), $"essay-package-{Guid.NewGuid():N}.zip"),
            new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose,
            });
        try
        {
            await WriteAsync(file, examId, examCode, part, ct);
            audit.Write(
                AuditActions.EssayGradingExported,
                nameof(Exam),
                examId,
                newValue: new { Status = status, query.Part, PartCount = parts.Count, ItemCount = part.Count, ImageCount = part.Sum(i => i.ImageCount) });
            await db.SaveChangesAsync(ct);
            file.Position = 0;
            return new EssayPackageFile(EssayPackageText.FileName(examCode, query.Part, parts.Count), file);
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private static string StatusOf(EssayPackageQuery query) =>
        string.Equals(query.Status, All, StringComparison.OrdinalIgnoreCase) ? All : Pending;

    /// <summary>Mọi bài của đề, chỉ các cột nhẹ để chia phần; nội dung và ảnh chỉ nạp cho phần được tải.</summary>
    private async Task<List<PlannedItem>> PlanAsync(Guid examId, string status, CancellationToken ct)
    {
        var essays = GradableEssays.Query(db).Where(x => x.Attempt.ExamId == examId && x.Answer.IsAnswered);
        if (status == Pending)
        {
            essays = essays.Where(x => x.Answer.ManualScore == null);
        }

        var rows = await essays
            .OrderBy(x => x.Attempt.SubmittedAt).ThenBy(x => x.Attempt.Id).ThenBy(x => x.Question.QuestionOrder)
            .Select(x => new
            {
                x.Question.Id,
                AnswerId = x.Answer.Id,
                ExamQuestionId = x.Snapshot.Id,
                Chars = x.Answer.AnswerText == null ? 0 : x.Answer.AnswerText.Length,
            })
            .ToListAsync(ct);
        var images = await db.AttemptAnswerImages.AsNoTracking()
            .Join(essays, i => i.AttemptAnswerId, x => x.Answer.Id, (i, _) => new { i.AttemptAnswerId, i.SizeBytes })
            .GroupBy(i => i.AttemptAnswerId)
            .Select(g => new { g.Key, Count = g.Count(), Bytes = g.Sum(i => (long)i.SizeBytes) })
            .ToDictionaryAsync(g => g.Key, ct);
        return rows.ConvertAll(r =>
        {
            var image = images.GetValueOrDefault(r.AnswerId);
            return new PlannedItem(r.Id, r.AnswerId, r.ExamQuestionId, r.Chars, image?.Count ?? 0, image?.Bytes ?? 0);
        });
    }

    private async Task WriteAsync(Stream output, Guid examId, string examCode, List<PlannedItem> part, CancellationToken ct)
    {
        var codes = await GradableEssays.QuestionCodesAsync(db, examId, ct);
        var questionIds = part.Select(i => i.ExamQuestionId).Distinct().ToList();
        var questions = (await db.ExamQuestions.AsNoTracking()
                .Where(q => questionIds.Contains(q.Id))
                .Select(q => new { q.Id, q.Score, q.Content, q.Explanation, q.TheoryBasis })
                .ToListAsync(ct))
            .ToDictionary(q => q.Id, q => new PackageQuestion(codes[q.Id], q.Score, q.Content, q.Explanation, q.TheoryBasis));
        var ordered = codes.Keys.Where(questions.ContainsKey).Select(id => questions[id]).ToList();

        var answerIds = part.ConvertAll(i => i.AnswerId);
        var texts = await db.AttemptAnswers.AsNoTracking()
            .Where(a => answerIds.Contains(a.Id)).Select(a => new { a.Id, a.AnswerText }).ToDictionaryAsync(a => a.Id, a => a.AnswerText, ct);
        var images = (await db.AttemptAnswerImages.AsNoTracking()
                .Where(i => answerIds.Contains(i.AttemptAnswerId)).OrderBy(i => i.DisplayOrder)
                .Select(i => new { i.AttemptAnswerId, i.DisplayOrder, i.StorageKey, i.ContentType })
                .ToListAsync(ct))
            .ToLookup(i => i.AttemptAnswerId);

        await using var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8, ct);
        await WriteTextAsync(zip, "HUONG-DAN.md", EssayPackageGuide.Text, ct);
        await WriteQuestionsAsync(zip, examCode, ordered, ct);

        var items = new List<PackageItem>(part.Count);
        foreach (var planned in part)
        {
            var code = EssayItemCode.For(planned.AttemptQuestionId);
            var (pages, missing) = (new List<string>(), new List<string>());
            foreach (var image in images[planned.AnswerId])
            {
                var name = string.Create(CultureInfo.InvariantCulture, $"{code}_t{image.DisplayOrder}.{Extension(image.ContentType)}");
                (await TryWriteAsync(zip, $"anh/{name}", answerImages.OpenRead(image.StorageKey), ct) ? pages : missing).Add(name);
            }

            var question = questions[planned.ExamQuestionId];
            items.Add(new PackageItem(code, question.Code, question.MaxScore, texts[planned.AnswerId], pages, missing));
        }

        await WriteTextAsync(zip, "cham-diem.md", EssayPackageText.Grading(examId, items), ct);
    }

    private async Task WriteQuestionsAsync(ZipArchive zip, string examCode, List<PackageQuestion> questions, CancellationToken ct)
    {
        var mediaIds = questions.SelectMany(q => q.MediaIds).Distinct().ToList();
        var files = await db.MediaFiles.AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id)).Select(m => new { m.Id, m.Sha256, m.ContentType }).ToDictionaryAsync(m => m.Id, ct);
        var paths = new Dictionary<(string, Guid), string>();
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var question in questions)
        {
            foreach (var (id, index) in question.MediaIds.Select((id, i) => (id, i)))
            {
                var file = files.GetValueOrDefault(id);
                var path = string.Create(
                    CultureInfo.InvariantCulture, $"hinh-de/{question.Code}-{index + 1}.{Extension(file?.ContentType ?? "image/png")}");
                paths[(question.Code, id)] = path;
                if (!await TryWriteAsync(zip, path, file is null ? null : media.OpenRead(file.Sha256), ct))
                {
                    missing.Add(path);
                }
            }
        }

        await WriteTextAsync(zip, "de-bai.md", EssayPackageText.Questions(examCode, questions, paths, missing), ct);
    }

    private static async Task WriteTextAsync(ZipArchive zip, string path, string text, CancellationToken ct)
    {
        await using var entry = await zip.CreateEntry(path, CompressionLevel.Optimal).OpenAsync(ct);
        await entry.WriteAsync(Encoding.UTF8.GetBytes(text), ct);
    }

    /// <summary>Chép nguyên file ảnh, không nén lại; false nếu không có trên đĩa.</summary>
    private static async Task<bool> TryWriteAsync(ZipArchive zip, string path, Stream? source, CancellationToken ct)
    {
        if (source is null)
        {
            return false;
        }

        await using (source)
        {
            await using var entry = await zip.CreateEntry(path, CompressionLevel.NoCompression).OpenAsync(ct);
            await source.CopyToAsync(entry, ct);
        }

        return true;
    }

    private static string Extension(string contentType) => contentType switch
    {
        "image/jpeg" => "jpg",
        "image/gif" => "gif",
        "image/webp" => "webp",
        _ => "png",
    };
}
