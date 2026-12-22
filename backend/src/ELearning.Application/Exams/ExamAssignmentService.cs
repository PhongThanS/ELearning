using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Exams;

public interface IExamAssignmentService
{
    Task<Result<AssignmentsDto>> GetAsync(Guid examId, CancellationToken ct);

    /// <summary>Thay cả danh sách gán (dùng lúc vừa tạo đề); dòng còn lại giữ nguyên cài đặt riêng.</summary>
    Task<Result<AssignmentsDto>> SetAsync(Guid examId, SetAssignmentsRequest request, CancellationToken ct);

    Task<Result<AssignmentsDto>> SetAccessModeAsync(Guid examId, SetAccessModeRequest request, CancellationToken ct);

    Task<Result<AssignmentsDto>> SetClassroomReviewPolicyAsync(
        Guid examId, Guid classroomId, SetClassroomReviewPolicyRequest request, CancellationToken ct);

    Task<Result<AssignmentsDto>> AssignClassroomAsync(Guid examId, Guid classroomId, CancellationToken ct);

    Task<Result<AssignmentsDto>> AssignUserAsync(Guid examId, Guid userId, CancellationToken ct);

    Task<Result<AssignmentsDto>> UnassignClassroomAsync(Guid examId, Guid classroomId, CancellationToken ct);

    Task<Result<AssignmentsDto>> UnassignUserAsync(Guid examId, Guid userId, CancellationToken ct);

    Task<Result<AssignmentsDto>> UpdateClassroomAsync(
        Guid examId, Guid classroomId, UpdateAssignedClassroomRequest request, CancellationToken ct);

    Task<Result<AssignmentsDto>> UpdateUserAsync(Guid examId, Guid userId, UpdateAssignedUserRequest request, CancellationToken ct);
}

