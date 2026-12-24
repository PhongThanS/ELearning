using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Exams;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Exams;

/// <summary>Đặt địa chỉ theo tên cho đề (D-91); dùng chung cho lúc phát hành và lúc seed điền đề cũ.</summary>
public static class ExamSlugs
{
    /// <summary>
    /// Đặt slug nếu đề chưa có. Phải gọi trong transaction, trước SaveChanges: khóa giữ tới hết transaction nên hai đề cùng tên
    /// phát hành cùng lúc nhận hai slug khác nhau thay vì một bên bị 409.
    /// </summary>
    public static async Task AssignSlugAsync(this IAppDbContext db, Exam exam, CancellationToken ct)
    {
        if (exam.Slug is not null || exam.OwnerUserId is not null)
        {
            return;
        }

        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Đặt slug phải được gọi bên trong transaction.");
        }

        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"exam-slug"}))", ct);

        var slug = ExamSlug.Create(exam.Name, exam.Code);
        var normalized = ExamSlug.Normalize(slug);
        var numbered = normalized + "-";
        var taken = await db.Exams.AsNoTracking()
            .Where(e => e.NormalizedSlug == normalized || e.NormalizedSlug!.StartsWith(numbered))
            .Select(e => e.NormalizedSlug!)
            .ToListAsync(ct);
        exam.SetSlug(ExamSlug.MakeUnique(slug, taken.ToHashSet(StringComparer.Ordinal)));
    }
}
