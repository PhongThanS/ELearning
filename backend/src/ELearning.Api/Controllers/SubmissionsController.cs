using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Submissions;
using ELearning.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ELearning.Api.Controllers;

/// <summary>File bài làm của học sinh và email bài nộp cho giáo viên (D-80, docs/05-api.md mục 6.4 và 6.7, 6.7).</summary>
[Route("api")]
public sealed class SubmissionsController(
    ISubmissionFileService files, ISubmissionEmailService emails, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>File .md câu trả lời của chính học sinh, không có đáp án, đúng / sai hay điểm.</summary>
    [HttpGet("student/results/{attemptId:guid}/submission-file")]
    [Authorize(Policy = Policies.StudentOnly)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult> StudentFile(Guid attemptId, CancellationToken ct)
    {
        var result = await files.GetForStudentAsync(currentUser.RequiredUserId, attemptId, ct);
        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType, result.Value.FileName)
            : Failure(result);
    }

    /// <summary>Gửi lại email bài nộp cho giáo viên chủ nhiệm hiện tại; người đã nhận không nhận lần hai.</summary>
    [HttpPost("admin/attempts/{attemptId:guid}/submission-email/resend")]
    [HasPermission(Permissions.AttemptGrade)]
    [ProducesResponseType<ApiResponse<SubmissionEmailResendDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ResendEmail(Guid attemptId, CancellationToken ct) =>
        ToResponse(await emails.ResendAsync(attemptId, ct));
}
