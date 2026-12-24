using System.Text;
using ELearning.Application.AnswerImages;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Submissions;
using ELearning.Domain.Enums;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.EssayPackages;

internal sealed class EssayImportService(IAppDbContext db, AnswerImageLinks imageLinks) : IEssayImportService
{
    private sealed record Found(EssayImportItemDto Item, string? Problem);

    public async Task<Result<EssayImportPreviewDto>> PreviewAsync(Guid examId, EssayImportPreviewRequest request, CancellationToken ct)
    {
        if (!await db.Exams.AnyAsync(e => e.Id == examId, ct))
        {
            return Error.NotFound(ErrorCodes.ExamNotFound, "Không tìm thấy đề thi.");
        }

        var read = Read(examId, request);
        if (read.IsFailure)
        {
            return Result<EssayImportPreviewDto>.Failure(read.Errors);
        }

        var (entries, ignored) = read.Value;
        var (found, ambiguous) = await FindAsync(examId, entries.Where(e => e.Code is not null).Select(e => e.Code!).ToHashSet(StringComparer.Ordinal), ct);

        var known = entries.Where(e => e.Code is not null && found.ContainsKey(e.Code)).Select(e => e.Code!).ToHashSet(StringComparer.Ordinal);
        var images = (request.ImageNames ?? [])
            .Select(name => (Name: name, Match: GradingFileMerger.ParseImageName(name)))
            .ToLookup(i => i.Match is { } m && known.Contains(m.Code) ? m.Code : null, i => new EssayImportImageDto(i.Name, i.Match?.Page ?? 0));

        var manyFiles = (request.Files?.Count ?? 0) - ignored.Count > 1;
        var rows = entries.ConvertAll(e => ToRow(
            e,
            e.Code is null ? null : found.GetValueOrDefault(e.Code),
            e.Code is not null && ambiguous.Contains(e.Code),
            e.Code is null ? [] : images[e.Code].OrderBy(i => i.Page).ToList(),
            manyFiles));
        return new EssayImportPreviewDto(rows, images[null].Select(i => i.Name).ToList(), ignored);
    }

    private static Result<(List<GradingEntry> Entries, List<string> Ignored)> Read(Guid examId, EssayImportPreviewRequest request)
    {
        static Error Invalid(string message) => Error.Validation(ErrorCodes.GradingFileInvalid, message, "files");

        var files = request.Files ?? [];
        if (files.Any(f => f?.Content is null) || (request.ImageNames ?? []).Any(n => n is null))
        {
            return Invalid("Dữ liệu file gửi lên không hợp lệ.");
        }

        if (files.Count > EssayPackageLimits.MaxGradingFiles || files.Sum(f => (long)Encoding.UTF8.GetByteCount(f.Content!)) > EssayPackageLimits.MaxGradingBytes)
        {
            return Invalid($"Các file .md tối đa {EssayPackageLimits.MaxGradingFiles} file và tổng {EssayPackageLimits.MaxGradingBytes / 1024 / 1024} MB.");
        }

        if (request.ImageNames?.Count > EssayPackageLimits.MaxImportImages)
        {
            return Invalid($"Mỗi lần nạp tối đa {EssayPackageLimits.MaxImportImages} ảnh.");
        }

        var blocks = new List<GradingBlock>();
        var ignored = new List<string>();
        for (var i = 0; i < files.Count; i++)
        {
            var name = string.IsNullOrWhiteSpace(files[i].Name) ? $"file-{i + 1}.md" : files[i].Name!;
            if (!GradingFileParser.IsGradingFile(files[i].Content!))
            {
                ignored.Add(name);
                continue;
            }

            var file = GradingFileParser.Parse(name, files[i].Content!);
            if (file.IsFailure)
            {
                return file.FirstError;
            }

            if (file.Value.ExamId != examId)
            {
                return Error.Validation(
                    ErrorCodes.GradingFileWrongExam, $"File {name} là của đề khác. Hãy mở đúng đề rồi nạp lại.", "files");
            }

            // Hai file trùng tên (khác thư mục) vẫn là hai file: đánh số để không bị báo nhầm là mã lặp trong một file
            var unique = blocks.Exists(b => b.FileName == name) ? $"{name} ({i + 1})" : name;
            blocks.AddRange(unique == name ? file.Value.Blocks : GradingFileParser.Parse(unique, files[i].Content!).Value.Blocks);
        }

        if (blocks.Count == 0)
        {
            return Invalid($"Không có bài nào để nạp. File điểm phải là cham-diem.md trong gói tải về, dòng đầu là \"{EssayPackageText.FormatLine}\".");
        }

        var entries = GradingFileMerger.Merge(blocks);
        return entries.Count > EssayPackageLimits.MaxImportItems
            ? Invalid($"Mỗi lần nạp tối đa {EssayPackageLimits.MaxImportItems} bài.")
            : (entries, ignored);
    }

