using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Classes;
using ELearning.Domain.Identity;
using ELearning.Shared.Paging;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Lớp học và học viên của lớp (D-28, docs/05-api.md). Xóa được khi lớp không còn được gán cho đề thi nào.</summary>
[Route("api/classes")]
public sealed class ClassesController(IClassroomService classrooms, IClassScoreReportService scoreReports) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.ClassView)]
    [ProducesResponseType<ApiResponse<PagedResult<ClassroomDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> List([FromQuery] ClassroomListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await classrooms.ListAsync(query, ct), TraceId));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.ClassView)]
    [ProducesResponseType<ApiResponse<ClassroomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get(Guid id, CancellationToken ct) => ToResponse(await classrooms.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.ClassManage)]
    [ProducesResponseType<ApiResponse<ClassroomDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Create(CreateClassroomRequest request, CancellationToken ct) =>
        ToResponse(await classrooms.CreateAsync(request, ct), StatusCodes.Status201Created);

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.ClassManage)]
    [ProducesResponseType<ApiResponse<ClassroomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Update(Guid id, UpdateClassroomRequest request, CancellationToken ct) =>
        ToResponse(await classrooms.UpdateAsync(id, request, ct));

    [HttpPatch("{id:guid}/status")]
    [HasPermission(Permissions.ClassManage)]
    [ProducesResponseType<ApiResponse<ClassroomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SetStatus(Guid id, SetClassroomStatusRequest request, CancellationToken ct) =>
        ToResponse(await classrooms.SetStatusAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.ClassManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await classrooms.DeleteAsync(id, ct);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    [HttpGet("{id:guid}/students")]
    [HasPermission(Permissions.ClassView)]
    [ProducesResponseType<ApiResponse<PagedResult<ClassroomStudentDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Students(Guid id, [FromQuery] ClassroomStudentQuery query, CancellationToken ct) =>
        ToResponse(await classrooms.ListStudentsAsync(id, query, ct));

    [HttpPost("{id:guid}/students")]
    [HasPermission(Permissions.ClassManage)]
    [ProducesResponseType<ApiResponse<ClassroomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> AddStudents(Guid id, AddClassroomStudentsRequest request, CancellationToken ct) =>
        ToResponse(await classrooms.AddStudentsAsync(id, request, ct));

    [HttpDelete("{id:guid}/students/{userId:guid}")]
    [HasPermission(Permissions.ClassManage)]
    [ProducesResponseType<ApiResponse<ClassroomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> RemoveStudent(Guid id, Guid userId, CancellationToken ct) =>
        ToResponse(await classrooms.RemoveStudentAsync(id, userId, ct));

    [HttpGet("{id:guid}/students/{userId:guid}/progress")]
    [HasPermission(Permissions.ClassView)]
    [ProducesResponseType<ApiResponse<StudentClassProgressDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> StudentProgress(Guid id, Guid userId, CancellationToken ct) =>
        ToResponse(await classrooms.GetStudentProgressAsync(id, userId, ct));

    /// <summary>Báo cáo điểm trung bình tháng của lớp (thang 10), học sinh xếp ĐTB cao → thấp.</summary>
    [HttpGet("{id:guid}/score-report")]
    [HasPermission(Permissions.ClassView)]
    [ProducesResponseType<ApiResponse<ClassScoreReportDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ScoreReport(Guid id, [FromQuery] ClassScoreReportQuery query, CancellationToken ct) =>
        ToResponse(await scoreReports.GetAsync(id, query, ct));

    [HttpGet("{id:guid}/score-report/export")]
    [HasPermission(Permissions.ClassView)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ExportScoreReport(Guid id, [FromQuery] ClassScoreReportQuery query, CancellationToken ct)
    {
        var result = await scoreReports.ExportAsync(id, query, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }
}
