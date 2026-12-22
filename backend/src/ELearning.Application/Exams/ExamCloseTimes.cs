using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Exams;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Exams;

/// <summary>Đọc các dòng gán để tính giờ đóng của học viên và giờ đóng cuối của đề (D-78); quy tắc nằm ở <see cref="Exam"/>.</summary>
internal static class ExamCloseTimes
{
    /// <summary>Giờ đóng của một học viên ở từng đề (null = không giới hạn); một truy vấn cho cả danh sách đề.</summary>
    public static async Task<Dictionary<Guid, DateTime?>> ForStudentAsync(
        IAppDbContext db, Guid userId, IReadOnlyCollection<Exam> exams, CancellationToken ct)
    {
        var examIds = exams.Select(e => e.Id).ToList();
        var rows = await db.ExamAssignments.AsNoTracking()
            .Where(a => examIds.Contains(a.ExamId)
                && (a.UserId == userId
                    || (a.ClassroomId != null
                        && db.ClassroomStudents.Any(s => s.ClassroomId == a.ClassroomId && s.UserId == userId)
                        && db.Classrooms.Any(c => c.Id == a.ClassroomId && c.IsActive))))
            .Select(a => new { a.ExamId, IsDirect = a.UserId != null, a.CloseAt })
            .ToListAsync(ct);
        var byExam = rows.ToLookup(r => r.ExamId);
        return exams.ToDictionary(
            e => e.Id,
            e => e.CloseAtFor(
                byExam[e.Id].FirstOrDefault(r => r.IsDirect)?.CloseAt,
                byExam[e.Id].Where(r => !r.IsDirect).Select(r => r.CloseAt).ToList()));
    }

    /// <summary>
    /// Giờ đóng cuối của đề (null = chưa có). Bỏ lớp và nhóm đã tắt. Học viên không đặt giờ mà thuộc lớp được gán thì theo lớp,
    /// giờ đó đã nằm ở dòng của lớp nên không cần tính lại.
    /// </summary>
    public static async Task<DateTime?> LastAsync(IAppDbContext db, Exam exam, CancellationToken ct)
    {
        var activeClassRows = db.ExamAssignments
            .Where(a => a.ExamId == exam.Id && a.ClassroomId != null && db.Classrooms.Any(c => c.Id == a.ClassroomId && c.IsActive));
        var closeAts = await db.ExamAssignments.AsNoTracking()
            .Where(a => a.ExamId == exam.Id
                && ((a.GroupId != null && db.UserGroups.Any(g => g.Id == a.GroupId && g.IsActive))
                    || activeClassRows.Any(c => c.Id == a.Id)
                    || (a.UserId != null
                        && (a.CloseAt != null
                            || !activeClassRows.Any(c => db.ClassroomStudents.Any(s => s.ClassroomId == c.ClassroomId && s.UserId == a.UserId))))))
            .Select(a => a.CloseAt)
            .Distinct()
            .ToListAsync(ct);
        return exam.LastCloseAt(closeAts);
    }

    /// <summary>Số lượt đang làm ở mọi phiên bản: còn lượt nào thì đáp án "sau khi đóng đề" chưa mở.</summary>
    public static Task<int> CountInProgressAsync(IAppDbContext db, Guid examId, CancellationToken ct) =>
        db.ExamAttempts.CountAsync(a => a.ExamId == examId && a.Status == Domain.Enums.AttemptStatus.InProgress, ct);
}
