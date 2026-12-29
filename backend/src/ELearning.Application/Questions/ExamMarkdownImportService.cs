using System.Globalization;
using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Application.Media;
using ELearning.Domain.Common;
using ELearning.Domain.Questions;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Questions;

/// <summary>
/// Nhập đề từ file "elearning-exam/1". Ảnh trong file phải được thay bằng <c>media:&lt;id&gt;</c> trước khi nhập thật.
/// Chuyên đề (<see cref="CategoryId"/>) không bắt buộc (D-53): không chọn thì câu hỏi nhập không có chuyên đề (mục "Chưa phân loại"), kể cả khi tạo đề thi
/// (<see cref="ForExam"/>: đề thi nháp). Phân loại chuyên đề / độ khó làm sau trong ngân hàng câu hỏi.
/// </summary>
/// <param name="CategoryId">Chuyên đề cho cả file ("Import chuyên đề"). Có giá trị thì bỏ qua <paramref name="QuestionCategoryIds"/>.</param>
/// <param name="QuestionCategoryIds">
/// "Import đề thi" (giữa kỳ, cuối kỳ…, D-56): chuyên đề của từng câu theo thứ tự trong file; null ở vị trí nào thì câu đó
/// vào mục "Chưa phân loại". Danh sách phải đủ số câu của file.
/// </param>
/// <param name="FileName">Tên file người dùng chọn, để đặt tên ngân hàng nhỏ (D-81).</param>
/// <param name="PendingImageHashes">
/// SHA-256 (hex) của từng ảnh chờ tải theo tên <c>pending-…</c>, để bản kiểm tra so hình với ảnh đã có trong kho (D-104).
/// Không gửi thì các câu có ảnh chờ được báo "chưa so được hình".
/// </param>
public sealed record ExamMarkdownImportRequest(
    string? Markdown, Guid? CategoryId, bool DryRun, bool ForExam = false, IReadOnlyList<Guid?>? QuestionCategoryIds = null,
    string? FileName = null, IReadOnlyDictionary<string, string>? PendingImageHashes = null);

/// <summary>
/// <c>Score</c>: điểm <c>@score</c> của câu trong đề, null = file không ghi (D-82). <c>Duplicates</c>: tối đa 5 câu giống trong kho
/// hoặc đứng trước trong file, <c>DuplicateTotal</c>: tổng số câu giống; chỉ có ở bản kiểm tra (D-104).
/// </summary>
public sealed record ExamMarkdownQuestionResult(
    int Index,
    int Line,
    string Label,
    string? Part,
    Guid? QuestionId,
    string? Code,
    QuestionInput? Question,
    IReadOnlyList<MarkdownImportIssue> Issues,
    string? TopicCode,
    decimal? Score,
    IReadOnlyList<QuestionMatch> Duplicates,
    int DuplicateTotal);

/// <summary>
/// <c>TotalScore</c>: tổng điểm các câu có ghi <c>@score</c>. <c>QuestionSetId</c>: ngân hàng nhỏ vừa tạo, chỉ có khi đã nhập (D-81).
/// <c>DuplicateCheckReady</c>, <c>DuplicateCount</c> (số câu trùng hoàn toàn, chỉ khác đáp án hoặc chỉ khác hoa thường) chỉ có ở bản kiểm tra (D-104).
/// </summary>
public sealed record ExamMarkdownImportResult(
    bool DryRun,
    bool Imported,
    ExamMarkdownHeader Exam,
    Guid? CategoryId,
    int TotalQuestions,
    int ValidQuestions,
    decimal TotalScore,
    IReadOnlyList<ExamMarkdownQuestionResult> Questions,
    IReadOnlyList<MarkdownImportIssue> FileIssues,
    IReadOnlyList<string> MissingImages,
    Guid? QuestionSetId = null,
    bool? DuplicateCheckReady = null,
    int DuplicateCount = 0);

public interface IExamMarkdownImportService
{
    Task<Result<ExamMarkdownImportResult>> ImportAsync(ExamMarkdownImportRequest request, CancellationToken ct);

