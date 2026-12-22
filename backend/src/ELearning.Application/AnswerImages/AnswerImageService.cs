using System.Security.Cryptography;
using ELearning.Application.Attempts;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Application.Media;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.AnswerImages;

/// <summary>File ảnh bài làm trong thư mục <c>answers/</c> của kho ảnh, đặt tên ngẫu nhiên (D-80).</summary>
public interface IAnswerImageStore
{
    Task SaveAsync(string storageKey, ReadOnlyMemory<byte> content, CancellationToken ct);

    /// <summary>Mở file để đọc; null nếu không có trên đĩa.</summary>
    Stream? OpenRead(string storageKey);

    /// <summary>Xóa file; không có file hoặc không xóa được thì chỉ ghi cảnh báo (dữ liệu trong DB đã xóa rồi).</summary>
    void Delete(string storageKey);
}

public sealed record ReorderAnswerImagesRequest(IReadOnlyList<Guid>? ImageIds);

public sealed record AnswerImageContent(Stream Content, string ContentType);

/// <summary>Ảnh bài làm câu tự luận (D-80, docs/02-nghiep-vu.md mục 2.3).</summary>
public interface IAnswerImageService
{
    Task<Result<IReadOnlyList<AnswerImageDto>>> UploadAsync(Guid userId, Guid attemptId, Guid questionId, Stream content, CancellationToken ct);

    Task<Result<IReadOnlyList<AnswerImageDto>>> DeleteAsync(Guid userId, Guid attemptId, Guid questionId, Guid imageId, CancellationToken ct);

    Task<Result<IReadOnlyList<AnswerImageDto>>> ReorderAsync(
        Guid userId, Guid attemptId, Guid questionId, ReorderAnswerImagesRequest request, CancellationToken ct);

    /// <summary>Mở ảnh theo URL đã ký; sai chữ ký, hết hạn hay không có ảnh đều là NotFound.</summary>
    Task<Result<AnswerImageContent>> OpenAsync(Guid id, long expires, string? signature, CancellationToken ct);
}

