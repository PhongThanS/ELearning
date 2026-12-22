using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Attempts;

/// <summary>Đề luyện vừa tạo (hoặc đề đang làm dở của cùng câu sai). Không chứa nội dung câu hỏi hay đáp án.</summary>
public sealed record PersonalPracticeDto(Guid ExamId, string Name, int QuestionCount, bool Reused);

public interface IPersonalPracticeService
{
    /// <summary>Tạo đề luyện 5 câu cùng dạng với một câu học viên làm sai (D-64).</summary>
    Task<Result<PersonalPracticeDto>> CreateAsync(Guid userId, Guid attemptId, Guid questionId, CancellationToken ct);

    /// <summary>Tạo một đề luyện gồm 5 câu tương tự cho mỗi câu làm sai trong lượt thi (D-68).</summary>
    Task<Result<PersonalPracticeDto>> CreateForAttemptAsync(Guid userId, Guid attemptId, CancellationToken ct);
}

/// <summary>
/// Dạng toán = tag của câu trong ngân hàng; câu không có tag thì lấy chuyên đề của nó. Câu lấy từ ngân hàng, bỏ câu đã có
/// trong bài vừa làm và câu đang nằm trong đề tính điểm chưa kết thúc (tránh lộ đề). Đề sinh ra là đề luyện cá nhân,
/// snapshot và publish như mọi đề khác nên làm bài, chấm điểm, lịch sử dùng chung (D-01).
/// </summary>
internal sealed class PersonalPracticeService(
    IAppDbContext db,
    IAttemptService attempts,
    IAttemptLock attemptLock,
    IAuditService audit,
    TimeProvider time) : IPersonalPracticeService
{
    public const int QuestionCount = 5;
    private const decimal ScorePerQuestion = 2m;
    private const int MaxCandidates = 2000;
    private const int MaxNameLength = 300;

    private static readonly Error NotReviewable =
        Error.Business(ErrorCodes.PracticeNotAvailable, "Bài này chưa được xem lại nên chưa tạo được đề luyện.");

    private static readonly Error NoQuestions =
        Error.Business(ErrorCodes.PracticeNoQuestions, "Ngân hàng chưa có câu nào khác cùng dạng để luyện.");

    public async Task<Result<PersonalPracticeDto>> CreateAsync(Guid userId, Guid attemptId, Guid questionId, CancellationToken ct)
    {
        // Dùng đúng chính sách xem lại bài: chưa được biết đúng / sai thì cũng không được tạo đề (D-09)
        var review = await attempts.GetResultAsync(userId, attemptId, ct);
        if (review.IsFailure)
        {
            return Result<PersonalPracticeDto>.Failure(review.Errors);
        }

        if (review.Value.Questions is not { } questions)
        {
            return NotReviewable;
        }

        var reviewed = questions.SingleOrDefault(q => q.Id == questionId);
        if (reviewed is null)
        {
            return Error.NotFound(ErrorCodes.NotFound, "Không tìm thấy câu hỏi.");
        }

        if (reviewed.IsCorrect || reviewed.IsVoided)
        {
            return Error.Business(ErrorCodes.PracticeNotAvailable, "Chỉ tạo đề luyện cho câu làm sai.");
        }

        var outcome = await db.InTransactionAsync<Result<PersonalPracticeDto>>(
            async () =>
            {
                // Khóa lượt thi nguồn: bấm hai lần liên tiếp không sinh hai đề
                await attemptLock.LockAsync(attemptId, ct);
                return await BuildAsync(userId, attemptId, questionId, ct);
            },
            ct);
        return outcome;
    }

    public async Task<Result<PersonalPracticeDto>> CreateForAttemptAsync(Guid userId, Guid attemptId, CancellationToken ct)
    {
        var review = await attempts.GetResultAsync(userId, attemptId, ct);
        if (review.IsFailure)
        {
            return Result<PersonalPracticeDto>.Failure(review.Errors);
        }

        if (review.Value.Questions is not { } questions)
        {
            return NotReviewable;
        }

        var wrong = questions.Where(q => !q.IsCorrect && !q.IsVoided).OrderBy(q => q.Order).Select(q => q.Id).ToList();
        if (wrong.Count == 0)
        {
            return Error.Business(ErrorCodes.PracticeNotAvailable, "Bài này không có câu làm sai nên không cần tạo đề luyện.");
        }

        var examName = review.Value.ExamName;
        return await db.InTransactionAsync<Result<PersonalPracticeDto>>(
            async () =>
            {
                await attemptLock.LockAsync(attemptId, ct);
                return await BuildForAttemptAsync(userId, attemptId, examName, wrong, ct);
            },
            ct);
    }

    private async Task<Result<PersonalPracticeDto>> BuildAsync(Guid userId, Guid attemptId, Guid questionId, CancellationToken ct)
    {
        var used = await LoadUsedQuestionsAsync(userId, attemptId, ct);
        var target = used.Single(q => q.AttemptQuestionId == questionId);

        // Đề đã tạo cho câu này mà chưa nộp lần nào thì dùng lại, không sinh thêm
        var pending = await FindPendingAsync(userId, db.Exams.Where(e => e.SourceExamQuestionId == target.ExamQuestionId), ct);
        if (pending is not null)
        {
            return pending;
        }

        var topic = await LoadTopicAsync(target.SourceQuestionId, ct);
        if (topic is null)
        {
            return Error.Business(ErrorCodes.PracticeTopicUnknown, "Câu này chưa được phân dạng (tag hoặc chuyên đề) nên chưa tạo được đề luyện.");
        }

        var now = time.GetUtcNow().UtcDateTime;
        var picked = await PickAsync(topic, SourceIds(used), now, ct);
        if (picked.Count == 0)
        {
            return NoQuestions;
        }

        var label = topic.Tags.Length > 0
            ? string.Join(", ", topic.Tags)
            : await db.QuestionCategories.AsNoTracking().Where(c => c.Id == topic.CategoryId).Select(c => c.Name).SingleAsync(ct);
        return await SaveExamAsync(
            userId, attemptId, $"Luyện tập: {label}", picked, now, ct, sourceExamQuestionId: target.ExamQuestionId);
    }

    /// <summary>Mỗi câu sai lấy 5 câu riêng (từ dễ đến khó), xếp theo thứ tự câu sai; các nhóm không lặp câu của nhau.</summary>
    private async Task<Result<PersonalPracticeDto>> BuildForAttemptAsync(
        Guid userId, Guid attemptId, string examName, List<Guid> wrongQuestionIds, CancellationToken ct)
    {
        var pending = await FindPendingAsync(userId, db.Exams.Where(e => e.SourceAttemptId == attemptId), ct);
        if (pending is not null)
        {
            return pending;
        }

        var used = await LoadUsedQuestionsAsync(userId, attemptId, ct);
        var excluded = SourceIds(used);
        var now = time.GetUtcNow().UtcDateTime;
        var picked = new List<Question>();
        foreach (var wrongId in wrongQuestionIds)
        {
            if (picked.Count + QuestionCount > ExamVersion.MaxQuestions)
            {
                break;
            }

            var topic = await LoadTopicAsync(used.Single(q => q.AttemptQuestionId == wrongId).SourceQuestionId, ct);
            if (topic is null)
            {
                continue;
            }

            var group = await PickAsync(topic, excluded, now, ct);
            picked.AddRange(group);
            excluded.AddRange(group.Select(q => q.Id));
        }

        if (picked.Count == 0)
        {
            return NoQuestions;
        }

        return await SaveExamAsync(userId, attemptId, $"Luyện câu sai: {examName}", picked, now, ct, sourceAttemptId: attemptId);
    }

    /// <summary>Đề cá nhân còn mở mà học viên chưa nộp lần nào, khớp điều kiện nguồn.</summary>
    private async Task<PersonalPracticeDto?> FindPendingAsync(Guid userId, IQueryable<Exam> source, CancellationToken ct)
    {
        var pending = await source.AsNoTracking()
            .Where(e => e.OwnerUserId == userId && e.Status == ExamStatus.Published
                && !db.ExamAttempts.Any(a => a.ExamId == e.Id
                    && (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted)))
            .OrderByDescending(e => e.CreatedAt)
            .Select(e => new { e.Id, e.Name, Count = e.Versions.Select(v => v.QuestionCount).FirstOrDefault() })
            .FirstOrDefaultAsync(ct);
        return pending is null ? null : new PersonalPracticeDto(pending.Id, pending.Name, pending.Count ?? 0, Reused: true);
    }

    /// <summary>Các câu của lượt thi nguồn kèm câu gốc trong ngân hàng.</summary>
    private async Task<List<UsedQuestion>> LoadUsedQuestionsAsync(Guid userId, Guid attemptId, CancellationToken ct)
    {
        var rows = await db.ExamAttempts.AsNoTracking()
            .Where(a => a.Id == attemptId && a.UserId == userId)
            .SelectMany(a => a.Questions)
            .Select(q => new { q.Id, q.ExamQuestionId })
            .ToListAsync(ct);
        var ids = rows.Select(q => q.ExamQuestionId).ToList();
        var sources = await db.ExamQuestions.AsNoTracking()
            .Where(q => ids.Contains(q.Id))
            .ToDictionaryAsync(q => q.Id, q => q.SourceQuestionId, ct);
        return rows.ConvertAll(q => new UsedQuestion(q.Id, q.ExamQuestionId, sources[q.ExamQuestionId]));
    }

    private static List<Guid> SourceIds(List<UsedQuestion> used) =>
        used.Where(q => q.SourceQuestionId != null).Select(q => q.SourceQuestionId!.Value).ToList();

    /// <summary>Dạng của câu gốc; null khi câu không còn trong ngân hàng hoặc chưa phân dạng.</summary>
    private async Task<Topic?> LoadTopicAsync(Guid? sourceQuestionId, CancellationToken ct)
    {
        var source = sourceQuestionId is null
            ? null
            : await db.Questions.AsNoTracking().Include(q => q.Tags).SingleOrDefaultAsync(q => q.Id == sourceQuestionId, ct);
        var tags = source?.Tags.Select(t => t.Tag).Order(StringComparer.Ordinal).ToArray() ?? [];
        return tags.Length == 0 && source?.CategoryId is null ? null : new Topic(tags, source!.CategoryId);
    }

    private async Task<List<Question>> PickAsync(Topic topic, List<Guid> excluded, DateTime now, CancellationToken ct)
    {
        var tags = topic.Tags;
        var categoryId = topic.CategoryId;
        var query = db.Questions.AsNoTracking()
            .Where(q => q.IsActive && q.QuestionType != QuestionType.Essay && !excluded.Contains(q.Id))
            // Câu của đề tính điểm chưa kết thúc (kể cả bản nháp đang soạn) không được lộ qua đề luyện
            .Where(q => !db.ExamQuestions.Any(eq => eq.SourceQuestionId == q.Id
                && db.ExamVersions.Any(v => v.Id == eq.ExamVersionId && v.Status != ExamVersionStatus.Archived
                    && db.Exams.Any(e => e.Id == v.ExamId && e.Kind == ExamKind.Graded
                        && (e.Status == ExamStatus.Draft || (e.Status == ExamStatus.Published && (e.EndAt == null || e.EndAt > now)))))))
            // Đóng đề không dừng lượt đang làm: còn người đang làm thì câu của đề (mọi phiên bản) vẫn chưa được lộ (D-78)
            .Where(q => !db.ExamQuestions.Any(eq => eq.SourceQuestionId == q.Id
                && db.ExamVersions.Any(v => v.Id == eq.ExamVersionId
                    && db.Exams.Any(e => e.Id == v.ExamId && e.Kind == ExamKind.Graded)
                    && db.ExamAttempts.Any(a => a.ExamId == v.ExamId && a.Status == AttemptStatus.InProgress))));
        query = tags.Length > 0
            ? query.Where(q => q.Tags.Any(t => tags.Contains(t.Tag)))
            : query.Where(q => q.CategoryId == categoryId);

        // Chỉ đọc Id + mức độ để bốc, rồi mới nạp nội dung của các câu trúng
        var candidates = await query.OrderBy(q => q.Id).Select(q => new { q.Id, q.Difficulty }).Take(MaxCandidates).ToListAsync(ct);
        var pickedIds = PracticeQuestionPicker.Pick(candidates, q => q.Difficulty, QuestionCount, Random.Shared).Select(q => q.Id).ToList();
        var loaded = await db.Questions.AsNoTracking()
            .Include(q => q.Options).Include(q => q.AcceptedAnswers).Include(q => q.Tags)
            .Where(q => pickedIds.Contains(q.Id))
            .AsSplitQuery()
            .ToDictionaryAsync(q => q.Id, ct);
        return pickedIds.Select(id => loaded[id]).Where(q => Question.Validate(q.ToData()).Count == 0).ToList();
    }

    private async Task<PersonalPracticeDto> SaveExamAsync(
        Guid userId, Guid attemptId, string name, List<Question> picked, DateTime now, CancellationToken ct,
        Guid? sourceExamQuestionId = null, Guid? sourceAttemptId = null)
    {
        name = name.Length > MaxNameLength ? name[..MaxNameLength] : name;
        var settings = new VersionSettings(15, null, ScoreVisibility.Immediate, ReviewPolicy.AfterSubmit);
        var exam = Exam.CreatePersonalPractice(
            $"LT-{Guid.CreateVersion7():N}", name, settings, userId, now, sourceExamQuestionId, sourceAttemptId);
        var version = exam.Versions.Single();
        foreach (var question in picked)
        {
            version.AddQuestion(question, ScorePerQuestion, now);
        }

        db.Exams.Add(exam);
        audit.Write(AuditActions.ExamCreated, nameof(Exam), exam.Id, newValue: new { exam.Code, FromAttemptId = attemptId, QuestionCount = picked.Count });
        // Lưu bản nháp trước rồi publish: mỗi đề chỉ một version PUBLISHED / DRAFT (D-04)
        await db.SaveChangesAsync(ct);
        version.Publish(userId, now);
        exam.MarkPublished(userId, now);
        await db.SaveChangesAsync(ct);
        return new PersonalPracticeDto(exam.Id, exam.Name, picked.Count, Reused: false);
    }

    private sealed record UsedQuestion(Guid AttemptQuestionId, Guid ExamQuestionId, Guid? SourceQuestionId);

    private sealed record Topic(string[] Tags, Guid? CategoryId);
}
