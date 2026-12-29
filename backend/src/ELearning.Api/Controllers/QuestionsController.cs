using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Questions;
using ELearning.Domain.Identity;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Danh mục câu hỏi (docs/05-api.md mục 6.3). Không có DELETE (D-16).</summary>
[Route("api/question-categories")]
public sealed class QuestionCategoriesController(ICategoryService categories) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.CategoryView)]
    [ProducesResponseType<ApiResponse<PagedResult<CategoryDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> List([FromQuery] CategoryListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await categories.ListAsync(query, ct), TraceId));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.CategoryView)]
    [ProducesResponseType<ApiResponse<CategoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get(Guid id, CancellationToken ct) => ToResponse(await categories.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<CategoryDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Create(CreateCategoryRequest request, CancellationToken ct) =>
        ToResponse(await categories.CreateAsync(request, ct), StatusCodes.Status201Created);

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<CategoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Update(Guid id, UpdateCategoryRequest request, CancellationToken ct) =>
        ToResponse(await categories.UpdateAsync(id, request, ct));

    [HttpPatch("{id:guid}/status")]
    [HasPermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<CategoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetStatus(Guid id, SetActiveRequest request, CancellationToken ct) =>
        ToResponse(await categories.SetActiveAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.CategoryManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(Guid id, [FromQuery] bool force, CancellationToken ct)
    {
        var result = await categories.DeleteAsync(id, force, ct);
        return result.IsSuccess ? NoContent() : ToResponse(result);
    }
}

/// <summary>Ngân hàng nhỏ: bộ câu của từng file đề đã nhập (D-81, docs/05-api.md mục 6.3). Tạo tự động khi nhập file .md.</summary>
[Route("api/question-sets")]
public sealed class QuestionSetsController(IQuestionSetService questionSets) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<PagedResult<QuestionSetDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> List([FromQuery] QuestionSetListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await questionSets.ListAsync(query, ct), TraceId));
}

/// <summary>Ngân hàng câu hỏi (docs/05-api.md mục 6.3). Không có DELETE (D-16).</summary>
[Route("api/questions")]
public sealed class QuestionsController(
    IQuestionService questions, IQuestionImportService imports, IExamMarkdownImportService markdownImports, IQuestionDuplicateService duplicates,
    IVariantGroupService variantGroups) : ApiControllerBase
{
    private const long MaxImportBytes = 5 * 1024 * 1024;
    private const long MaxDocxBytes = 30 * 1024 * 1024;
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>File mẫu import câu hỏi (kèm hướng dẫn và danh sách mã danh mục).</summary>
    [HttpGet("import/template")]
    [HasPermission(Permissions.QuestionCreate)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ImportTemplate(CancellationToken ct) =>
        File(await imports.CreateTemplateAsync(ct), XlsxContentType, "mau-import-cau-hoi.xlsx");

    /// <summary>
    /// Import câu hỏi từ .xlsx (tối đa 5 MB, 1000 câu). dryRun=true chỉ kiểm tra. Tất cả hoặc không:
    /// có dòng lỗi thì không tạo câu nào, kết quả trả về lỗi theo từng dòng.
    /// </summary>
    [HttpPost("import")]
    [HasPermission(Permissions.QuestionCreate)]
    [RequestSizeLimit(MaxImportBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImportBytes + 64 * 1024)]
    [ProducesResponseType<ApiResponse<QuestionImportResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Import(IFormFile? file, [FromQuery] bool dryRun, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return Failure(Result.Failure(Error.Validation("IMPORT_FILE_REQUIRED", "Vui lòng chọn file Excel.", "file")));
        }

        if (file.Length > MaxImportBytes || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return Failure(Result.Failure(Error.Validation("IMPORT_FILE_INVALID", "Chỉ nhận file .xlsx, tối đa 5 MB.", "file")));
        }

        await using var stream = file.OpenReadStream();
        return ToResponse(await imports.ImportAsync(stream, dryRun, ct));
    }

    /// <summary>
    /// Nhập đề từ file Markdown "elearning-exam/1" (docs/02-nghiep-vu.md mục 1.5). dryRun=true chỉ đọc và kiểm tra,
    /// trả đủ nội dung từng câu để xem trước. Tất cả hoặc không. Ảnh phải đã tải lên (media:&lt;id&gt;) khi nhập thật.
    /// </summary>
    [HttpPost("import-markdown")]
    [HasPermission(Permissions.QuestionCreate)]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [ProducesResponseType<ApiResponse<ExamMarkdownImportResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ImportMarkdown(ExamMarkdownImportRequest request, CancellationToken ct) =>
        ToResponse(await markdownImports.ImportAsync(request, ct));

    /// <summary>
    /// Lấy ảnh (hình vẽ, đồ thị) từ file đề Word gốc, đặt tên theo phần / câu (<c>hinh-p1-c3.png</c>) như prompt
    /// yêu cầu AI ghi trong file .md. Không lưu gì; trình duyệt dùng các ảnh này như ảnh người dùng tự chọn.
    /// <c>withText=true</c>: kèm văn bản cho AI (<c>aiText</c>, như <c>docx-for-ai</c>) để đối chiếu công thức, khỏi
    /// tải file Word lên lần thứ hai.
    /// </summary>
    [HttpPost("import-markdown/docx-images")]
    [HasPermission(Permissions.QuestionCreate)]
    [RequestSizeLimit(MaxDocxBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxDocxBytes + 64 * 1024)]
    [ProducesResponseType<ApiResponse<DocxImageResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> DocxImages(IFormFile? file, [FromQuery] bool withText, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return Failure(Result.Failure(Error.Validation("IMPORT_FILE_REQUIRED", "Vui lòng chọn file Word (.docx).", "file")));
        }

        if (file.Length > MaxDocxBytes || !file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
        {
            return Failure(Result.Failure(Error.Validation("IMPORT_FILE_INVALID", "Chỉ nhận file .docx, tối đa 30 MB.", "file")));
        }

        await using var stream = file.OpenReadStream();
        return ToResponse(await markdownImports.ExtractDocxImagesAsync(stream, file.FileName, withText, ct));
    }

    /// <summary>
    /// Chuyển đề Word thành văn bản cho AI đọc: công thức MathType / Word đổi sang LaTeX, hình đặt tên sẵn như
    /// <c>docx-images</c>. AI không đọc được MathType trong .docx (hay tự bịa), nên giáo viên gửi văn bản này cho AI.
    /// Không lưu gì.
    /// </summary>
    [HttpPost("import-markdown/docx-for-ai")]
    [HasPermission(Permissions.QuestionCreate)]
    [RequestSizeLimit(MaxDocxBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxDocxBytes + 64 * 1024)]
    [ProducesResponseType<ApiResponse<DocxAiTextResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> DocxForAi(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return Failure(Result.Failure(Error.Validation("IMPORT_FILE_REQUIRED", "Vui lòng chọn file Word (.docx).", "file")));
        }

        if (file.Length > MaxDocxBytes || !file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
        {
            return Failure(Result.Failure(Error.Validation("IMPORT_FILE_INVALID", "Chỉ nhận file .docx, tối đa 30 MB.", "file")));
        }

        await using var stream = file.OpenReadStream();
        return ToResponse(await markdownImports.ConvertDocxForAiAsync(stream, file.FileName, ct));
    }

    [HttpGet]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<PagedResult<QuestionListItemDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> List([FromQuery] QuestionListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await questions.ListAsync(query, ct), TraceId));

    [HttpGet("tags")]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<string>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Tags(CancellationToken ct) => Ok(ApiResponse.Ok(await questions.ListTagsAsync(ct), TraceId));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<QuestionDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get(Guid id, CancellationToken ct) => ToResponse(await questions.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.QuestionCreate)]
    [ProducesResponseType<ApiResponse<QuestionDetailDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Create(QuestionInput request, CancellationToken ct) =>
        ToResponse(await questions.CreateAsync(request, ct), StatusCodes.Status201Created);

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType<ApiResponse<QuestionDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Update(Guid id, UpdateQuestionRequest request, CancellationToken ct) =>
        ToResponse(await questions.UpdateAsync(id, request, ct));

    /// <summary>Các câu trong kho giống câu sắp thêm (D-104). Chỉ cảnh báo: API lưu không kiểm tra lại. Không trả nội dung câu.</summary>
    [HttpPost("duplicate-check")]
    [HasPermission(Permissions.QuestionCreate)]
    [ProducesResponseType<ApiResponse<DuplicateCheckResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CheckDuplicates(QuestionInput request, CancellationToken ct) =>
        ToResponse(await duplicates.CheckAsync(request, questionId: null, ct));

    /// <summary>Như <see cref="CheckDuplicates"/> cho câu đang sửa: bỏ qua chính câu đó.</summary>
    [HttpPost("{id:guid}/duplicate-check")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType<ApiResponse<DuplicateCheckResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CheckDuplicatesOf(Guid id, QuestionInput request, CancellationToken ct) =>
        ToResponse(await duplicates.CheckAsync(request, id, ct));

    /// <summary>Đưa hai câu vào một nhóm biến thể (D-105). Hai câu ở hai nhóm khác nhau thì cần <c>merge = true</c>.</summary>
    [HttpPost("variant-groups")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType<ApiResponse<VariantGroupRefDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GroupVariants(GroupVariantsRequest request, CancellationToken ct) =>
        ToResponse(await variantGroups.GroupAsync(request, ct));

    [HttpGet("{id:guid}/variant-group")]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<VariantGroupDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetVariantGroup(Guid id, CancellationToken ct) => ToResponse(await variantGroups.GetAsync(id, ct));

    [HttpDelete("{id:guid}/variant-group")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> LeaveVariantGroup(Guid id, CancellationToken ct)
    {
        var result = await variantGroups.LeaveAsync(id, ct);
        return result.IsSuccess ? NoContent() : ToResponse(result);
    }

    [HttpPatch("{id:guid}/status")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType<ApiResponse<QuestionDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetStatus(Guid id, SetActiveRequest request, CancellationToken ct) =>
        ToResponse(await questions.SetActiveAsync(id, request, ct));

    [HttpPatch("{id:guid}/classification")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType<ApiResponse<QuestionDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetClassification(Guid id, SetQuestionClassificationRequest request, CancellationToken ct) =>
        ToResponse(await questions.SetClassificationAsync(id, request, ct));

    [HttpPost("{id:guid}/clone")]
    [HasPermission(Permissions.QuestionCreate)]
    [ProducesResponseType<ApiResponse<QuestionDetailDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Clone(Guid id, CancellationToken ct) =>
        ToResponse(await questions.CloneAsync(id, ct), StatusCodes.Status201Created);

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(Guid id, [FromQuery] bool force = false, CancellationToken ct = default)
    {
        var result = await questions.DeleteAsync(id, force, ct);
        return result.IsSuccess ? NoContent() : ToResponse(result);
    }
}
