using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Attendance;
using ELearning.Domain.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>
/// Điểm danh + BTVN theo buổi (D-31, docs/05-api.md). Mọi endpoint cần Attendance.Take; lớp không do mình chủ nhiệm
/// (và không có Attendance.ManageAll) → 404. Ngày dạng yyyy-MM-dd theo lịch nghiệp vụ.
/// </summary>
[Route("api/attendance")]
[HasPermission(Permissions.AttendanceTake)]
public sealed class AttendanceController(IAttendanceService attendance, IHomeworkReportService homeworkReports) : ApiControllerBase
{
    [HttpGet("classes")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AttendanceClassDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Classes([FromQuery] AttendanceClassQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await attendance.ListClassesAsync(query, ct), TraceId));

    [HttpGet("classes/{classId:guid}/sessions/{date}")]
    [ProducesResponseType<ApiResponse<AttendanceSessionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Session(Guid classId, DateOnly date, CancellationToken ct) =>
        ToResponse(await attendance.GetSessionAsync(classId, date, ct));

    [HttpPut("classes/{classId:guid}/sessions/{date}")]
    [ProducesResponseType<ApiResponse<SaveAttendanceResultDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Save(Guid classId, DateOnly date, SaveAttendanceRequest request, CancellationToken ct) =>
        ToResponse(await attendance.SaveSessionAsync(classId, date, request, ct));

    [HttpPost("classes/{classId:guid}/sessions/{date}/reset")]
    [ProducesResponseType<ApiResponse<AttendanceSessionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Reset(Guid classId, DateOnly date, CancellationToken ct) =>
        ToResponse(await attendance.ResetSessionAsync(classId, date, ct));

    [HttpGet("classes/{classId:guid}/sessions/{date}/export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Export(Guid classId, DateOnly date, CancellationToken ct)
    {
        var result = await attendance.ExportAsync(classId, date, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }

    [HttpPut("classes/{classId:guid}/students/{studentId:guid}/contact")]
    [ProducesResponseType<ApiResponse<StudentContactDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateContact(Guid classId, Guid studentId, UpdateStudentContactRequest request, CancellationToken ct) =>
        ToResponse(await attendance.UpdateContactAsync(classId, studentId, request, ct));

    /// <summary>Đánh dấu / bỏ đánh dấu "Cần chú ý" (hiện ở danh sách trang Tổng quan, D-73).</summary>
    [HttpPut("classes/{classId:guid}/students/{studentId:guid}/attention")]
    [ProducesResponseType<ApiResponse<bool>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetAttention(Guid classId, Guid studentId, SetAttentionRequest request, CancellationToken ct) =>
        ToResponse(await attendance.SetAttentionAsync(classId, studentId, request.Flagged, ct));

    [HttpGet("classes/{classId:guid}/students/{studentId:guid}/history")]
    [ProducesResponseType<ApiResponse<AttendanceStudentHistoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> History(Guid classId, Guid studentId, [FromQuery] AttendanceHistoryQuery query, CancellationToken ct) =>
        ToResponse(await attendance.GetStudentHistoryAsync(classId, studentId, query, ct));

    /// <summary>Báo cáo BTVN tháng: điểm BTVN các buổi, ĐTB BTVN, điểm cuối tháng, tổng kết = (ĐTB + cuối tháng) ÷ 2.</summary>
    [HttpGet("classes/{classId:guid}/homework-report")]
    [ProducesResponseType<ApiResponse<HomeworkReportDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> HomeworkReport(Guid classId, [FromQuery] HomeworkReportQuery query, CancellationToken ct) =>
        ToResponse(await homeworkReports.GetAsync(classId, query, ct));

    [HttpPut("classes/{classId:guid}/homework-report/{year:int}/{month:int}/students/{studentId:guid}")]
    [ProducesResponseType<ApiResponse<HomeworkReportDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetMonthlyHomeworkScore(
        Guid classId, int year, int month, Guid studentId, SetMonthlyHomeworkScoreRequest request, CancellationToken ct) =>
        ToResponse(await homeworkReports.SetFinalScoreAsync(classId, year, month, studentId, request, ct));

    /// <summary>Bảng điểm lớp theo tháng: KTĐG + BTVN từng buổi, điểm TB buổi, KT tháng, điểm tháng, hạng (D-74).</summary>
    [HttpGet("classes/{classId:guid}/gradebook")]
    [ProducesResponseType<ApiResponse<ClassGradebookDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Gradebook(Guid classId, [FromQuery] HomeworkReportQuery query, CancellationToken ct) =>
        ToResponse(await homeworkReports.GetGradebookAsync(classId, query, ct));

    [HttpGet("classes/{classId:guid}/homework-report/export")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ExportHomeworkReport(Guid classId, [FromQuery] HomeworkReportQuery query, CancellationToken ct)
    {
        var result = await homeworkReports.ExportAsync(classId, query, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }
}