/// <summary>
/// Gán đề và cài đặt riêng của từng dòng gán (D-28, D-65, D-78; docs/02-nghiep-vu.md mục 5). Mọi thao tác ghi danh sách gán khóa
/// dòng đề trước khi đọc, để hai người cùng sửa không làm mất dòng của nhau.
/// </summary>
internal sealed class ExamAssignmentService(
    IAppDbContext db, IAuditService audit, ICurrentUser currentUser, TimeProvider time) : IExamAssignmentService
{
    private const int MaxAssignments = 1000;

    private static readonly Error ClassNotAssigned = Error.NotFound(ErrorCodes.ClassroomNotFound, "Lớp chưa được gán đề này.");

    private static readonly Error UserNotAssigned = Error.NotFound(ErrorCodes.UserNotFound, "Học viên chưa được gán trực tiếp đề này.");

    private static readonly Error NoAssignments = Error.Business(
        "NO_ASSIGNMENTS", "Đề đã publish ở chế độ giới hạn người thi phải được gán cho ít nhất một lớp, nhóm hoặc người.");

    private static readonly Error TooMany =
        Error.Validation(ErrorCodes.ValidationFailed, $"Tối đa {MaxAssignments} lớp, nhóm và người được gán.", "userIds");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result<AssignmentsDto>> GetAsync(Guid examId, CancellationToken ct)
    {
        var exam = await db.Exams.AsNoTracking().Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == examId, ct);
        return exam is null ? ExamService.ExamNotFound : await ToDtoAsync(exam, ct);
    }

    public Task<Result<AssignmentsDto>> SetAsync(Guid examId, SetAssignmentsRequest request, CancellationToken ct) =>
        ChangeAsync(examId, exam => SetCoreAsync(exam, request, ct), ct);

    public Task<Result<AssignmentsDto>> SetAccessModeAsync(Guid examId, SetAccessModeRequest request, CancellationToken ct) =>
        ChangeAsync(
            examId,
            exam =>
            {
                if (request.AccessMode is not { } mode || !Enum.IsDefined(mode))
                {
                    return Task.FromResult<Error?>(InvalidAccessMode());
                }

                if (LeavesNobody(exam, mode, exam.Assignments.Count))
                {
                    return Task.FromResult<Error?>(NoAssignments);
                }

                ChangeAccessMode(exam, mode);
                return Task.FromResult<Error?>(null);
            },
            ct);

    public Task<Result<AssignmentsDto>> SetClassroomReviewPolicyAsync(
        Guid examId, Guid classroomId, SetClassroomReviewPolicyRequest request, CancellationToken ct) =>
        ChangeAsync(
            examId,
            exam =>
            {
                var row = exam.Assignments.FirstOrDefault(a => a.ClassroomId == classroomId);
                return Task.FromResult(row is null ? ClassNotAssigned : Configure(exam, row, row.CloseAt, request.ReviewPolicy, null));
            },
            ct);

    public Task<Result<AssignmentsDto>> AssignClassroomAsync(Guid examId, Guid classroomId, CancellationToken ct) =>
        ChangeAsync(
            examId,
            async exam =>
            {
                if (!await db.Classrooms.AnyAsync(c => c.Id == classroomId, ct))
                {
                    return Error.NotFound(ErrorCodes.ClassroomNotFound, "Không tìm thấy lớp học.");
                }

                return AfterAssign(exam, exam.AssignClassroom(classroomId, currentUser.RequiredUserId, Now), new { AddedClassroomId = classroomId });
            },
            ct);

    public Task<Result<AssignmentsDto>> AssignUserAsync(Guid examId, Guid userId, CancellationToken ct) =>
        ChangeAsync(
            examId,
            async exam =>
            {
                if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
                {
                    return Error.NotFound(ErrorCodes.UserNotFound, "Không tìm thấy người dùng.");
                }

                return AfterAssign(exam, exam.AssignUser(userId, currentUser.RequiredUserId, Now), new { AddedUserId = userId });
            },
            ct);

    public Task<Result<AssignmentsDto>> UnassignClassroomAsync(Guid examId, Guid classroomId, CancellationToken ct) =>
        ChangeAsync(
            examId,
            exam => Task.FromResult(Unassign(
                exam, exam.Assignments.FirstOrDefault(a => a.ClassroomId == classroomId), new { RemovedClassroomId = classroomId })),
            ct);

    public Task<Result<AssignmentsDto>> UnassignUserAsync(Guid examId, Guid userId, CancellationToken ct) =>
        ChangeAsync(
            examId,
            exam => Task.FromResult(Unassign(
                exam, exam.Assignments.FirstOrDefault(a => a.UserId == userId), new { RemovedUserId = userId })),
            ct);

    public Task<Result<AssignmentsDto>> UpdateClassroomAsync(
        Guid examId, Guid classroomId, UpdateAssignedClassroomRequest request, CancellationToken ct) =>
        ChangeAsync(
            examId,
            exam => Task.FromResult(Update(
                exam, exam.Assignments.FirstOrDefault(a => a.ClassroomId == classroomId), ClassNotAssigned,
                request.RowVersion, request.CloseAt, request.ReviewPolicy, null)),
            ct);

    public Task<Result<AssignmentsDto>> UpdateUserAsync(
        Guid examId, Guid userId, UpdateAssignedUserRequest request, CancellationToken ct) =>
        ChangeAsync(
            examId,
            exam => Task.FromResult(Update(
                exam, exam.Assignments.FirstOrDefault(a => a.UserId == userId), UserNotAssigned,
                request.RowVersion, request.CloseAt, request.ReviewPolicy, request.Note)),
            ct);

    /// <summary>
    /// Khóa dòng đề, đọc danh sách gán mới nhất rồi chạy thao tác; thao tác trả lỗi thì không lưu gì. Khóa không đổi RowVersion của đề,
    /// nên form "Thông tin đề" đang mở vẫn lưu được.
    /// </summary>
    private Task<Result<AssignmentsDto>> ChangeAsync(Guid examId, Func<Exam, Task<Error?>> change, CancellationToken ct) =>
        db.InTransactionAsync<Result<AssignmentsDto>>(
            async () =>
            {
                db.ChangeTracker.Clear();
                await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "Exams" WHERE "Id" = {examId} FOR UPDATE""", ct);
                var exam = await db.Exams.Include(e => e.Assignments).SingleOrDefaultAsync(e => e.Id == examId, ct);
                if (exam is null)
                {
                    return ExamService.ExamNotFound;
                }

                if (await change(exam) is { } error)
                {
                    db.ChangeTracker.Clear();
                    return error;
                }

                await db.SaveChangesAsync(ct);
                return await ToDtoAsync(exam, ct);
            },
            ct);

    private async Task<Error?> SetCoreAsync(Exam exam, SetAssignmentsRequest request, CancellationToken ct)
    {
        var groupIds = request.GroupIds?.Distinct().ToList() ?? [];
        var userIds = request.UserIds?.Distinct().ToList() ?? [];
        var classroomIds = request.ClassroomIds?.Distinct().ToList() ?? [];
        var count = groupIds.Count + userIds.Count + classroomIds.Count;
        if (count > MaxAssignments)
        {
            return TooMany;
        }

        if (await db.UserGroups.CountAsync(g => groupIds.Contains(g.Id), ct) != groupIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có nhóm không tồn tại.", "groupIds");
        }

        if (await db.Users.CountAsync(u => userIds.Contains(u.Id), ct) != userIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có người dùng không tồn tại.", "userIds");
        }

        if (await db.Classrooms.CountAsync(c => classroomIds.Contains(c.Id), ct) != classroomIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có lớp học không tồn tại.", "classroomIds");
        }

        if (request.AccessMode is { } requested && !Enum.IsDefined(requested))
        {
            return InvalidAccessMode();
        }

        var accessMode = request.AccessMode ?? exam.AccessMode;
        if (LeavesNobody(exam, accessMode, count))
        {
            return NoAssignments;
        }

        var changed = exam.SetAssignments(groupIds, userIds, currentUser.RequiredUserId, Now, classroomIds);
        if (ChangeAccessMode(exam, accessMode) || changed)
        {
            WriteAssignmentsChanged(exam, new { GroupIds = groupIds, UserIds = userIds, ClassroomIds = classroomIds });
        }

        return null;
    }

    private Error? AfterAssign(Exam exam, bool added, object detail)
    {
        if (!added)
        {
            return null;
        }

        if (exam.Assignments.Count > MaxAssignments)
        {
            return TooMany;
        }

        WriteAssignmentsChanged(exam, detail);
        return null;
    }

    private Error? Unassign(Exam exam, ExamAssignment? row, object detail)
    {
        if (row is null)
        {
            return null;
        }

        if (LeavesNobody(exam, exam.AccessMode, exam.Assignments.Count - 1))
        {
            return NoAssignments;
        }

        exam.Unassign(row);
        WriteAssignmentsChanged(exam, detail);
        return null;
    }

    private Error? Update(
        Exam exam, ExamAssignment? row, Error notAssigned, string? rowVersion, DateTime? closeAt, ReviewPolicy? reviewPolicy, string? note)
    {
        if (row is null)
        {
            return notAssigned;
        }

        if (!db.TryApplyRowVersion(row, rowVersion))
        {
            return RowVersionExtensions.MissingRowVersion();
        }

        // So ngay tại đây: gửi bản cũ mà không đổi gì thì SaveChanges không ghi nên không tự phát hiện được
        if (rowVersion != row.RowVersion.ToBase64())
        {
            return Error.Conflict(ErrorCodes.ConcurrencyConflict, "Dòng này vừa được người khác cập nhật. Vui lòng tải lại.");
        }

        return Configure(exam, row, ToUtc(closeAt), reviewPolicy, note);
    }

    private Error? Configure(Exam exam, ExamAssignment row, DateTime? closeAt, ReviewPolicy? reviewPolicy, string? note)
    {
        if (reviewPolicy is { } policy && !Enum.IsDefined(policy))
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Chính sách xem lại không hợp lệ.", "reviewPolicy");
        }

        if (note?.Trim().Length > ExamAssignment.MaxNoteLength)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, $"Ghi chú tối đa {ExamAssignment.MaxNoteLength} ký tự.", "note");
        }

        // Giờ chung sửa sớm hơn không làm hỏng dòng đã đặt giờ, nên chỉ kiểm tra khi đổi giờ
        if (closeAt is { } at && closeAt != row.CloseAt && !exam.AcceptsCloseAt(at))
        {
            return Error.Validation(
                ErrorCodes.ValidationFailed, "Giờ đóng riêng phải sau giờ mở đề và không muộn hơn giờ đóng chung của đề.", "closeAt");
        }

        var old = Snapshot(row);
        row.Configure(closeAt, reviewPolicy, note);
        var updated = Snapshot(row);
        if (old != updated)
        {
            audit.Write(AuditActions.ExamUpdated, nameof(Exam), exam.Id, old, updated);
        }

        return null;
    }

    /// <summary>Đề đã mở ở chế độ giới hạn người thi mà không còn dòng gán nào.</summary>
    private static bool LeavesNobody(Exam exam, AccessMode mode, int count) =>
        exam.Status != ExamStatus.Draft && mode == AccessMode.Assigned && count == 0;

    private bool ChangeAccessMode(Exam exam, AccessMode mode)
    {
        if (mode == exam.AccessMode)
        {
            return false;
        }

        audit.Write(AuditActions.ExamUpdated, nameof(Exam), exam.Id, new { exam.AccessMode }, new { AccessMode = mode });
        exam.ChangeAccessMode(mode, currentUser.RequiredUserId, Now);
        return true;
    }

    private void WriteAssignmentsChanged(Exam exam, object detail) =>
        audit.Write(AuditActions.ExamAssignmentsChanged, nameof(Exam), exam.Id, newValue: detail);

    private static Error InvalidAccessMode() =>
        Error.Validation(ErrorCodes.ValidationFailed, "Chế độ người được thi không hợp lệ.", "accessMode");

    private static DateTime? ToUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value!.Value, DateTimeKind.Utc),
    };

    private static RowSettings Snapshot(ExamAssignment row) =>
        new(row.ClassroomId, row.UserId, row.CloseAt, row.ReviewPolicy, row.Note);

    private sealed record RowSettings(Guid? ClassroomId, Guid? UserId, DateTime? CloseAt, ReviewPolicy? ReviewPolicy, string? Note);

    private async Task<AssignmentsDto> ToDtoAsync(Exam exam, CancellationToken ct)
    {
        var groupIds = exam.Assignments.Where(a => a.GroupId != null).Select(a => a.GroupId!.Value).ToList();
        var userRows = exam.Assignments.Where(a => a.UserId != null).ToDictionary(a => a.UserId!.Value);
        var classRows = exam.Assignments.Where(a => a.ClassroomId != null).ToDictionary(a => a.ClassroomId!.Value);
        var userIds = userRows.Keys.ToList();
        var classroomIds = classRows.Keys.ToList();

        var groups = await db.UserGroups.AsNoTracking().Where(g => groupIds.Contains(g.Id))
            .OrderBy(g => g.Code)
            .Select(g => new AssignedGroupDto(g.Id, g.Code, g.Name, g.Members.Count)).ToListAsync(ct);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .OrderBy(u => u.UserName)
            .Select(u => new
            {
                u.Id,
                u.UserName,
                u.FullName,
                ClassCodes = db.Classrooms.Where(c => c.IsActive && c.Students.Any(s => s.UserId == u.Id)).OrderBy(c => c.Code).Select(c => c.Code).ToList(),
            })
            .ToListAsync(ct);
        var classrooms = await db.Classrooms.AsNoTracking().Where(c => classroomIds.Contains(c.Id)).OrderBy(c => c.Code)
            .Select(c => new { c.Id, c.Code, c.Name, c.SchoolYear, StudentCount = c.Students.Count }).ToListAsync(ct);

        return new AssignmentsDto(
            exam.AccessMode,
            groups,
            users.ConvertAll(u =>
            {
                var row = userRows[u.Id];
                return new AssignedUserDto(
                    u.Id, u.UserName, u.FullName, u.ClassCodes, row.CloseAt, row.ReviewPolicy, row.Note, row.RowVersion.ToBase64());
            }),
            classrooms.ConvertAll(c =>
            {
                var row = classRows[c.Id];
                return new AssignedClassroomDto(
                    c.Id, c.Code, c.Name, c.SchoolYear, c.StudentCount, row.ReviewPolicy, row.CloseAt, row.RowVersion.ToBase64());
            }),
            await ExamCloseTimes.LastAsync(db, exam, ct),
            await ExamCloseTimes.CountInProgressAsync(db, exam.Id, ct));
    }
}
