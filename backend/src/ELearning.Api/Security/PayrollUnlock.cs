using System.Diagnostics;
using ELearning.Api.Common;
using ELearning.Application.Payroll;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ELearning.Api.Security;

/// <summary>
/// Endpoint lương đòi phiên mở khóa bằng mật khẩu cấp 2 (D-67), ngoài quyền <c>Payroll.Manage</c>.
/// Thiếu hoặc hết hạn → 403 <c>PAYROLL_LOCKED</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequirePayrollUnlockAttribute : Attribute, IAsyncActionFilter
{
    public const string HeaderName = "X-Payroll-Unlock";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var locks = http.RequestServices.GetRequiredService<IPayrollLockService>();
        if (!await locks.IsUnlockedAsync(http.Request.Headers[HeaderName], http.RequestAborted))
        {
            var error = new Error(
                ErrorType.Forbidden, ErrorCodes.PayrollLocked, "Hãy nhập mật khẩu cấp 2 để mở trang Chấm công & lương.");
            context.Result = new ObjectResult(ApiResponse.Fail(error, Activity.Current?.Id ?? http.TraceIdentifier))
            {
                StatusCode = StatusCodes.Status403Forbidden,
            };
            return;
        }

        await next();
    }
}
