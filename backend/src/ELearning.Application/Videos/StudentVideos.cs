using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Videos;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Videos;

internal static class StudentVideos
{
    /// <summary>
    /// Bài giảng một học viên được xem: đang bật, và là bài chung hoặc gắn với một lớp đang hoạt động của học viên.
    /// Danh sách, trang xem và "Luyện đề" dùng chung để không nơi nào mở được bài mà nơi khác đã chặn.
    /// </summary>
    public static IQueryable<VideoLesson> VideosVisibleToStudent(this IAppDbContext db, Guid userId) =>
        db.VideoLessons.AsNoTracking()
            .Where(v => v.IsActive
                && (!v.Classrooms.Any()
                    || v.Classrooms.Any(c => db.ClassroomStudents.Any(s => s.UserId == userId && s.ClassroomId == c.ClassroomId)
                        && db.Classrooms.Any(r => r.Id == c.ClassroomId && r.IsActive))));
}