    /// <summary>
    /// Lấy ảnh từ file đề Word gốc, đặt tên theo phần / câu để ghép với file .md. <paramref name="withAiText"/>: kèm
    /// văn bản cho AI trong cùng kết quả (một lần tải file lên thay vì hai). Không lưu gì.
    /// </summary>
    Task<Result<DocxImageResult>> ExtractDocxImagesAsync(Stream docx, string fileName, bool withAiText, CancellationToken ct);

    /// <summary>Chuyển đề Word (kể cả công thức MathType) thành văn bản cho AI đọc. Không lưu gì.</summary>
    Task<Result<DocxAiTextResult>> ConvertDocxForAiAsync(Stream docx, string fileName, CancellationToken ct);
}

/// <summary>
/// Nhập câu hỏi từ file đề Markdown (docs/02-nghiep-vu.md mục 1.5, D-29). Giống import Excel: mỗi câu đi qua đúng
/// validator và domain của chức năng tạo câu hỏi; tất cả hoặc không. Bản kiểm tra (dryRun) trả đủ nội dung từng câu
/// để xem trước. Mỗi lần nhập thật tạo một ngân hàng nhỏ gồm đúng các câu của file (D-81); ảnh còn là tên file (chưa đính kèm) hoặc ảnh chờ tải (<c>media:pending-…</c>) chỉ được phép khi kiểm tra.
/// </summary>
internal sealed class ExamMarkdownImportService(
    IAppDbContext db,
    ICodeGenerator codeGenerator,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    IMediaService media,
    IOptions<MediaOptions> mediaOptions,
    IOptions<AppOptions> appOptions,
    IQuestionDuplicateService duplicates,
    IValidator<QuestionInput> validator) : IExamMarkdownImportService
{
    private const string PendingPrefix = "media:pending-";

    public async Task<Result<DocxImageResult>> ExtractDocxImagesAsync(Stream docx, string fileName, bool withAiText, CancellationToken ct)
    {
        // ZipArchive cần đọc ngẫu nhiên; file đã được giới hạn kích thước ở controller
        using var buffer = new MemoryStream();
        await docx.CopyToAsync(buffer, ct);
        buffer.Position = 0;
        var result = DocxImageExtractor.Extract(buffer, mediaOptions.Value.MaxBytes);
        if (result is null)
        {
            return Error.Validation("IMPORT_FILE_INVALID", "File không phải file Word .docx hợp lệ (file .doc cũ: mở bằng Word và lưu lại thành .docx).", "file");
        }

        if (!withAiText)
        {
            return result;
        }

        buffer.Position = 0;
        return result with { AiText = DocxImageExtractor.ExtractForAi(buffer, Path.GetFileName(fileName), mediaOptions.Value.MaxBytes)?.Text };
    }

    public async Task<Result<DocxAiTextResult>> ConvertDocxForAiAsync(Stream docx, string fileName, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await docx.CopyToAsync(buffer, ct);
        buffer.Position = 0;
        var result = DocxImageExtractor.ExtractForAi(buffer, Path.GetFileName(fileName), mediaOptions.Value.MaxBytes);
        return result is null
            ? Error.Validation("IMPORT_FILE_INVALID", "File không phải file Word .docx hợp lệ (file .doc cũ: mở bằng Word và lưu lại thành .docx).", "file")
            : result;
    }

    public async Task<Result<ExamMarkdownImportResult>> ImportAsync(ExamMarkdownImportRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Markdown))
        {
            return Error.Validation("IMPORT_FILE_REQUIRED", "Vui lòng chọn file đề (.md).", "markdown");
        }

        if (request.Markdown.Length > ExamMarkdownParser.MaxLength)
        {
            return Error.Validation("IMPORT_FILE_INVALID", "File đề quá lớn (tối đa khoảng 2 MB văn bản).", "markdown");
        }

        var doc = ExamMarkdownParser.Parse(request.Markdown);
        var fileIssues = doc.FileIssues.ToList();
        var perQuestion = request.CategoryId is null && request.QuestionCategoryIds is not null;
        // @category trong file chỉ dùng cho bản xem trước; nhập thật không chọn chuyên đề thì vào mục Chưa phân loại (D-53)
        var fileCategory = request.DryRun ? doc.Header.CategoryCode : null;
        var categoryId = perQuestion ? null : await ResolveCategoryAsync(request.CategoryId, fileCategory, fileIssues, ct);
        var questionCategories = perQuestion
            ? await ResolveQuestionCategoriesAsync(request.QuestionCategoryIds!, doc.Questions.Count, fileIssues, ct)
            : null;
        var missingImages = new List<string>();

        for (var i = 0; i < doc.Questions.Count; i++)
        {
            var q = doc.Questions[i];
            if (q.Input is null)
            {
                continue;
            }

            // Mã câu hỏi luôn sinh theo chuyên đề lúc nhập (mã chuyên đề-mức độ-số thứ tự): bỏ @code của từng câu trong file
            q.Input = q.Input with { CategoryId = questionCategories is null ? categoryId : questionCategories[i], Code = null };
            CheckImages(q, request.DryRun, missingImages);
        }

        foreach (var q in doc.Questions.Where(q => q.Input is not null && q.Issues.Count == 0))
        {
            await ValidateAsync(q, ct);
        }

        var valid = doc.Questions.Count(q => q.Input is not null && q.Issues.Count == 0);
        var ok = fileIssues.Count == 0 && valid == doc.Questions.Count && missingImages.Count == 0;
        if (request.DryRun || !ok)
        {
            return BuildResult(
                request.DryRun, imported: false, doc, categoryId, valid, fileIssues, missingImages, created: null,
                request.DryRun ? await CheckDuplicatesAsync(doc, request.PendingImageHashes, ct) : null);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var created = await db.InTransactionAsync(
            async () =>
            {
                var inputs = doc.Questions.Select(q => q.Input!).ToList();
                var codes = await QuestionCodesAsync(inputs, ct);
                var questions = new List<Question>();
                var set = new QuestionSet(doc.Header.Title, request.FileName, DefaultSetName(now), currentUser.RequiredUserId, now);
                db.QuestionSets.Add(set);
                for (var i = 0; i < inputs.Count; i++)
                {
                    var question = Question.Create(codes[i], QuestionService.ToData(inputs[i]), currentUser.RequiredUserId, now);
                    question.AssignToSet(set.Id);
                    db.Questions.Add(question);
                    questions.Add(question);
                }

                audit.Write(
                    AuditActions.QuestionsImported,
                    nameof(Question),
                    newValue: new { Source = "MARKDOWN", doc.Header.Title, QuestionSetId = set.Id, Count = questions.Count, Codes = questions.Select(q => q.Code).ToList() });
                await db.SaveChangesAsync(ct);
                return questions;
            },
            ct);

        return BuildResult(dryRun: false, imported: true, doc, categoryId, valid, fileIssues, missingImages, created, duplicateReport: null);
    }

    /// <summary>Cảnh báo câu trùng (D-104). Câu còn lỗi thì chưa so; kết quả không ảnh hưởng tới việc nhập được hay không.</summary>
    private Task<FileDuplicateReport> CheckDuplicatesAsync(
        ExamMarkdownDocument doc, IReadOnlyDictionary<string, string>? pendingImageHashes, CancellationToken ct)
    {
        var candidates = doc.Questions
            .Select((q, i) => (Question: q, Index: i + 1))
            .Where(x => x.Question.Input is not null && x.Question.Issues.Count == 0)
            .Select(x => new DuplicateCandidate(x.Index, x.Question.Input!))
            .ToList();
        return duplicates.CheckFileAsync(candidates, pendingImageHashes, ct);
    }

    /// <summary>Tên ngân hàng nhỏ khi file không có tiêu đề và client không gửi tên file (giờ Việt Nam).</summary>
    private string DefaultSetName(DateTime utcNow)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcNow, TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone));
        return $"File nhập {local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}";
    }

    private static ExamMarkdownImportResult BuildResult(
        bool dryRun,
        bool imported,
        ExamMarkdownDocument doc,
        Guid? categoryId,
        int valid,
        List<MarkdownImportIssue> fileIssues,
        List<string> missingImages,
        List<Question>? created,
        FileDuplicateReport? duplicateReport)
    {
        var questions = doc.Questions.Select((q, i) =>
        {
            var matches = duplicateReport?.For(i + 1) ?? DuplicateMatches.None;
            return new ExamMarkdownQuestionResult(
                i + 1,
                q.Line,
                q.Label,
                q.Part,
                created?[i].Id,
                created?[i].Code ?? q.Input?.Code,
                q.Input,
                q.Issues,
                q.TopicCode,
                q.Score,
                matches.Items,
                matches.Total);
        }).ToList();
        var totalScore = doc.Questions.Sum(q => q.Score ?? 0m);
        return new ExamMarkdownImportResult(
            dryRun, imported, doc.Header, categoryId, doc.Questions.Count, valid, totalScore, questions, fileIssues,
            missingImages.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), created?[0].QuestionSetId,
            duplicateReport?.Ready, duplicateReport?.DuplicateCount ?? 0);
    }

    /// <summary>Danh mục chọn trên giao diện được ưu tiên; nếu không chọn thì dùng @category trong file (chỉ bản xem trước, D-53).</summary>
    private async Task<Guid?> ResolveCategoryAsync(Guid? requested, string? code, List<MarkdownImportIssue> issues, CancellationToken ct)
    {
        if (requested is { } id)
        {
            if (await db.QuestionCategories.AnyAsync(c => c.Id == id && c.IsActive, ct))
            {
                if (await db.CategoryHasChildrenAsync(id, ct))
                {
                    issues.Add(new(null, "categoryId", "CATEGORY_HAS_CHILDREN", CategoryFamily.HasChildrenMessage));
                    return null;
                }

                return id;
            }

            issues.Add(new(null, "categoryId", "CATEGORY_NOT_FOUND", "Danh mục đã chọn không tồn tại hoặc đã tắt."));
            return null;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var trimmed = code.Trim();
        var found = await db.QuestionCategories.AsNoTracking()
            .Where(c => c.Code == trimmed && c.IsActive)
            .Select(c => (Guid?)c.Id)
            .SingleOrDefaultAsync(ct);
        if (found is null)
        {
            issues.Add(new(null, "category", "CATEGORY_NOT_FOUND", $"Không có danh mục đang hoạt động với mã \"{trimmed}\" (@category). Chọn danh mục khi nhập hoặc sửa mã."));
        }
        else if (await db.CategoryHasChildrenAsync(found.Value, ct))
        {
            issues.Add(new(null, "category", "CATEGORY_HAS_CHILDREN", CategoryFamily.HasChildrenMessage));
            return null;
        }

        return found;
    }

    /// <summary>
    /// Ảnh phải là <c>media:&lt;id&gt;</c> khi nhập thật. Khi kiểm tra, cho phép ảnh chờ tải (<c>media:pending-…</c>);
    /// tên file chưa đính kèm được liệt kê để người dùng chọn ảnh; ảnh ngoài (http) không hiển thị được nên là lỗi.
    /// </summary>
    private static void CheckImages(ExamMarkdownQuestion q, bool dryRun, List<string> missing)
    {
        foreach (var text in QuestionService.MediaTexts(q.Input!))
        {
            foreach (var (_, target) in ExamMarkdownParser.ImageRefs(text))
            {
                if (target.StartsWith(PendingPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    if (!dryRun)
                    {
                        q.Issues.Add(new(q.Line, "content", "IMAGE_NOT_UPLOADED", $"Câu {q.Label}: ảnh chưa được tải lên."));
                    }
                }
                else if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    q.Issues.Add(new(q.Line, "content", "IMAGE_EXTERNAL",
                        $"Câu {q.Label}: không dùng ảnh từ trang ngoài ({target}). Tải ảnh về máy rồi đính kèm khi nhập."));
                }
                else if (!target.StartsWith("media:", StringComparison.OrdinalIgnoreCase))
                {
                    missing.Add(target);
                }
            }
        }
    }

    /// <summary>
    /// Câu có chuyên đề: mã theo chuyên đề của câu ("12.HS-01-000001"), đếm tiếp trong từng chuyên đề. Câu chưa phân loại:
    /// mã tự sinh thường ("Q000123") vì không có mã chuyên đề làm đầu mã.
    /// </summary>
    private async Task<IReadOnlyList<string>> QuestionCodesAsync(List<QuestionInput> inputs, CancellationToken ct)
    {
        var codes = new string[inputs.Count];
        foreach (var group in inputs.Select((input, index) => (input, index)).GroupBy(x => x.input.CategoryId))
        {
            var items = group.ToList();
            if (group.Key is { } id)
            {
                var categoryCode = await db.QuestionCategories.Where(c => c.Id == id).Select(c => c.Code).SingleAsync(ct);
                var generated = await codeGenerator.NextCategoryQuestionCodesAsync(categoryCode, items.Select(x => x.input.Difficulty).ToList(), ct);
                for (var k = 0; k < items.Count; k++)
                {
                    codes[items[k].index] = generated[k];
                }

                continue;
            }

            foreach (var (_, index) in items)
            {
                codes[index] = await codeGenerator.NextQuestionCodeAsync(ct);
            }
        }

        return codes;
    }

    /// <summary>
    /// Chuyên đề của từng câu ("Import đề thi"): đủ số câu, mỗi chuyên đề phải đang hoạt động và không có chuyên đề con
    /// (D-32). Lỗi ghi vào lỗi của file (kèm số câu) để giao diện báo; vị trí lỗi coi như chưa phân loại.
    /// </summary>
    private async Task<IReadOnlyList<Guid?>> ResolveQuestionCategoriesAsync(
        IReadOnlyList<Guid?> requested, int questionCount, List<MarkdownImportIssue> issues, CancellationToken ct)
    {
        if (requested.Count != questionCount)
        {
            issues.Add(new(null, "questionCategoryIds", "QUESTION_CATEGORIES_MISMATCH",
                $"Danh sách chuyên đề có {requested.Count} câu nhưng file có {questionCount} câu. Tải lại trang rồi chọn lại."));
            return Enumerable.Repeat<Guid?>(null, questionCount).ToList();
        }

        var ids = requested.OfType<Guid>().Distinct().ToList();
        var active = await db.QuestionCategories.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.IsActive)
            .Select(c => c.Id)
            .ToListAsync(ct);
        var withChildren = new HashSet<Guid>();
        foreach (var id in active)
        {
            if (await db.CategoryHasChildrenAsync(id, ct))
            {
                withChildren.Add(id);
            }
        }

        var result = new List<Guid?>(questionCount);
        for (var i = 0; i < requested.Count; i++)
        {
            if (requested[i] is not { } id)
            {
                result.Add(null);
            }
            else if (!active.Contains(id))
            {
                issues.Add(new(null, "questionCategoryIds", "CATEGORY_NOT_FOUND", $"Câu thứ {i + 1}: chuyên đề đã chọn không tồn tại hoặc đã tắt."));
                result.Add(null);
            }
            else if (withChildren.Contains(id))
            {
                issues.Add(new(null, "questionCategoryIds", "CATEGORY_HAS_CHILDREN", $"Câu thứ {i + 1}: {CategoryFamily.HasChildrenMessage}"));
                result.Add(null);
            }
            else
            {
                result.Add(id);
            }
        }

        return result;
    }

    private async Task ValidateAsync(ExamMarkdownQuestion q, CancellationToken ct)
    {
        foreach (var error in await validator.ValidateToErrorsAsync(q.Input!, ct))
        {
            q.Issues.Add(new(q.Line, error.Field, error.Code, $"Câu {q.Label}: {error.Message}"));
        }

        foreach (var error in await media.ValidateReferencesAsync(QuestionService.MediaTexts(q.Input!), "content", ct))
        {
            q.Issues.Add(new(q.Line, error.Field, error.Code, $"Câu {q.Label}: {error.Message}"));
        }

        if (q.Issues.Count > 0)
        {
            return;
        }

        // Lớp bảo vệ cuối: domain tự kiểm tra bất biến
        try
        {
            Question.Create("IMPORT-CHECK", QuestionService.ToData(q.Input!), Guid.Empty, DateTime.UnixEpoch);
        }
        catch (DomainException ex)
        {
            q.Issues.Add(new(q.Line, null, ex.Code, $"Câu {q.Label}: {ex.Message}"));
        }
    }
}
