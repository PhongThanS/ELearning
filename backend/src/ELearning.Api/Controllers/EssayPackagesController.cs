using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.EssayPackages;
using ELearning.Domain.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Tải bài tự luận về để chữa bên ngoài và xem trước kết quả nạp lại (D-95, docs/05-api.md mục 6.4).</summary>
[Route("api/admin/essay-grading/{examId:guid}")]
[HasPermission(Permissions.AttemptGrade)]
public sealed class EssayPackagesController(IEssayPackageService packages, IEssayImportService imports) : ApiControllerBase
{
    /// <summary>1 MB nội dung .md cộng phần mã hóa JSON và danh sách tên ảnh.</summary>
    private const int MaxPreviewBytes = 4 * 1024 * 1024;

    [HttpGet("package/summary")]
    [ProducesResponseType<ApiResponse<EssayPackageSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Summary(Guid examId, [FromQuery] EssayPackageQuery query, CancellationToken ct) =>
        ToResponse(await packages.SummaryAsync(examId, query, ct));

    [HttpGet("package")]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Download(Guid examId, [FromQuery] EssayPackageQuery query, CancellationToken ct)
    {
        var result = await packages.CreateAsync(examId, query, ct);
        return result.IsSuccess
            ? File(result.Value.Content, "application/zip", result.Value.FileName)
            : Failure(result);
    }

    /// <summary>Đọc file điểm đã điền; không ghi dữ liệu.</summary>
    [HttpPost("import/preview")]
    [RequestSizeLimit(MaxPreviewBytes)]
    [ProducesResponseType<ApiResponse<EssayImportPreviewDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Preview(Guid examId, EssayImportPreviewRequest request, CancellationToken ct) =>
        ToResponse(await imports.PreviewAsync(examId, request, ct));
}
