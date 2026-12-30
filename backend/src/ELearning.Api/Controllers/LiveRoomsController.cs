using ELearning.Api.Common;
using ELearning.Application.LiveRooms;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Phòng học Zoom của lớp (D-109). Quyền theo từng lớp do <see cref="ILiveRoomService"/> kiểm tra.</summary>
[Route("api/live-rooms")]
public sealed class LiveRoomsController(ILiveRoomService rooms) : ApiControllerBase
{
    /// <summary>Các lớp có phòng Zoom của học viên đang đăng nhập.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<MyLiveRoomDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListMine(CancellationToken ct) => Ok(ApiResponse.Ok(await rooms.ListMineAsync(ct), TraceId));

    [HttpGet("{classroomId:guid}")]
    [ProducesResponseType<ApiResponse<LiveRoomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get(Guid classroomId, CancellationToken ct) => ToResponse(await rooms.GetAsync(classroomId, ct));

    [HttpPut("{classroomId:guid}")]
    [ProducesResponseType<ApiResponse<LiveRoomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Set(Guid classroomId, SetLiveRoomRequest request, CancellationToken ct) =>
        ToResponse(await rooms.SetAsync(classroomId, request, ct));

    [HttpDelete("{classroomId:guid}")]
    [ProducesResponseType<ApiResponse<LiveRoomDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Remove(Guid classroomId, CancellationToken ct) => ToResponse(await rooms.RemoveAsync(classroomId, ct));

    /// <summary>Chữ ký vào phòng cho Zoom Meeting SDK, cấp theo từng lần vào.</summary>
    [HttpPost("{classroomId:guid}/join")]
    [ProducesResponseType<ApiResponse<LiveRoomJoinDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Join(Guid classroomId, CancellationToken ct) => ToResponse(await rooms.JoinAsync(classroomId, ct));
}
