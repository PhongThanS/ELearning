using ELearning.Api.Common;
using ELearning.Api.Security;
using ELearning.Application.Attempts;
using ELearning.Application.Attendance;
using ELearning.Application.Classes;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Questions;
using ELearning.Application.Students;
using ELearning.Application.Videos;
using ELearning.Shared.Paging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ELearning.Api.Controllers;

/// <summary>
/// API của học viên (docs/05-api.md mục 6.7). Chỉ thấy đề được phép; tài nguyên của người khác → 404.
/// DTO không bao giờ chứa đáp án khi lượt thi đang làm.
/// </summary>
[Route("api/student")]
[Authorize(Policy = Policies.StudentOnly)]
public sealed class StudentController(
    IAttemptService attempts,
    IClassroomService classrooms,
    ICategoryService categories,
    IVideoService videos,
    IVideoPracticeService videoPractice,
    IPersonalPracticeService personalPractice,
    IAttendanceService attendance,
    IQuestionReportService questionReports,
    IStudentInsightsService insights,
    ICurrentUser currentUser) : ApiControllerBase
{
    private Guid UserId => currentUser.RequiredUserId;

    /// <summary>Danh mục chuyên đề đang hoạt động (cho học sinh lọc video/đề thi).</summary>
    [HttpGet("categories")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<CategoryDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Categories(CancellationToken ct) =>
        Ok(ApiResponse.Ok((await categories.ListAsync(new CategoryListQuery { IsActive = true, PageSize = 100 }, ct)).Items, TraceId));

    /// <summary>Các lớp đang hoạt động mà học viên thuộc về (D-28).</summary>
    [HttpGet("classes")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<MyClassroomDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> MyClasses(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await classrooms.ListMineAsync(UserId, ct), TraceId));

    /// <summary>Điểm danh + điểm BTVN theo tháng của chính học viên trong một lớp mình học; lớp khác → 404.</summary>
    [HttpGet("attendance/classes/{classId:guid}/history")]
    [ProducesResponseType<ApiResponse<AttendanceStudentHistoryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> MyAttendance(Guid classId, [FromQuery] AttendanceHistoryQuery query, CancellationToken ct) =>
        ToResponse(await attendance.GetMyHistoryAsync(classId, query, ct));

    /// <summary>Thẻ Điểm tháng ở trang Thông tin: điểm tháng, hạng, KT tháng, ĐTB ĐGĐG / BTVN của mình và top 3 lớp (D-75).</summary>
    [HttpGet("classes/{classId:guid}/month-summary")]
    [ProducesResponseType<ApiResponse<StudentMonthSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> MonthSummary(Guid classId, [FromQuery] StudentMonthQuery query, CancellationToken ct) =>
        ToResponse(await insights.GetMonthSummaryAsync(classId, query, ct));

    /// <summary>Bảng xếp hạng tháng của Phòng luyện trong các bạn cùng lớp: số đề đã làm, điểm TB (D-75).</summary>
    [HttpGet("leaderboard")]
    [ProducesResponseType<ApiResponse<StudentLeaderboardDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Leaderboard([FromQuery] StudentMonthQuery query, CancellationToken ct) =>
        ToResponse(await insights.GetLeaderboardAsync(query, ct));

    [HttpGet("exams")]
    [ProducesResponseType<ApiResponse<PagedResult<StudentExamListItemDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListExams([FromQuery] StudentExamListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await attempts.ListExamsAsync(UserId, query, ct), TraceId));

    /// <summary>Các mục của "Phòng luyện" (D-49); đề trong mục lấy bằng GET exams?sectionId=.</summary>
    [HttpGet("practice-room")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<StudentPracticeSectionDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> PracticeRoom(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await attempts.ListPracticeSectionsAsync(UserId, ct), TraceId));

    [HttpGet("exams/{examId:guid}")]
    [ProducesResponseType<ApiResponse<StudentExamDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetExam(Guid examId, CancellationToken ct) =>
        ToResponse(await attempts.GetExamAsync(UserId, examId, ct));

    /// <summary>Trang đề theo địa chỉ theo tên (D-91). Slug không cấp quyền: ngoài quyền trả 404 như đề không tồn tại.</summary>
    [HttpGet("exams/by-slug/{slug}")]
    [ProducesResponseType<ApiResponse<StudentExamDetailDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetExamBySlug(string slug, CancellationToken ct) =>
        ToResponse(await attempts.GetExamBySlugAsync(UserId, slug, ct));

    /// <summary>201 khi tạo lượt mới; 200 kèm resumed = true khi trả về lượt đang làm (D-07).</summary>
    [HttpPost("exams/{examId:guid}/start")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<AttemptDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiResponse<AttemptDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Start(Guid examId, CancellationToken ct)
    {
        var result = await attempts.StartAsync(UserId, examId, ct);
        return result.IsSuccess && !result.Value.Resumed
            ? ToResponse(result, StatusCodes.Status201Created)
            : ToResponse(result);
    }

    [HttpGet("attempts/{attemptId:guid}")]
    [ProducesResponseType<ApiResponse<AttemptDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetAttempt(Guid attemptId, CancellationToken ct) =>
        ToResponse(await attempts.GetAttemptAsync(UserId, attemptId, ct));

    [HttpPut("attempts/{attemptId:guid}/answers")]
    [EnableRateLimiting(RateLimitPolicies.AttemptWrite)]
    [ProducesResponseType<ApiResponse<SaveAnswersResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> SaveAnswers(Guid attemptId, SaveAnswersRequest request, CancellationToken ct) =>
        ToResponse(await attempts.SaveAnswersAsync(UserId, attemptId, request, ct));

    [HttpPost("attempts/{attemptId:guid}/events")]
    [EnableRateLimiting(RateLimitPolicies.AttemptWrite)]
    [ProducesResponseType<ApiResponse<RecordEventsResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> RecordEvents(Guid attemptId, RecordEventsRequest request, CancellationToken ct) =>
        ToResponse(await attempts.RecordEventsAsync(UserId, attemptId, request, ct));

    /// <summary>Tổng thời gian (giây) từng câu hiện trên màn hình; chỉ để hiện khi xem lại bài, không ảnh hưởng điểm.</summary>
    [HttpPost("attempts/{attemptId:guid}/question-times")]
    [EnableRateLimiting(RateLimitPolicies.AttemptWrite)]
    [ProducesResponseType<ApiResponse<RecordQuestionTimesResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> RecordQuestionTimes(Guid attemptId, RecordQuestionTimesRequest request, CancellationToken ct) =>
        ToResponse(await attempts.RecordQuestionTimesAsync(UserId, attemptId, request, ct));

    [HttpPost("attempts/{attemptId:guid}/submit")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<StudentResultDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> Submit(Guid attemptId, CancellationToken ct) =>
        ToResponse(await attempts.SubmitAsync(UserId, attemptId, ct));

    [HttpGet("attempts/{attemptId:guid}/result")]
    [ProducesResponseType<ApiResponse<StudentResultDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetResult(Guid attemptId, CancellationToken ct) =>
        ToResponse(await attempts.GetResultAsync(UserId, attemptId, ct));

    /// <summary>Mở gợi ý của một câu khi xem lại bài; giới hạn số câu theo cấu hình đề (D-62).</summary>
    [HttpPost("attempts/{attemptId:guid}/questions/{questionId:guid}/hint")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<HintDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> OpenHint(Guid attemptId, Guid questionId, CancellationToken ct) =>
        ToResponse(await attempts.OpenHintAsync(UserId, attemptId, questionId, ct));

    /// <summary>Tạo đề luyện 5 câu cùng dạng với một câu làm sai khi đang xem lại bài (D-64).</summary>
    [HttpPost("attempts/{attemptId:guid}/questions/{questionId:guid}/practice")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<PersonalPracticeDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CreatePractice(Guid attemptId, Guid questionId, CancellationToken ct) =>
        ToResponse(await personalPractice.CreateAsync(UserId, attemptId, questionId, ct));

    /// <summary>Tạo một đề luyện gồm 5 câu tương tự cho mỗi câu làm sai của lượt thi (D-68).</summary>
    [HttpPost("attempts/{attemptId:guid}/practice")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<PersonalPracticeDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CreateAttemptPractice(Guid attemptId, CancellationToken ct) =>
        ToResponse(await personalPractice.CreateForAttemptAsync(UserId, attemptId, ct));

    /// <summary>Các câu học sinh đã báo lỗi trong lượt thi này (D-46).</summary>
    [HttpGet("attempts/{attemptId:guid}/question-reports")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<MyQuestionReportDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListQuestionReports(Guid attemptId, CancellationToken ct) =>
        ToResponse(await questionReports.ListMineAsync(UserId, attemptId, ct));

    /// <summary>Báo một câu hỏi bị lỗi; chỉ sau khi đã nộp bài (D-46).</summary>
    [HttpPost("attempts/{attemptId:guid}/question-reports")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<MyQuestionReportDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ReportQuestion(Guid attemptId, ReportQuestionRequest request, CancellationToken ct) =>
        ToResponse(await questionReports.ReportAsync(UserId, attemptId, request, ct));

    /// <summary>Bảng điểm theo chuyên đề ở trang "Thông tin".</summary>
    [HttpGet("category-scores")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<StudentCategoryScoreDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> CategoryScores(CancellationToken ct) =>
        Ok(ApiResponse.Ok(await attempts.CategoryScoresAsync(UserId, ct), TraceId));

    [HttpGet("history")]
    [ProducesResponseType<ApiResponse<PagedResult<StudentHistoryItemDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> History([FromQuery] StudentHistoryQuery query, CancellationToken ct) =>
        ToResponse(await attempts.HistoryAsync(UserId, query, ct));

    [HttpGet("videos")]
    [ProducesResponseType<ApiResponse<PagedResult<VideoLessonDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> ListVideos([FromQuery] VideoListQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Ok(await videos.ListForStudentAsync(query, ct), TraceId));

    /// <summary>
    /// "Luyện đề" ở video (D-38): đưa đề luyện của video vào bài tập của học viên. Đã làm rồi thì trả AlreadyAttempted
    /// (Ready = false) để giao diện hỏi; gửi lại Restart = true thì hủy các lượt cũ của chính học viên và sẵn sàng làm lại.
    /// </summary>
    [HttpPost("videos/{id:guid}/practice")]
    [EnableRateLimiting(RateLimitPolicies.AttemptAction)]
    [ProducesResponseType<ApiResponse<VideoPracticeDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> StartVideoPractice(Guid id, StartVideoPracticeRequest request, CancellationToken ct) =>
        ToResponse(await videoPractice.StartAsync(id, request, ct));

    [HttpGet("videos/{id:guid}")]
    [ProducesResponseType<ApiResponse<VideoLessonDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult> GetVideo(Guid id, CancellationToken ct) =>
        ToResponse(await videos.GetForStudentAsync(id, ct));
}
