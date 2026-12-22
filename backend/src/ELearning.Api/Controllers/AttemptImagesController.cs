using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.AnswerImages;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Attempts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace ELearning.Api.Controllers;

/// <summary>Ảnh bài làm câu tự luận (D-80, docs/05-api.md mục 6.7).</summary>
[Route("api")]
public sealed class AttemptImagesController(IAnswerImageService images, ICurrentUser currentUser, TimeProvider time) : ApiControllerBase
{
    /// <summary>Giới hạn thân request; kích thước ảnh thật được kiểm tra ở service.</summary>
    private const long MaxRequestBytes = AttemptAnswerImage.MaxBytes + (64 * 1024);

    /// <summary>Thêm một ảnh (JPEG / PNG, tối đa 10 MB, 10 ảnh mỗi câu) khi đang làm bài; trả danh sách ảnh của câu.</summary>
    [HttpPost("student/attempts/{attemptId:guid}/questions/{questionId:guid}/images")]
    [Authorize(Policy = Policies.StudentOnly)]
    [EnableRateLimiting(RateLimitPolicies.AttemptWrite)]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AnswerImageDto>>>(StatusCodes.Status201Created)]
    public async Task<ActionResult> Upload(Guid attemptId, Guid questionId, IFormFile? file, CancellationToken ct)
    {
        await using var stream = file?.OpenReadStream() ?? Stream.Null;
        return ToResponse(
            await images.UploadAsync(currentUser.RequiredUserId, attemptId, questionId, stream, ct), StatusCodes.Status201Created);
    }

    [HttpDelete("student/attempts/{attemptId:guid}/questions/{questionId:guid}/images/{imageId:guid}")]
    [Authorize(Policy = Policies.StudentOnly)]
    [EnableRateLimiting(RateLimitPolicies.AttemptWrite)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AnswerImageDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Delete(Guid attemptId, Guid questionId, Guid imageId, CancellationToken ct) =>
        ToResponse(await images.DeleteAsync(currentUser.RequiredUserId, attemptId, questionId, imageId, ct));

    /// <summary>Sắp lại thứ tự trang; <c>imageIds</c> phải gồm đúng và đủ ảnh của câu.</summary>
    [HttpPut("student/attempts/{attemptId:guid}/questions/{questionId:guid}/images/order")]
    [Authorize(Policy = Policies.StudentOnly)]
    [EnableRateLimiting(RateLimitPolicies.AttemptWrite)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<AnswerImageDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Reorder(Guid attemptId, Guid questionId, ReorderAnswerImagesRequest request, CancellationToken ct) =>
        ToResponse(await images.ReorderAsync(currentUser.RequiredUserId, attemptId, questionId, request, ct));

    /// <summary>
    /// Ảnh theo URL đã ký; chữ ký là quyền xem vì thẻ &lt;img&gt; không gửi được access token (như <c>/api/media</c>). Không rate
    /// limit theo IP: cả phòng thi sau một IP NAT cùng tải ảnh.
    /// </summary>
    [HttpGet("attempt-images/{id:guid}")]
    [AllowAnonymous]
    [DisableRateLimiting]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Get(Guid id, [FromQuery] long exp, [FromQuery] string? sig, CancellationToken ct)
    {
        var result = await images.OpenAsync(id, exp, sig, ct);
        if (result.IsFailure)
        {
            return Failure(result);
        }

        var maxAge = Math.Max(0, exp - time.GetUtcNow().ToUnixTimeSeconds());
        Response.Headers.CacheControl = $"private, max-age={maxAge}, immutable";
        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        // URL có chữ ký: không để lọt sang trang khác qua Referer
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return File(result.Value.Content, result.Value.ContentType);
    }
}
