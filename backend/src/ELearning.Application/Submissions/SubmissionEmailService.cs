using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Submissions;

/// <param name="QueuedCount">Số giáo viên được xếp hàng gửi lại (không gồm người đã nhận).</param>
public sealed record SubmissionEmailResendDto(SubmissionEmailStatus EmailStatus, int QueuedCount);

/// <summary>Email báo bài nộp cho giáo viên chủ nhiệm (D-80, docs/02-nghiep-vu.md mục 2.4).</summary>
public interface ISubmissionEmailService
{
    /// <summary>
    /// Một vòng của worker: tạo dòng gửi cho các lượt vừa nộp rồi gửi các dòng tới hạn. Trả số email đã xử lý.
    /// Việc nộp bài không gọi tới dịch vụ này.
    /// </summary>
    Task<int> RunOnceAsync(CancellationToken ct);

    /// <summary>
    /// "Gửi lại": tìm lại giáo viên chủ nhiệm hiện tại; người đã nhận không nhận lần hai. Lượt thi ngoài phạm vi chấm của người gọi
    /// (<see cref="GradingScope"/>) coi như không tồn tại.
    /// </summary>
    Task<Result<SubmissionEmailResendDto>> ResendAsync(Guid attemptId, CancellationToken ct);
}

internal sealed class SubmissionEmailService(
    IAppDbContext db,
    IAttemptLock attemptLock,
    SubmissionEmailComposer composer,
    IEmailSender sender,
    IUserAccessService access,
    IAuditService audit,
    ICurrentUser currentUser,
    IOptions<EmailOptions> options,
    TimeProvider time,
    ILogger<SubmissionEmailService> logger) : ISubmissionEmailService
{
    /// <summary>Chỉ báo các lượt nộp trong khoảng này: bật email lần đầu không gửi lại toàn bộ bài cũ.</summary>
    public static readonly TimeSpan LookBack = TimeSpan.FromHours(24);

    /// <summary>Dòng SENDING quá lâu: tiến trình gửi đã dừng giữa chừng, không rõ người nhận đã có thư chưa.</summary>
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(10);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var mode = settings.EffectiveMode();
        if (mode == EmailMode.Off)
        {
            return 0;
        }

        await QueueNewSubmissionsAsync(settings.BatchSize, ct);
        await RecoverStuckAsync(ct);
        return await DispatchDueAsync(mode, settings.BatchSize, ct);
    }

    // ----- Tạo dòng gửi -----

    private async Task QueueNewSubmissionsAsync(int batchSize, CancellationToken ct)
    {
        var since = Now - LookBack;
        var attempts = await db.ExamAttempts.AsNoTracking()
            .Where(a => (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted) && a.SubmittedAt >= since)
            .Where(a => db.Exams.Any(e => e.Id == a.ExamId && e.Kind == ExamKind.Graded))
            .Where(a => !db.SubmissionEmails.Any(e => e.AttemptId == a.Id))
            .OrderBy(a => a.SubmittedAt)
            .Select(a => new { a.Id, a.ExamId, a.UserId })
            .Take(batchSize)
            .ToListAsync(ct);
        foreach (var attempt in attempts)
        {
            var recipients = await FindRecipientsAsync(attempt.ExamId, attempt.UserId, ct);
            db.ChangeTracker.Clear();
            if (recipients.Count == 0)
            {
                db.SubmissionEmails.Add(SubmissionEmail.WithoutRecipient(attempt.Id, Now));
            }
            else
            {
                db.SubmissionEmails.AddRange(recipients.Select(id => SubmissionEmail.For(attempt.Id, id, Now)));
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (attemptLock.IsUniqueViolation(ex))
            {
                // Tiến trình khác vừa tạo dòng cho lượt này: ràng buộc duy nhất chặn gửi trùng
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// Giáo viên chủ nhiệm của lớp (đang hoạt động) được gán đề mà học sinh đang học; đề không gán theo lớp thì chủ nhiệm mọi lớp
    /// học sinh đang học. Bỏ tài khoản bị khóa.
    /// </summary>
    private async Task<List<Guid>> FindRecipientsAsync(Guid examId, Guid studentId, CancellationToken ct)
    {
        var classes = db.Classrooms.AsNoTracking().Where(c => c.IsActive && c.Students.Any(s => s.UserId == studentId));
        if (await db.ExamAssignments.AnyAsync(a => a.ExamId == examId && a.ClassroomId != null, ct))
        {
            classes = classes.Where(c => db.ExamAssignments.Any(a => a.ExamId == examId && a.ClassroomId == c.Id));
        }

        return await db.Users.AsNoTracking()
            .Where(u => u.IsActive && classes.Any(c => c.HomeroomTeacherId == u.Id))
            .OrderBy(u => u.Id).Select(u => u.Id)
            .ToListAsync(ct);
    }

    // ----- Gửi -----

    /// <summary>
    /// Không rõ thư đã đi hay chưa thì không tự gửi lại (người nhận có thể nhận hai lần); người có quyền bấm "Gửi lại" nếu cần.
    /// </summary>
    private async Task RecoverStuckAsync(CancellationToken ct)
    {
        var now = Now;
        var recovered = await db.SubmissionEmails.Where(e => e.Status == SubmissionEmailStatus.Sending && e.NextTryAt < now)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(e => e.Status, SubmissionEmailStatus.Failed)
                    .SetProperty(e => e.ErrorCode, SubmissionEmail.InterruptedCode)
                    .SetProperty(e => e.NextTryAt, (DateTime?)null),
                ct);
        if (recovered > 0)
        {
            logger.LogWarning("Có {Count} email bài nộp kẹt ở trạng thái đang gửi, đã chuyển sang lỗi", recovered);
        }
    }

    private async Task<int> DispatchDueAsync(EmailMode mode, int batchSize, CancellationToken ct)
    {
        var due = Now;
        var ids = await db.SubmissionEmails.AsNoTracking()
            .Where(e => e.Status == SubmissionEmailStatus.Pending && e.NextTryAt <= due)
            .OrderBy(e => e.NextTryAt).Select(e => e.Id)
            .Take(batchSize)
            .ToListAsync(ct);
        var processed = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();

            // Nhận dòng: UPDATE có điều kiện nên chỉ một tiến trình nhận được
            var stuckAt = Now + StuckAfter;
            var claimed = await db.SubmissionEmails.Where(e => e.Id == id && e.Status == SubmissionEmailStatus.Pending)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(e => e.Status, SubmissionEmailStatus.Sending)
                        .SetProperty(e => e.Tries, e => e.Tries + 1)
                        .SetProperty(e => e.NextTryAt, stuckAt),
                    ct);
            if (claimed == 0)
            {
                continue;
            }

            db.ChangeTracker.Clear();
            var email = await db.SubmissionEmails.SingleAsync(e => e.Id == id, CancellationToken.None);
            await SendOneAsync(email, mode, ct);

            // Kết quả gửi luôn được ghi, kể cả khi ứng dụng đang dừng: không ghi thì lần sau không biết thư đã đi
            await db.SaveChangesAsync(CancellationToken.None);
            processed++;
        }

        return processed;
    }

    private async Task SendOneAsync(SubmissionEmail email, EmailMode mode, CancellationToken ct)
    {
        try
        {
            if (!await db.ExamAttempts.AnyAsync(
                a => a.Id == email.AttemptId && (a.Status == AttemptStatus.Submitted || a.Status == AttemptStatus.AutoSubmitted), ct))
            {
                email.MarkSkipped(SubmissionEmail.AttemptCancelledCode);
                return;
            }

            if (await LoadRecipientAsync(email.RecipientUserId!.Value, ct) is not { } recipient)
            {
                email.MarkSkipped(SubmissionEmail.RecipientInactiveCode);
                return;
            }

            var message = await composer.ComposeAsync(email, recipient, ct);
            if (mode == EmailMode.Log)
            {
                logger.LogInformation(
                    "Email bài nộp (chỉ ghi log): lượt thi {AttemptId}, mẫu {Template}, tới {Recipient}, {FileCount} file đính kèm, {TotalBytes} byte",
                    email.AttemptId,
                    recipient.CanSeeAnswers ? "FULL" : "NO_ANSWERS",
                    Mask(recipient.Email),
                    message.Attachments.Count,
                    message.Attachments.Sum(a => (long)a.Content.Length));
                email.MarkSkipped(SubmissionEmail.LogOnlyCode);
                return;
            }

            // Không hủy giữa lúc gửi khi ứng dụng dừng (bộ gửi tự giới hạn thời gian): hủy ngang thì không rõ thư đã đi chưa
            await sender.SendAsync(message, CancellationToken.None);
            email.MarkSent(Now);
        }
        catch (EmailSendException ex)
        {
            email.MarkFailed(ex.ErrorCode, ex.IsTransient, Now);
            // Không ghi exception gốc: thông báo của máy chủ mail có thể chứa địa chỉ người nhận
            logger.LogWarning(
                "Gửi email bài nộp {EmailId} lỗi {ErrorCode} ({ErrorType}), lần thử {Tries}",
                email.Id, ex.ErrorCode, ex.InnerException?.GetType().Name, email.Tries);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Ứng dụng dừng khi chưa bắt đầu gửi: trả lại hàng đợi
            email.MarkFailed(SubmissionEmail.InterruptedCode, canRetry: true, Now);
        }
        catch (Exception ex)
        {
            email.MarkFailed("COMPOSE_ERROR", canRetry: true, Now);
            logger.LogWarning("Không soạn được email bài nộp {EmailId} ({ErrorType}), lần thử {Tries}", email.Id, ex.GetType().Name, email.Tries);
        }
    }

    /// <summary>Tra lại người nhận và quyền ngay lúc gửi (bỏ qua cache quyền); tài khoản bị khóa thì null.</summary>
    private async Task<SubmissionRecipient?> LoadRecipientAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.FullName, u.Email }).SingleOrDefaultAsync(ct);
        if (user is null)
        {
            return null;
        }

        access.Invalidate(userId);
        var snapshot = await access.GetAsync(userId, ct);
        return new SubmissionRecipient(userId, user.FullName, user.Email, snapshot?.Permissions.Contains(Permissions.AttemptView) == true);
    }

    /// <summary><c>an.nguyen@example.test</c> → <c>a***@example.test</c>.</summary>
    internal static string Mask(string email)
    {
        var at = email.LastIndexOf('@');
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }

    // ----- Gửi lại -----

    public async Task<Result<SubmissionEmailResendDto>> ResendAsync(Guid attemptId, CancellationToken ct)
    {
        var teacherId = await access.GetGradingTeacherAsync(currentUser, ct);
        return await db.InTransactionAsync<Result<SubmissionEmailResendDto>>(
            async () =>
            {
                db.ChangeTracker.Clear();
                await attemptLock.LockAsync(attemptId, ct);
                var attempt = await db.ExamAttempts.AsNoTracking().InGradingScope(db, teacherId).SingleOrDefaultAsync(a => a.Id == attemptId, ct);
                if (attempt is null)
                {
                    return Error.NotFound(ErrorCodes.AttemptNotFound, "Không tìm thấy lượt thi.");
                }

                if (options.Value.EffectiveMode() == EmailMode.Off)
                {
                    return Error.Business(ErrorCodes.EmailNotEnabled, "Hệ thống chưa bật gửi email.");
                }

                var emails = await db.SubmissionEmails.Where(e => e.AttemptId == attemptId).ToListAsync(ct);
                if (!attempt.IsFinished || !emails.Exists(e => e.CanResend))
                {
                    return Error.Business(ErrorCodes.EmailResendNotAllowed, "Chỉ gửi lại được email lỗi hoặc chưa gửi của lượt thi đã nộp.");
                }

                var recipients = await FindRecipientsAsync(attempt.ExamId, attempt.UserId, ct);
                if (recipients.Count == 0)
                {
                    return Error.Business(ErrorCodes.EmailNoRecipient, "Lớp của học sinh chưa có giáo viên chủ nhiệm đang hoạt động.");
                }

                var queued = 0;
                foreach (var recipientId in recipients)
                {
                    var existing = emails.Find(e => e.RecipientUserId == recipientId);
                    if (existing is null)
                    {
                        db.SubmissionEmails.Add(SubmissionEmail.For(attemptId, recipientId, Now));
                        queued++;
                    }
                    else if (existing.CanResend)
                    {
                        existing.Requeue(Now);
                        queued++;
                    }
                }

                if (queued == 0)
                {
                    return Error.Business(ErrorCodes.EmailResendNotAllowed, "Mọi giáo viên chủ nhiệm đã nhận hoặc đang chờ gửi.");
                }

                // Người không còn là chủ nhiệm: thôi báo lỗi cho dòng cũ
                emails.Where(e => e.Status == SubmissionEmailStatus.Failed && !recipients.Contains(e.RecipientUserId!.Value)).ToList()
                    .ForEach(e => e.MarkSkipped(SubmissionEmail.RecipientReplacedCode));

                audit.Write(AuditActions.SubmissionEmailResent, nameof(ExamAttempt), attemptId, newValue: new { Queued = queued });
                await db.SaveChangesAsync(ct);
                return new SubmissionEmailResendDto(SubmissionEmailStatus.Pending, queued);
            },
            ct);
    }
}
