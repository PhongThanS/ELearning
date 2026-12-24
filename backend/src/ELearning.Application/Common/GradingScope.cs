using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Identity;

namespace ELearning.Application.Common;

/// <summary>
/// Phạm vi của mọi API cần <c>Attempt.Grade</c> (D-90): giáo viên chỉ thấy và chấm bài của học sinh đang học lớp đang hoạt động
/// mà mình chủ nhiệm; <c>Attendance.ManageAll</c> (ADMIN luôn có) mở rộng ra mọi học sinh, kể cả em không thuộc lớp nào.
/// </summary>
internal static class GradingScope
{
    /// <summary>Chủ nhiệm cần giới hạn theo; null = thấy mọi học sinh.</summary>
    public static async Task<Guid?> GetGradingTeacherAsync(this IUserAccessService userAccess, ICurrentUser currentUser, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        var access = await userAccess.GetAsync(userId, ct);
        return access?.Permissions.Contains(Permissions.AttendanceManageAll) == true ? null : userId;
    }

    public static IQueryable<ExamAttempt> InGradingScope(this IQueryable<ExamAttempt> attempts, IAppDbContext db, Guid? teacherId) =>
        teacherId is null
            ? attempts
            : attempts.Where(a => db.Classrooms.Any(c =>
                c.IsActive && c.HomeroomTeacherId == teacherId && c.Students.Any(s => s.UserId == a.UserId)));
}