    /// <summary>Tìm bài theo mã trong các câu tự luận của đề; mã không lưu trong CSDL nên tính lại cho mọi bài.</summary>
    private async Task<(Dictionary<string, Found> Found, HashSet<string> Ambiguous)> FindAsync(Guid examId, HashSet<string> codes, CancellationToken ct)
    {
        var essays =
            from a in db.ExamAttempts.AsNoTracking()
            join aq in db.AttemptQuestions.AsNoTracking() on a.Id equals aq.AttemptId
            join eq in db.ExamQuestions.AsNoTracking() on aq.ExamQuestionId equals eq.Id
            where a.ExamId == examId && a.Status != AttemptStatus.InProgress && eq.QuestionType == QuestionType.Essay
            select new { a, aq, eq };
        var matches = (await essays.Select(x => x.aq.Id).ToListAsync(ct))
            .Select(id => (Id: id, Code: EssayItemCode.For(id)))
            .Where(x => codes.Contains(x.Code))
            .GroupBy(x => x.Code, x => x.Id, StringComparer.Ordinal)
            .ToList();
        var ambiguous = matches.Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var ids = matches.Where(g => g.Count() == 1).Select(g => g.Single()).ToList();

        var questionCodes = await GradableEssays.QuestionCodesAsync(db, examId, ct);
        var images = await imageLinks.LoadAsync(db, ids, ct);
        var rows = await (
            from x in essays
            join answer in db.AttemptAnswers.AsNoTracking() on x.aq.Id equals answer.AttemptQuestionId
            join v in db.ExamVersions.AsNoTracking() on x.a.ExamVersionId equals v.Id
            join u in db.Users.AsNoTracking() on x.a.UserId equals u.Id
            where ids.Contains(x.aq.Id)
            select new
            {
                AttemptId = x.a.Id,
                x.a.Status,
                x.a.AttemptNumber,
                AttemptQuestionId = x.aq.Id,
                ExamQuestionId = x.eq.Id,
                x.eq.Score,
                x.eq.IsVoided,
                v.EssayGradingMode,
                u.UserName,
                u.FullName,
                answer.IsAnswered,
                answer.AnswerText,
                answer.ManualScore,
                answer.ManualGradedAt,
            }).ToListAsync(ct);
        return (rows.ToDictionary(
            r => EssayItemCode.For(r.AttemptQuestionId),
            r => new Found(
                new EssayImportItemDto(
                    r.AttemptId, r.AttemptQuestionId, r.UserName, r.FullName, r.AttemptNumber, questionCodes[r.ExamQuestionId], r.Score,
                    r.ManualScore, r.ManualGradedAt, r.AnswerText, images[r.AttemptQuestionId].ToList()),
                r switch
                {
                    { Status: AttemptStatus.Cancelled } => "Lượt thi đã bị hủy.",
                    { EssayGradingMode: not EssayGradingMode.Manual } => "Đề này không chấm tay câu tự luận.",
                    { IsVoided: true } => "Câu đã hủy.",
                    { IsAnswered: false } => "Học sinh bỏ trống câu này nên không cần chấm.",
                    _ => null,
                }),
            StringComparer.Ordinal), ambiguous);
    }

    private static EssayImportRowDto ToRow(GradingEntry entry, Found? found, bool ambiguous, List<EssayImportImageDto> images, bool manyFiles)
    {
        var errors = entry.Errors.ToList();
        void AddError(string message) => errors.Add(new GradingIssue(message, entry.FileName, entry.Line));

        if (ambiguous)
        {
            AddError("Mã này trùng giữa hai bài. Hãy chấm bài này trên trang Chấm tự luận.");
        }
        else if (found is null && entry.Code is not null)
        {
            AddError("Mã này không có trong đề.");
        }
        else if (found?.Problem is { } problem)
        {
            AddError(problem);
        }

        // Giới hạn lấy từ hệ thống, không đọc @max trong file
        if (found is not null && entry.Score is { } score && score.Value > found.Item.MaxScore)
        {
            errors.Add(new GradingIssue(
                $"Điểm {SubmissionMarkdown.Number(score.Value)} lớn hơn điểm của câu ({SubmissionMarkdown.Number(found.Item.MaxScore)}).",
                score.FileName, score.Line));
        }

        foreach (var page in images.GroupBy(i => i.Page).Where(g => g.Count() > 1))
        {
            errors.Add(new GradingIssue($"Có {page.Count()} ảnh đã chữa cho trang {page.Key}: {string.Join(", ", page.Select(i => i.Name))}."));
        }

        var status = errors.Count > 0 ? EssayImportStatus.Error
            : entry.Score is null ? EssayImportStatus.Empty
            : found!.Item.CurrentScore is not null ? EssayImportStatus.AlreadyGraded
            : EssayImportStatus.Ready;
        var warnings = entry.Warnings.ToList();
        if (status is EssayImportStatus.Ready or EssayImportStatus.AlreadyGraded && images.Count == 0 && found!.Item.Images.Count > 0)
        {
            warnings.Add(new GradingIssue("Chưa có ảnh đã chữa."));
        }

        List<string> Texts(List<GradingIssue> issues) => issues.ConvertAll(i =>
            i.Line is null ? i.Message : $"{(manyFiles ? $"{i.FileName}, dòng" : "Dòng")} {i.Line}: {i.Message}");

        return new EssayImportRowDto(
            entry.Code ?? entry.RawCode, status, entry.FileName, entry.Line, found?.Item, entry.Score?.Value, entry.Comment, images,
            Texts(errors), Texts(warnings));
    }
}
