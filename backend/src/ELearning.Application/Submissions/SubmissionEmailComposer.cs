using System.Net;
using System.Text;
using ELearning.Application.AnswerImages;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Submissions;

/// <summary>Người nhận đã tra lại ngay lúc gửi.</summary>
/// <param name="CanSeeAnswers">Có Attempt.View: quyền đang được xem đáp án ở API chi tiết lượt thi.</param>
internal sealed record SubmissionRecipient(Guid UserId, string FullName, string Email, bool CanSeeAnswers);

/// <summary>
/// Soạn email bài nộp (D-80). Người không có Attempt.View nhận mẫu không có điểm, số câu / số ý đúng, ✓ / ✗ và đáp án,
/// ở cả thân email lẫn file đính kèm.
/// </summary>
internal sealed class SubmissionEmailComposer(
    IAppDbContext db, SubmissionLoader loader, IAnswerImageStore images, IOptions<AppOptions> appOptions)
{
    /// <summary>Tổng dung lượng đính kèm tối đa; quá thì bỏ ảnh, giữ file .md.</summary>
    public const int MaxAttachmentBytes = 15 * 1024 * 1024;

    public async Task<EmailMessage> ComposeAsync(SubmissionEmail email, SubmissionRecipient recipient, CancellationToken ct)
    {
        var submission = await loader.LoadAsync(email.AttemptId, ct);
        var attempt = submission.Attempt;
        var classNames = await db.Classrooms.AsNoTracking()
            .Where(c => c.IsActive && c.HomeroomTeacherId == recipient.UserId && c.Students.Any(s => s.UserId == attempt.UserId))
            .OrderBy(c => c.Name).Select(c => c.Name)
            .ToListAsync(ct);
        var doc = submission.ToDocument(string.Join(", ", classNames), recipient.CanSeeAnswers);

        var (files, names) = await LoadImagesAsync(attempt, ct);
        var markdown = Encoding.UTF8.GetBytes(SubmissionMarkdown.Render(doc, names));
        var omitted = doc.ImageCount > 0 && files.Count == 0;
        if (files.Count > 0 && markdown.Length + files.Sum(f => (long)f.Content.Length) > MaxAttachmentBytes)
        {
            omitted = true;
            files = [];
            markdown = Encoding.UTF8.GetBytes(SubmissionMarkdown.Render(doc, images: null));
        }

        var fileName = SubmissionFileService.FileName(recipient.CanSeeAnswers ? "ket-qua" : "bai-lam", doc);
        var lines = Summary(doc, omitted);
        var className = doc.ClassNames is null ? string.Empty : $" (lớp {doc.ClassNames})";
        var link = LinkFor(attempt, doc, submission.Version.EssayGradingMode);
        var linkText = doc.HasEssay && submission.Version.EssayGradingMode == EssayGradingMode.Manual ? "Mở trang chấm tự luận" : "Mở bài làm trên hệ thống";

        return new EmailMessage(
            recipient.Email,
            recipient.FullName,
            $"[SClass] Bài nộp: {doc.StudentName}{(doc.ClassNames is null ? string.Empty : $" ({doc.ClassNames})")} — {doc.ExamName}",
            Html(recipient.FullName, doc, className, lines, fileName, link, linkText),
            Text(recipient.FullName, doc, className, lines, fileName, link, linkText),
            [new EmailAttachment(fileName, "text/markdown", markdown), .. files],
            $"submission-{email.Id:N}@{new Uri(appOptions.Value.PublicOrigin).Host}");
    }

    private static List<string> Summary(SubmissionDocument doc, bool imagesOmitted)
    {
        var lines = new List<string>
        {
            $"Nộp lúc: {SubmissionMarkdown.Time(doc.SubmittedAtLocal)}{(doc.AutoSubmitted ? " (hệ thống tự nộp)" : string.Empty)}",
            $"Đã trả lời: {doc.AnsweredCount}/{doc.Questions.Count} câu",
        };
        if (doc.Key is { } key)
        {
            var parts = new List<string>();
            AddCorrect(parts, doc, key, SubmissionPart.Choice, "Trắc nghiệm");
            var statements = doc.Questions.Where(q => q.Part == SubmissionPart.TrueFalse)
                .Select(q => $"{q.Statements.Where((chosen, i) => chosen == key.Questions[q.Number].CorrectStatements[i]).Count()}/{q.Statements.Count}")
                .ToList();
            if (statements.Count > 0)
            {
                parts.Add($"Đúng/sai: {string.Join(", ", statements)}");
            }

            AddCorrect(parts, doc, key, SubmissionPart.ShortAnswer, "Trả lời ngắn");
            if (parts.Count > 0)
            {
                lines.Add(string.Join(" · ", parts));
            }

            lines.Add($"Điểm phần tự động chấm: {SubmissionMarkdown.Number(key.AutoScore)} / {SubmissionMarkdown.Number(key.AutoMaxScore)}");
        }

        if (doc.HasEssay)
        {
            var perQuestion = doc.Questions.Where(q => q.Part == SubmissionPart.Essay).Select(q => $"câu {q.Number}: {q.ImageCount}");
            lines.Add($"Tự luận: {doc.ImageCount} ảnh ({string.Join(", ", perQuestion)})");
        }

        if (imagesOmitted)
        {
            lines.Add("Ảnh bài làm không đính kèm được trong email này. Xem ảnh trên hệ thống.");
        }

        return lines;
    }

    private static void AddCorrect(List<string> parts, SubmissionDocument doc, SubmissionKey key, SubmissionPart part, string label)
    {
        var questions = doc.Questions.Where(q => q.Part == part).ToList();
        if (questions.Count > 0)
        {
            parts.Add($"{label}: {questions.Count(q => key.Questions[q.Number].IsCorrect)}/{questions.Count} câu đúng");
        }
    }

    /// <summary>
    /// Ảnh theo thứ tự câu, trang. Quá giới hạn (theo dung lượng trong DB) hoặc thiếu file trên đĩa thì không đính kèm ảnh nào,
    /// để người nhận không tưởng nhầm là đã đủ trang.
    /// </summary>
    private async Task<(List<EmailAttachment> Files, Dictionary<int, IReadOnlyList<string>>? Names)> LoadImagesAsync(ExamAttempt attempt, CancellationToken ct)
    {
        var numbers = attempt.Questions.Where(q => q.Answer.ImageCount > 0).ToDictionary(q => q.Answer.Id, q => q.QuestionOrder);
        if (numbers.Count == 0)
        {
            return ([], []);
        }

        var answerIds = numbers.Keys.ToList();
        var rows = (await db.AttemptAnswerImages.AsNoTracking().Where(i => answerIds.Contains(i.AttemptAnswerId)).ToListAsync(ct))
            .OrderBy(i => numbers[i.AttemptAnswerId]).ThenBy(i => i.DisplayOrder).ToList();
        if (rows.Sum(i => (long)i.SizeBytes) > MaxAttachmentBytes)
        {
            return ([], null);
        }

        var files = new List<EmailAttachment>();
        var names = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var group in rows.GroupBy(i => numbers[i.AttemptAnswerId]))
        {
            var list = new List<string>();
            foreach (var image in group)
            {
                await using var stream = images.OpenRead(image.StorageKey);
                if (stream is null)
                {
                    return ([], null);
                }

                using var buffer = new MemoryStream(image.SizeBytes);
                await stream.CopyToAsync(buffer, ct);
                var name = SubmissionMarkdown.ImageFileName(group.Key, image.DisplayOrder, image.ContentType);
                files.Add(new EmailAttachment(name, image.ContentType, buffer.ToArray()));
                list.Add(name);
            }

            names[group.Key] = list;
        }

        return (files, names);
    }

    private string LinkFor(ExamAttempt attempt, SubmissionDocument doc, EssayGradingMode mode)
    {
        var origin = appOptions.Value.PublicOrigin.TrimEnd('/');
        return doc.HasEssay && mode == EssayGradingMode.Manual
            ? $"{origin}/admin/exams/{attempt.ExamId}/results?tab=essays"
            : $"{origin}/admin/attempts/{attempt.Id}";
    }

    private static string Html(
        string teacher, SubmissionDocument doc, string className, List<string> lines, string fileName, string link, string linkText)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        return $"""
            <div style="font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.6;color:#1f2937">
            <p>Thầy/cô {E(teacher)} thân mến,</p>
            <p>Học sinh <b>{E(doc.StudentName)}</b>{E(className)} vừa nộp bài <b>{E(doc.ExamName)}</b>.</p>
            <ul>{string.Concat(lines.Select(l => $"<li>{E(l)}</li>"))}</ul>
            <p>Chi tiết từng câu trong file đính kèm <b>{E(fileName)}</b>.</p>
            <p><a href="{E(link)}">{E(linkText)}</a> (cần đăng nhập)</p>
            </div>
            """;
    }

    private static string Text(
        string teacher, SubmissionDocument doc, string className, List<string> lines, string fileName, string link, string linkText) =>
        $"""
        Thầy/cô {teacher} thân mến,

        Học sinh {doc.StudentName}{className} vừa nộp bài {doc.ExamName}.
        {string.Join('\n', lines.Select(l => $"- {l}"))}

        Chi tiết từng câu trong file đính kèm {fileName}.
        {linkText} (cần đăng nhập): {link}
        """;
}
