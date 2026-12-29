using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Questions;
using ELearning.Domain.Identity;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Màn "Rà câu trùng" (docs/05-api.md mục 6.3, D-105).</summary>
[Route("api/questions/similar-pairs")]
public sealed class QuestionPairsController(IQuestionPairService pairs) : ApiControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<PagedResult<QuestionPairDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> List([FromQuery] QuestionPairListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await pairs.ListAsync(query, ct), TraceId));

    [HttpGet("status")]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<QuestionPairProgressDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Progress(CancellationToken ct) => Ok(ApiResponse.Ok(await pairs.GetProgressAsync(ct), TraceId));

    [HttpGet("{pairId:guid}")]
    [HasPermission(Permissions.QuestionView)]
    [ProducesResponseType<ApiResponse<QuestionPairDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get(Guid pairId, CancellationToken ct) => ToResponse(await pairs.GetAsync(pairId, ct));

    [HttpPost("{pairId:guid}/deactivate")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Deactivate(Guid pairId, DeactivatePairQuestionRequest request, CancellationToken ct) =>
        NoContentOrError(await pairs.DeactivateAsync(pairId, request, ct));

    [HttpPost("{pairId:guid}/not-duplicate")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Dismiss(Guid pairId, DismissPairRequest request, CancellationToken ct) =>
        NoContentOrError(await pairs.DismissAsync(pairId, request, ct));

    [HttpDelete("{pairId:guid}/not-duplicate")]
    [HasPermission(Permissions.QuestionUpdate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> Reopen(Guid pairId, CancellationToken ct) => NoContentOrError(await pairs.ReopenAsync(pairId, ct));

    private ActionResult NoContentOrError(Result result) => result.IsSuccess ? NoContent() : ToResponse(result);
}
