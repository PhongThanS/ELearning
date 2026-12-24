using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Accounting;
using ELearning.Domain.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>
/// Kế toán: học phí theo lớp / học viên và sổ thu – chi (D-72, docs/05-api.md mục 6.8e). Mọi endpoint cần <c>Accounting.Manage</c>
/// và phiên mở khóa bằng mật khẩu cấp 2 (D-85).
/// </summary>
[Route("api/accounting")]
[RequirePayrollUnlock]
public sealed class AccountingController(IAccountingService accounting) : ApiControllerBase
{
    [HttpGet("overview")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<AccountingOverviewDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Overview([FromQuery] int year, [FromQuery] int month, CancellationToken ct) =>
        ToResponse(await accounting.GetOverviewAsync(year, month, ct));

    /// <summary>File Excel của tháng, mỗi tab một sheet (D-76).</summary>
    [HttpGet("export")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Export([FromQuery] int year, [FromQuery] int month, CancellationToken ct)
    {
        var result = await accounting.ExportAsync(year, month, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }

    [HttpGet("students/{studentId:guid}/history")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<TuitionHistoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> History(Guid studentId, [FromQuery] int year, [FromQuery] int month, CancellationToken ct) =>
        ToResponse(await accounting.GetHistoryAsync(studentId, year, month, ct));

    /// <summary>Đổi mức chiết khấu / ghi chú của học viên; trả lại lịch sử đến tháng <c>year/month</c>.</summary>
    [HttpPut("students/{studentId:guid}/profile")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<TuitionHistoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateProfile(
        Guid studentId, [FromQuery] int year, [FromQuery] int month, UpdateTuitionProfileRequest request, CancellationToken ct) =>
        ToResponse(await accounting.UpdateProfileAsync(studentId, year, month, request, ct));

    /// <summary>Sửa tên / SĐT phụ huynh của học viên (D-97); trường không gửi thì giữ nguyên, chuỗi rỗng thì xóa.</summary>
    [HttpPatch("students/{studentId:guid}/parent")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<TuitionParentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateParent(Guid studentId, UpdateTuitionParentRequest request, CancellationToken ct) =>
        ToResponse(await accounting.UpdateParentAsync(studentId, request, ct));

    /// <summary>Ghi nhận thu / chưa thu và học phí sửa tay của tháng <c>year/month</c>; trả lại lịch sử đến tháng <c>viewYear/viewMonth</c>.</summary>
    [HttpPut("students/{studentId:guid}/payments/{year:int}/{month:int}")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<TuitionHistoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdatePayment(
        Guid studentId, int year, int month, [FromQuery] int viewYear, [FromQuery] int viewMonth,
        UpdateTuitionPaymentRequest request, CancellationToken ct) =>
        ToResponse(await accounting.UpdatePaymentAsync(studentId, year, month, request, viewYear, viewMonth, ct));

    [HttpPut("levels")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<TuitionLevelsDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> UpdateLevels(UpdateTuitionLevelsRequest request, CancellationToken ct) =>
        ToResponse(await accounting.UpdateLevelsAsync(request, ct));

    [HttpPost("ledger")]
    [HasPermission(Permissions.AccountingManage)]
    [ProducesResponseType<ApiResponse<LedgerEntryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CreateLedgerEntry(CreateLedgerEntryRequest request, CancellationToken ct) =>
        ToResponse(await accounting.CreateLedgerEntryAsync(request, ct));
}