internal sealed class AnswerImageService(
    IAppDbContext db,
    IAttemptFinalizer finalizer,
    IAnswerImageStore store,
    AnswerImageLinks links,
    ICurrentUser currentUser,
    TimeProvider time,
    IOptions<ExamOptions> examOptions) : IAnswerImageService
{
    private static readonly Error AttemptNotFound = Error.NotFound(ErrorCodes.AttemptNotFound, "Không tìm thấy lượt thi.");
    private static readonly Error ImageNotFound = Error.NotFound(ErrorCodes.MediaNotFound, "Không tìm thấy ảnh.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<Result<IReadOnlyList<AnswerImageDto>>> UploadAsync(
        Guid userId, Guid attemptId, Guid questionId, Stream content, CancellationToken ct)
    {
        // Kiểm tra quyền và loại câu trước khi đọc / ghi file; mọi điều kiện được kiểm tra lại khi đã khóa lượt thi
        if (await CheckQuestionAsync(userId, attemptId, questionId, ct) is { } denied)
        {
            return denied;
        }

        var bytes = await ReadAtMostAsync(content, AttemptAnswerImage.MaxBytes + 1, ct);
        if (bytes.Length == 0)
        {
            return Error.Validation(ErrorCodes.MediaFileRequired, "Vui lòng chọn file ảnh.", "file");
        }

        if (bytes.Length > AttemptAnswerImage.MaxBytes)
        {
            return Error.Validation(
                ErrorCodes.MediaTooLarge, $"Mỗi ảnh tối đa {AttemptAnswerImage.MaxBytes / 1024 / 1024} MB.", "file");
        }

        // Nhận diện theo nội dung file, không tin phần mở rộng hay Content-Type client gửi
        if (MediaTypes.Detect(bytes) is not { } contentType || !AttemptAnswerImage.AllowedContentTypes.Contains(contentType))
        {
            return Error.Validation(ErrorCodes.MediaTypeNotAllowed, "Chỉ nhận ảnh JPG hoặc PNG.", "file");
        }

        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(AttemptAnswerImage.StorageKeyLength / 2));
        await store.SaveAsync(key, bytes, ct);
        var saved = false;
        try
        {
            var result = await ChangeAsync(
                userId, attemptId, questionId,
                (answer, images) =>
                {
                    if (images.Count >= AttemptAnswerImage.MaxPerAnswer)
                    {
                        return Error.Validation(
                            ErrorCodes.TooManyAnswerImages, $"Mỗi câu tối đa {AttemptAnswerImage.MaxPerAnswer} ảnh.", "file");
                    }

                    var image = new AttemptAnswerImage(answer.Id, images.Count + 1, key, contentType, bytes.Length, Now);
                    db.AttemptAnswerImages.Add(image);
                    images.Add(image);
                    return null;
                },
                ct);
            saved = result.IsSuccess;
            return result;
        }
        finally
        {
            if (!saved)
            {
                store.Delete(key);
            }
        }
    }

    public async Task<Result<IReadOnlyList<AnswerImageDto>>> DeleteAsync(
        Guid userId, Guid attemptId, Guid questionId, Guid imageId, CancellationToken ct)
    {
        string? removedKey = null;
        var result = await ChangeAsync(
            userId, attemptId, questionId,
            (_, images) =>
            {
                var image = images.Find(i => i.Id == imageId);
                if (image is null)
                {
                    return ImageNotFound;
                }

                db.AttemptAnswerImages.Remove(image);
                images.Remove(image);
                removedKey = image.StorageKey;
                return null;
            },
            ct);

        // Xóa file sau khi đã commit: xóa trước mà transaction hỏng thì mất ảnh của học viên
        if (result.IsSuccess && removedKey is not null)
        {
            store.Delete(removedKey);
        }

        return result;
    }

    public async Task<Result<IReadOnlyList<AnswerImageDto>>> ReorderAsync(
        Guid userId, Guid attemptId, Guid questionId, ReorderAnswerImagesRequest request, CancellationToken ct)
    {
        var order = request.ImageIds ?? [];
        return await ChangeAsync(
            userId, attemptId, questionId,
            (_, images) =>
            {
                if (order.Count != images.Count || order.Distinct().Count() != order.Count || !order.All(id => images.Exists(i => i.Id == id)))
                {
                    return Error.Validation(
                        ErrorCodes.ValidationFailed, "Danh sách sắp xếp phải gồm đúng và đủ các ảnh của câu.", "imageIds");
                }

                images.Sort((a, b) => IndexOf(order, a.Id).CompareTo(IndexOf(order, b.Id)));
                return null;
            },
            ct);
    }

    public async Task<Result<AnswerImageContent>> OpenAsync(Guid id, long expires, string? signature, CancellationToken ct)
    {
        if (!links.Verify(id, expires, signature))
        {
            return ImageNotFound;
        }

        var image = await db.AttemptAnswerImages.AsNoTracking()
            .Where(i => i.Id == id).Select(i => new { i.StorageKey, i.ContentType }).SingleOrDefaultAsync(ct);
        var stream = image is null ? null : store.OpenRead(image.StorageKey);
        return stream is null ? ImageNotFound : new AnswerImageContent(stream, image!.ContentType);
    }

    /// <summary>
    /// Sửa danh sách ảnh của một câu trong khóa lượt thi (như lưu đáp án, D-21): hai yêu cầu cùng lúc không vượt được giới hạn
    /// và không đụng tới bài đã nộp. <paramref name="change"/> trả lỗi thì không lưu gì.
    /// </summary>
    private async Task<Result<IReadOnlyList<AnswerImageDto>>> ChangeAsync(
        Guid userId, Guid attemptId, Guid questionId, Func<AttemptAnswer, List<AttemptAnswerImage>, Error?> change, CancellationToken ct) =>
        await db.InTransactionAsync<Result<IReadOnlyList<AnswerImageDto>>>(
            async () =>
            {
                db.ChangeTracker.Clear();
                var attempt = await finalizer.LoadForUpdateAsync(attemptId, ct);
                var question = attempt?.Questions.FirstOrDefault(q => q.Id == questionId);
                if (attempt is null || attempt.UserId != userId || question is null)
                {
                    return AttemptNotFound;
                }

                if (!attempt.IsInProgress)
                {
                    return Error.Conflict(ErrorCodes.AttemptNotInProgress, "Lượt thi đã kết thúc.");
                }

                if (attempt.IsExpired(Now, TimeSpan.FromSeconds(examOptions.Value.SubmitGraceSeconds)))
                {
                    // Quá ân hạn: nộp luôn trong request này, như khi lưu đáp án (docs/02-nghiep-vu.md mục 6.5)
                    await finalizer.FinalizeLockedAsync(attempt, SubmitReason.TimeExpired, currentUser.IpAddress, ct);
                    await db.SaveChangesAsync(ct);
                    return Error.Business(ErrorCodes.AttemptExpired, "Lượt thi đã hết giờ và đã được tự động nộp.");
                }

                var images = await db.AttemptAnswerImages.Where(i => i.AttemptAnswerId == question.Answer.Id)
                    .OrderBy(i => i.DisplayOrder).ThenBy(i => i.CreatedAt)
                    .ToListAsync(ct);
                if (change(question.Answer, images) is { } error)
                {
                    return error;
                }

                for (var i = 0; i < images.Count; i++)
                {
                    images[i].MoveTo(i + 1);
                }

                question.Answer.SetImageCount(images.Count, Now);
                await db.SaveChangesAsync(ct);
                return images.ConvertAll(i => new AnswerImageDto(i.Id, links.Url(i.Id), i.SizeBytes, i.DisplayOrder));
            },
            ct);

    /// <summary>Lượt của người khác hoặc câu không thuộc lượt → 404; câu không phải tự luận → 400.</summary>
    private async Task<Error?> CheckQuestionAsync(Guid userId, Guid attemptId, Guid questionId, CancellationToken ct)
    {
        var type = await db.AttemptQuestions.AsNoTracking()
            .Where(q => q.Id == questionId && q.AttemptId == attemptId && db.ExamAttempts.Any(a => a.Id == attemptId && a.UserId == userId))
            .Join(db.ExamQuestions, q => q.ExamQuestionId, e => e.Id, (_, e) => (QuestionType?)e.QuestionType)
            .SingleOrDefaultAsync(ct);
        return type switch
        {
            null => AttemptNotFound,
            QuestionType.Essay => null,
            _ => Error.Validation(ErrorCodes.InvalidAnswerShape, "Chỉ câu tự luận mới đính kèm được ảnh bài làm.", "file"),
        };
    }

    private static int IndexOf(IReadOnlyList<Guid> ids, Guid id)
    {
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return i;
            }
        }

        return -1;
    }

    private static async Task<byte[]> ReadAtMostAsync(Stream content, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while (buffer.Length < limit && (read = await content.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, limit - buffer.Length)), ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
