using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Admin;
using ELearning.Domain.Attempts;
using ELearning.Domain.Identity;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>
/// Form multipart ghi điểm kèm ảnh. <c>Score</c>, <c>ExpectedGradedAt</c> để dạng chữ: binding form đọc số theo culture của máy chủ
/// ("1.25" thành 125 trên máy vi-VN).
/// </summary>
/// <remarks><c>Images</c> và <c>Pages</c> cùng thứ tự, cùng số lượng.</remarks>
public sealed class ManualGradeWithImagesForm
{
    public string? Score { get; init; }

    public string? Comment { get; init; }

    public string? ExpectedGradedAt { get; init; }

    public List<IFormFile>? Images { get; init; }

    public List<int>? Pages { get; init; }
}

/// <summary>Admin: lượt thi, kết quả, export, báo cáo, audit log, sửa đáp án (docs/05-api.md mục 6.6, 6.8).</summary>
[Route("api")]
public sealed class AdminController(
    IAdminAttemptService attempts,
    IResultAdminService results,
    IAnswerKeyService answerKeys,
    IReportService reports,
    IDashboardInsightsService insights,
    IManualGradingService manualGrading) : ApiControllerBase
{
    /// <summary>Tổng ảnh đã chữa tối đa 30 MB (kiểm ở service) cộng phần chữ của form; Nginx cho 31 MB.</summary>
    private const long MaxGradedImagesRequestBytes = AttemptAnswerGradedImage.MaxTotalBytes + (64 * 1024);

    // ----- Lượt thi -----

    [HttpGet("admin/exams/{examId:guid}/attempts")]
    [HasPermission(Permissions.AttemptView)]
    [ProducesResponseType<ApiResponse<PagedResult<AdminAttemptListItemDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListAttempts(Guid examId, [FromQuery] AdminAttemptListQuery query, CancellationToken ct) =>
        ToResponse(await attempts.ListAsync(examId, query, ct));

    [HttpGet("admin/attempts/{attemptId:guid}")]
    [HasPermission(Permissions.AttemptView)]
    [ProducesResponseType<ApiResponse<AdminAttemptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetAttempt(Guid attemptId, CancellationToken ct) => ToResponse(await attempts.GetAsync(attemptId, ct));

    [HttpPost("admin/attempts/{attemptId:guid}/extend")]
    [HasPermission(Permissions.AttemptManage)]
    [ProducesResponseType<ApiResponse<AdminAttemptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Extend(Guid attemptId, ExtendAttemptRequest request, CancellationToken ct) =>
        ToResponse(await attempts.ExtendAsync(attemptId, request, ct));

    [HttpPost("admin/attempts/{attemptId:guid}/force-submit")]
    [HasPermission(Permissions.AttemptManage)]
    [ProducesResponseType<ApiResponse<AdminAttemptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ForceSubmit(Guid attemptId, AdminReasonRequest request, CancellationToken ct) =>
        ToResponse(await attempts.ForceSubmitAsync(attemptId, request, ct));

    [HttpPost("admin/attempts/{attemptId:guid}/cancel")]
    [HasPermission(Permissions.AttemptManage)]
    [ProducesResponseType<ApiResponse<AdminAttemptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Cancel(Guid attemptId, AdminReasonRequest request, CancellationToken ct) =>
        ToResponse(await attempts.CancelAsync(attemptId, request, ct));

    // ----- Kết quả -----

    // ----- Chấm tay câu tự luận -----

    [HttpGet("admin/essay-grading")]
    [HasPermission(Permissions.AttemptGrade)]
    [ProducesResponseType<ApiResponse<EssayGradingOverviewDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> EssayGradingOverview([FromQuery] EssayGradingExamQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await manualGrading.OverviewAsync(query, ct), TraceId));

    [HttpGet("admin/essay-grading/pending-count")]
    [HasPermission(Permissions.AttemptGrade)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> EssayGradingPendingCount(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await manualGrading.PendingCountAsync(ct), TraceId));

    /// <summary>Học sinh có bài tự luận ở một đề (D-90).</summary>
    [HttpGet("admin/essay-grading/{examId:guid}/students")]
    [HasPermission(Permissions.AttemptGrade)]
    [ProducesResponseType<ApiResponse<EssayGradingStudentsDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> EssayGradingStudents(Guid examId, [FromQuery] EssayGradingStudentQuery query, CancellationToken ct) =>
        ToResponse(await manualGrading.ListStudentsAsync(examId, query, ct));

    [HttpGet("admin/exams/{examId:guid}/manual-grading")]
    [HasPermission(Permissions.AttemptGrade)]
    [ProducesResponseType<ApiResponse<PagedResult<ManualGradingItemDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ManualGradingQueue(Guid examId, [FromQuery] ManualGradingQuery query, CancellationToken ct) =>
        ToResponse(await manualGrading.ListAsync(examId, query, ct));

    [HttpPost("admin/attempts/{attemptId:guid}/questions/{attemptQuestionId:guid}/manual-grade")]
    [HasPermission(Permissions.AttemptGrade)]
    [ProducesResponseType<ApiResponse<ManualGradeResultDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ManualGrade(Guid attemptId, Guid attemptQuestionId, ManualGradeRequest request, CancellationToken ct) =>
        ToResponse(await manualGrading.GradeAsync(attemptId, attemptQuestionId, request, ct));

    /// <summary>Ghi điểm, nhận xét và ảnh đã chữa của một bài nạp từ file (D-95).</summary>
    [HttpPost("admin/attempts/{attemptId:guid}/questions/{attemptQuestionId:guid}/manual-grade/with-images")]
    [HasPermission(Permissions.AttemptGrade)]
    [RequestSizeLimit(MaxGradedImagesRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxGradedImagesRequestBytes)]
    [ProducesResponseType<ApiResponse<ManualGradeResultDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ManualGradeWithImages(
        Guid attemptId, Guid attemptQuestionId, [FromForm] ManualGradeWithImagesForm form, CancellationToken ct)
    {
        var (files, pages) = (form.Images ?? [], form.Pages ?? []);
        if (files.Count != pages.Count)
        {
            return Failure(Result.Failure(Error.Validation(ErrorCodes.ValidationFailed, "Mỗi ảnh phải có đúng một số trang.", "pages")));
        }

        var images = files.Zip(pages, (file, page) => new GradedImageUpload(page, file.OpenReadStream())).ToList();
        try
        {
            return ToResponse(await manualGrading.GradeWithImagesAsync(
                attemptId, attemptQuestionId, new ManualGradeWithImagesRequest(form.Score, form.Comment, form.ExpectedGradedAt, images), ct));
        }
        finally
        {
            images.ForEach(i => i.Content.Dispose());
        }
    }

    [HttpGet("admin/exams/{examId:guid}/results")]
    [HasPermission(Permissions.ResultView)]
    [ProducesResponseType<ApiResponse<PagedResult<AdminResultRowDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListResults(Guid examId, [FromQuery] AdminResultQuery query, CancellationToken ct) =>
        ToResponse(await results.ListAsync(examId, query, ct));

    [HttpGet("admin/exams/{examId:guid}/results/export")]
    [HasPermission(Permissions.ResultExport)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Export(Guid examId, [FromQuery] bool official, CancellationToken ct)
    {
        var result = await results.ExportAsync(examId, official, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }

    /// <summary>Bảng học sinh × câu của các lượt chính thức, theo từng phiên bản đề (D-76).</summary>
    [HttpGet("admin/exams/{examId:guid}/results/matrix")]
    [HasPermission(Permissions.ResultView)]
    [ProducesResponseType<ApiResponse<ResultMatrixDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ResultMatrix(Guid examId, [FromQuery] ResultMatrixQuery query, CancellationToken ct) =>
        ToResponse(await results.GetMatrixAsync(examId, query, ct));

    // ----- Sửa đáp án / chấm lại (D-11) -----

    [HttpPost("exams/{examId:guid}/versions/{versionId:guid}/questions/{examQuestionId:guid}/answer-key")]
    [HasPermission(Permissions.ExamRegrade)]
    [ProducesResponseType<ApiResponse<RegradeSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CorrectAnswerKey(
        Guid examId, Guid versionId, Guid examQuestionId, CorrectAnswerKeyRequest request, CancellationToken ct) =>
        ToResponse(await answerKeys.CorrectAnswerKeyAsync(examId, versionId, examQuestionId, request, ct));

    [HttpPost("exams/{examId:guid}/versions/{versionId:guid}/questions/{examQuestionId:guid}/void")]
    [HasPermission(Permissions.ExamRegrade)]
    [ProducesResponseType<ApiResponse<RegradeSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> VoidQuestion(
        Guid examId, Guid versionId, Guid examQuestionId, AdminReasonRequest request, CancellationToken ct) =>
        ToResponse(await answerKeys.VoidQuestionAsync(examId, versionId, examQuestionId, request, ct));

    [HttpGet("exams/{examId:guid}/answer-key-corrections")]
    [HasPermission(Permissions.ExamView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AnswerKeyCorrectionDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListCorrections(Guid examId, CancellationToken ct) =>
        ToResponse(await answerKeys.ListCorrectionsAsync(examId, ct));

    // ----- Báo cáo và audit -----

    [HttpGet("admin/dashboard")]
    [HasPermission(Permissions.ReportView)]
    [ProducesResponseType<ApiResponse<DashboardDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Dashboard(CancellationToken ct) => Ok(ApiResponse.Ok(await reports.GetDashboardAsync(ct), TraceId));

    /// <summary>Tổng quan theo tháng: số liệu chung, học sinh cần chú ý, top theo lớp, học viên mới (D-73).</summary>
    [HttpGet("admin/dashboard/insights")]
    [HasPermission(Permissions.ReportView)]
    [ProducesResponseType<ApiResponse<DashboardInsightsDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> DashboardInsights([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct) =>
        ToResponse(await insights.GetAsync(year, month, ct));

    [HttpGet("admin/reports/question-statistics")]
    [HasPermission(Permissions.ReportView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<QuestionStatDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> QuestionStatistics([FromQuery] Guid examId, [FromQuery] Guid? versionId, CancellationToken ct) =>
        ToResponse(await reports.GetQuestionStatisticsAsync(examId, versionId, ct));

    [HttpGet("admin/audit-logs")]
    [HasPermission(Permissions.AuditView)]
    [ProducesResponseType<ApiResponse<PagedResult<AuditLogDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> AuditLogs([FromQuery] AuditLogQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await reports.ListAuditLogsAsync(query, ct), TraceId));
}
