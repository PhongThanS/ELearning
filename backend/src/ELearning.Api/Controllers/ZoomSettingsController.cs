using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.LiveRooms;
using ELearning.Domain.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>Kết nối ứng dụng Zoom (D-110). Dùng quyền Role.Manage vì đây là bí mật của cả hệ thống. Không bao giờ trả Client Secret.</summary>
[Route("api/admin/zoom-setting")]
[HasPermission(Permissions.RoleManage)]
public sealed class ZoomSettingsController(IZoomSettingService zoom) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<ZoomSettingDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Get(CancellationToken ct) => Ok(ApiResponse.Ok(await zoom.GetAsync(ct), TraceId));

    [HttpPut]
    [ProducesResponseType<ApiResponse<ZoomSettingDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Set(SetZoomSettingRequest request, CancellationToken ct) => ToResponse(await zoom.SetAsync(request, ct));

    [HttpDelete]
    [ProducesResponseType<ApiResponse<ZoomSettingDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Remove(CancellationToken ct) => Ok(ApiResponse.Ok(await zoom.RemoveAsync(ct), TraceId));

    /// <summary>Hỏi Zoom xem hai mã đang dùng có đúng không.</summary>
    [HttpPost("check")]
    [ProducesResponseType<ApiResponse<ZoomCheckDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Check(CancellationToken ct) => ToResponse(await zoom.CheckAsync(ct));
}
