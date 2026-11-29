using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.PracticeRoom;
using ELearning.Domain.Identity;
using ELearning.Shared.Paging;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Quản lý Phòng luyện: các mục và đề trong từng mục (D-49, docs/05-api.md mục 6.4a).</summary>
[Route("api/practice-room/sections")]
[HasPermission(Permissions.PracticeRoomManage)]
public sealed class PracticeRoomController(IPracticeRoomService practiceRoom) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<PracticeSectionDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> List(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await practiceRoom.ListSectionsAsync(ct), TraceId));

    [HttpPost]
    [ProducesResponseType<ApiResponse<PracticeSectionDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Create(CreatePracticeSectionRequest request, CancellationToken ct) =>
        ToResponse(await practiceRoom.CreateAsync(request, ct), StatusCodes.Status201Created);

    [HttpPut("order")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<PracticeSectionDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Reorder(ReorderPracticeSectionsRequest request, CancellationToken ct) =>
        ToResponse(await practiceRoom.ReorderSectionsAsync(request, ct));

    [HttpPut("{sectionId:guid}")]
    [ProducesResponseType<ApiResponse<PracticeSectionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Update(Guid sectionId, UpdatePracticeSectionRequest request, CancellationToken ct) =>
        ToResponse(await practiceRoom.UpdateAsync(sectionId, request, ct));

    [HttpDelete("{sectionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Delete(Guid sectionId, CancellationToken ct)
    {
        var result = await practiceRoom.DeleteAsync(sectionId, ct);
        return result.IsSuccess ? NoContent() : ToResponse(result);
    }

    [HttpGet("{sectionId:guid}/exams")]
    [ProducesResponseType<ApiResponse<PagedResult<PracticeRoomExamDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListExams(
        Guid sectionId, [FromQuery] PracticeSectionExamQuery query, CancellationToken ct) =>
        ToResponse(await practiceRoom.ListExamsAsync(sectionId, query, ct));

    [HttpGet("{sectionId:guid}/candidates")]
    [ProducesResponseType<ApiResponse<PagedResult<PracticeRoomExamDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListCandidates(
        Guid sectionId, [FromQuery] PracticeRoomCandidateQuery query, CancellationToken ct) =>
        ToResponse(await practiceRoom.ListCandidatesAsync(sectionId, query, ct));

    [HttpPost("{sectionId:guid}/exams")]
    [ProducesResponseType<ApiResponse<PracticeSectionChangeDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> AddExams(Guid sectionId, PracticeSectionExamIdsRequest request, CancellationToken ct) =>
        ToResponse(await practiceRoom.AddExamsAsync(sectionId, request, ct));

    [HttpPost("{sectionId:guid}/exams/remove")]
    [ProducesResponseType<ApiResponse<PracticeSectionChangeDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> RemoveExams(Guid sectionId, PracticeSectionExamIdsRequest request, CancellationToken ct) =>
        ToResponse(await practiceRoom.RemoveExamsAsync(sectionId, request, ct));

    [HttpPut("{sectionId:guid}/exams/{examId:guid}/position")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> MoveExam(
        Guid sectionId, Guid examId, MovePracticeSectionExamRequest request, CancellationToken ct)
    {
        var result = await practiceRoom.MoveExamAsync(sectionId, examId, request, ct);
        return result.IsSuccess ? NoContent() : ToResponse(result);
    }
}
