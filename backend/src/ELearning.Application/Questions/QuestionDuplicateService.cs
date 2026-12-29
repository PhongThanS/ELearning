using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Enums;
using ELearning.Domain.Media;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Questions;

public interface IQuestionDuplicateService
{
    /// <summary>
    /// Các câu trong kho giống câu đang soạn. Nội dung chưa hợp lệ thì trả rỗng, để API lưu báo lỗi. Không ghi gì.
    /// </summary>
    /// <param name="questionId">Câu đang sửa, được bỏ qua khi so; null khi thêm câu mới.</param>
    Task<Result<DuplicateCheckResult>> CheckAsync(QuestionInput input, Guid? questionId, CancellationToken ct);

    /// <summary>So các câu của một file với kho và với các câu đứng trước trong file. Không ghi gì.</summary>
    /// <param name="candidates">Các câu hợp lệ, theo thứ tự trong file.</param>
    /// <param name="pendingImageHashes">SHA-256 (hex) của ảnh chờ tải, theo tên <c>pending-…</c>.</param>
    Task<FileDuplicateReport> CheckFileAsync(
        IReadOnlyList<DuplicateCandidate> candidates, IReadOnlyDictionary<string, string>? pendingImageHashes, CancellationToken ct);
}

public interface IQuestionFingerprintService
{
    /// <summary>Tính dữ liệu so trùng cho một lô câu chưa có hoặc có theo quy tắc cũ; trả số câu đã tính.</summary>
    Task<int> BackfillAsync(int batchSize, CancellationToken ct);
}

/// <summary>Tìm câu trùng khi thêm câu (docs/02-nghiep-vu.md mục 1.7, D-104). Chỉ cảnh báo, không chặn lưu hay nhập.</summary>
internal sealed class QuestionDuplicateService(IAppDbContext db, IValidator<QuestionInput> validator)
    : IQuestionDuplicateService, IQuestionFingerprintService
{
    private const int MaxMatches = 5;
    private const string PendingScheme = "media:";

    public async Task<Result<DuplicateCheckResult>> CheckAsync(QuestionInput input, Guid? questionId, CancellationToken ct)
    {
        if (questionId is { } id && !await db.Questions.AnyAsync(q => q.Id == id, ct))
        {
            return Error.NotFound(ErrorCodes.QuestionNotFound, "Không tìm thấy câu hỏi.");
        }

        var ready = await IsReadyAsync(ct);
        if ((await validator.ValidateToErrorsAsync(input, ct)).Count > 0)
        {
            return new DuplicateCheckResult(ready, 0, []);
        }

        var keys = QuestionContentKeys.Compute(QuestionService.ToData(input));
        var groupId = questionId is null ? null : await db.Questions.Where(q => q.Id == questionId).Select(q => q.VariantGroupId).SingleOrDefaultAsync(ct);
        var bank = await FindInBankAsync([keys], questionId, groupId, ct);
        var matches = Merge(bank[0], new Found());
        return new DuplicateCheckResult(ready, matches.Total, matches.Items);
    }

    public async Task<FileDuplicateReport> CheckFileAsync(
        IReadOnlyList<DuplicateCandidate> candidates, IReadOnlyDictionary<string, string>? pendingImageHashes, CancellationToken ct)
    {
        var ready = await IsReadyAsync(ct);
        if (candidates.Count == 0)
        {
            return new FileDuplicateReport(ready, new Dictionary<int, DuplicateMatches>());
        }

        var resolveImage = await PendingImageResolverAsync(candidates, pendingImageHashes, ct);
        var keys = candidates.Select(c => QuestionContentKeys.Compute(QuestionService.ToData(c.Input), resolveImage)).ToList();
        var bank = await FindInBankAsync(keys, excludedId: null, excludedGroupId: null, ct);
        var file = FindInFile(candidates, keys);

        var matches = new Dictionary<int, DuplicateMatches>();
        for (var i = 0; i < candidates.Count; i++)
        {
            if (Merge(bank[i], file[i]) is { Total: > 0 } found)
            {
                matches[candidates[i].FileIndex] = found;
            }
        }

        return new FileDuplicateReport(ready, matches);
    }

    public Task<int> BackfillAsync(int batchSize, CancellationToken ct) =>
        db.InTransactionAsync(
            async () =>
            {
                if (await IsReadyAsync(ct))
                {
                    return 0;
                }

                // Khóa câu để không ghi đè dữ liệu của người đang sửa (UpdateAsync khóa cùng dòng); câu đang bị khóa để lượt sau
                var ids = await db.Database.SqlQuery<Guid>($"""
                    SELECT q."Id" AS "Value" FROM "Questions" q
                    WHERE NOT EXISTS (
                        SELECT 1 FROM "QuestionFingerprints" f
                        WHERE f."QuestionId" = q."Id" AND f."RuleVersion" = {QuestionFingerprint.CurrentRuleVersion})
                    ORDER BY q."Id"
                    LIMIT {batchSize}
                    FOR SHARE OF q SKIP LOCKED
                    """).ToListAsync(ct);
                if (ids.Count == 0)
                {
                    return 0;
                }

                var questions = await db.Questions
                    .Include(q => q.Fingerprint)
                    .Include(q => q.Options)
                    .Include(q => q.AcceptedAnswers)
                    .AsSplitQuery()
                    .Where(q => ids.Contains(q.Id))
                    .ToListAsync(ct);
                var restamped = new List<(Guid Id, Guid Old, Guid New)>();
                foreach (var question in questions)
                {
                    var oldStamp = question.Fingerprint?.StampHash;
                    // Chỉ dòng QuestionFingerprints thay đổi, Question giữ nguyên RowVersion và UpdatedAt
                    question.RefreshFingerprint();
                    if (oldStamp is { } old && old != question.Fingerprint!.StampHash)
                    {
                        restamped.Add((question.Id, old, question.Fingerprint.StampHash));
                    }
                }

                await db.SaveChangesAsync(ct);
                await CarryOverDismissalsAsync(restamped, ct);
                return ids.Count;
            },
            ct);

    /// <summary>
    /// Dấu nội dung đổi vì đổi quy tắc chứ không phải vì câu được sửa: quyết định "không trùng" còn hiệu lực phải theo dấu mới,
    /// nếu không người soạn phải đánh dấu lại cả kho (D-105).
    /// </summary>
    private async Task CarryOverDismissalsAsync(List<(Guid Id, Guid Old, Guid New)> restamped, CancellationToken ct)
    {
        if (restamped.Count == 0)
        {
            return;
        }

        var ids = restamped.Select(r => r.Id).ToArray();
        var before = restamped.Select(r => r.Old).ToArray();
        var after = restamped.Select(r => r.New).ToArray();
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "QuestionPairs" p SET "LeftStamp" = n."New" FROM unnest({ids}, {before}, {after}) AS n("Id", "Old", "New")
            WHERE p."LeftQuestionId" = n."Id" AND p."LeftStamp" = n."Old"
            """, ct);
        await db.Database.ExecuteSqlAsync($"""
            UPDATE "QuestionPairs" p SET "RightStamp" = n."New" FROM unnest({ids}, {before}, {after}) AS n("Id", "Old", "New")
            WHERE p."RightQuestionId" = n."Id" AND p."RightStamp" = n."Old"
            """, ct);
    }

    /// <summary>
    /// Mọi câu đã có dữ liệu so trùng theo quy tắc hiện tại. So hai phép đếm (khóa ngoại bảo đảm không có dòng thừa) thay vì
    /// NOT EXISTS: ngay sau khi tính bù, bảng chưa có thống kê nên PostgreSQL chọn cách nối mất vài giây với 10.000 câu.
    /// </summary>
    private Task<bool> IsReadyAsync(CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""
            SELECT (SELECT COUNT(*) FROM "QuestionFingerprints" WHERE "RuleVersion" = {QuestionFingerprint.CurrentRuleVersion})
                = (SELECT COUNT(*) FROM "Questions") AS "Value"
            """).SingleAsync(ct);

    // ------------------------------------------------------------------ So với kho

    /// <summary>
    /// Mỗi câu cần xét lấy tối đa <see cref="MaxMatches"/> câu giống nhất kèm tổng số, trong một truy vấn cho cả file.
    /// Bỏ qua câu đang sửa, câu cùng nhóm biến thể và cặp đã đánh dấu "không trùng" mà nội dung hai câu vẫn như lúc đánh dấu.
    /// </summary>
    private async Task<Found[]> FindInBankAsync(List<QuestionContentKeys> keys, Guid? excludedId, Guid? excludedGroupId, CancellationToken ct)
    {
        var index = Enumerable.Range(0, keys.Count).ToArray();
        var text = keys.Select(k => k.TextHash).ToArray();
        var content = keys.Select(k => k.ContentHash).ToArray();
        var folded = keys.Select(k => k.FoldedTextHash).ToArray();
        var stem = keys.Select(k => k.StemHash).ToArray();
        var form = keys.Select(k => k.FormHash).ToArray();
        // Phương án có hình chưa rõ thì chưa so được đáp án
        var answer = keys.Select(k => k.HasUnknownOptionImage ? Guid.Empty : k.AnswerHash).ToArray();
        var imageCount = keys.Select(k => k.ImageCount).ToArray();
        var image = keys.Select(k => k.ImageHash).ToArray();
        var unknownImage = keys.Select(k => k.HasUnknownImage).ToArray();
        var stamp = keys.Select(k => k.StampHash).ToArray();
        var excluded = excludedId ?? Guid.Empty;
        var excludedGroup = excludedGroupId ?? Guid.Empty;

        var rows = await db.Database.SqlQuery<BankRow>($"""
            SELECT c."Index", m.*
            FROM unnest({index}, {text}, {folded}, {content}, {stem}, {form}, {answer}, {imageCount}, {image}, {unknownImage}, {stamp})
                AS c("Index", "TextHash", "FoldedTextHash", "ContentHash", "StemHash", "FormHash", "AnswerHash", "ImageCount", "ImageHash", "UnknownImage", "StampHash")
            CROSS JOIN LATERAL (
                SELECT q."Id" AS "QuestionId", q."Code", q."IsActive", x."Rank", x."ImageCount", x."ImageHash",
                    (COUNT(*) OVER ())::int AS "Total"
                FROM (
                    SELECT f."QuestionId", f."ImageCount", f."ImageHash", f."StampHash",
                        CASE WHEN c."AnswerHash" = {Guid.Empty} OR f."AnswerHash" = c."AnswerHash"
                            THEN {(int)QuestionMatchKind.Exact} ELSE {(int)QuestionMatchKind.AnswerConflict} END AS "Rank"
                    FROM "QuestionFingerprints" f
                    WHERE f."TextHash" = c."TextHash" AND f."RuleVersion" = {QuestionFingerprint.CurrentRuleVersion}
                        AND CASE WHEN c."UnknownImage" THEN f."ImageCount" = c."ImageCount" ELSE f."ContentHash" = c."ContentHash" END
                    UNION ALL
                    SELECT f."QuestionId", f."ImageCount", f."ImageHash", f."StampHash", {(int)QuestionMatchKind.CaseOnly}
                    FROM "QuestionFingerprints" f
                    WHERE f."FoldedTextHash" = c."FoldedTextHash" AND f."TextHash" <> c."TextHash"
                        AND f."RuleVersion" = {QuestionFingerprint.CurrentRuleVersion}
                        AND f."ImageCount" = c."ImageCount" AND (c."UnknownImage" OR f."ImageHash" IS NOT DISTINCT FROM c."ImageHash")
                    UNION ALL
                    SELECT f."QuestionId", f."ImageCount", f."ImageHash", f."StampHash", {(int)QuestionMatchKind.SameForm}
                    FROM "QuestionFingerprints" f
                    WHERE f."FormHash" = c."FormHash" AND f."StemHash" <> c."StemHash"
                        AND f."RuleVersion" = {QuestionFingerprint.CurrentRuleVersion}
                ) x
                JOIN "Questions" q ON q."Id" = x."QuestionId"
                WHERE q."Id" <> {excluded} AND q."VariantGroupId" IS DISTINCT FROM {excludedGroup}
                    AND NOT EXISTS (
                        SELECT 1 FROM "QuestionPairs" p
                        WHERE p."LeftQuestionId" = LEAST(q."Id", {excluded}) AND p."RightQuestionId" = GREATEST(q."Id", {excluded})
                            AND p."LeftStamp" = CASE WHEN p."LeftQuestionId" = q."Id" THEN x."StampHash" ELSE c."StampHash" END
                            AND p."RightStamp" = CASE WHEN p."RightQuestionId" = q."Id" THEN x."StampHash" ELSE c."StampHash" END)
                ORDER BY x."Rank", q."IsActive" DESC, q."Code"
                LIMIT {MaxMatches}
            ) m
            """).ToListAsync(ct);

        var found = NewFound(keys.Count);
        foreach (var row in rows)
        {
            var kind = (QuestionMatchKind)row.Rank;
            var imageCheck = CompareImages(keys[row.Index], row.ImageCount, row.ImageHash, otherUnknown: false);
            found[row.Index].Total = row.Total;
            found[row.Index].Items.Add(new QuestionMatch(QuestionMatchSource.Bank, row.QuestionId, row.Code, row.IsActive, null, kind, imageCheck));
        }

        return found;
    }

    /// <summary>Một dòng của truy vấn so với kho; <c>Rank</c> là số của <see cref="QuestionMatchKind"/>.</summary>
    private sealed record BankRow(int Index, Guid QuestionId, string Code, bool IsActive, int Rank, int ImageCount, Guid? ImageHash, int Total);

    // ------------------------------------------------------------------ So trong file

    /// <summary>Câu sau được báo giống câu trước, không báo hai chiều.</summary>
    private static Found[] FindInFile(IReadOnlyList<DuplicateCandidate> candidates, List<QuestionContentKeys> keys)
    {
        var found = NewFound(keys.Count);
        var byText = new Dictionary<Guid, List<int>>();
        var byForm = new Dictionary<Guid, List<int>>();
        for (var i = 0; i < keys.Count; i++)
        {
            foreach (var j in EarlierWith(byText, keys[i].FoldedTextHash, i))
            {
                if (CompareContent(keys[i], keys[j]) is { } kind)
                {
                    Add(i, j, kind);
                }
            }

            foreach (var j in EarlierWith(byForm, keys[i].FormHash, i).Where(j => keys[j].StemHash != keys[i].StemHash))
            {
                Add(i, j, QuestionMatchKind.SameForm);
            }
        }

        return found;

        void Add(int i, int j, QuestionMatchKind kind)
        {
            var imageCheck = CompareImages(keys[i], keys[j].ImageCount, keys[j].ImageHash, keys[j].HasUnknownImage);
            found[i].Total++;
            found[i].Items.Add(new QuestionMatch(QuestionMatchSource.File, null, null, null, candidates[j].FileIndex, kind, imageCheck));
        }
    }

    /// <summary>Các câu trước đó có cùng mã băm, rồi ghi thêm câu này vào danh sách.</summary>
    private static List<int> EarlierWith(Dictionary<Guid, List<int>> groups, Guid hash, int index)
    {
        if (!groups.TryGetValue(hash, out var group))
        {
            groups[hash] = group = [];
        }

        var earlier = group.ToList();
        group.Add(index);
        return earlier;
    }

    /// <summary>Hai câu của file đã giống đề và phương án khi bỏ qua hoa thường; null nếu chắc chắn khác hình.</summary>
    private static QuestionMatchKind? CompareContent(QuestionContentKeys a, QuestionContentKeys b)
    {
        var maybeSameImages = (a.HasUnknownImage || b.HasUnknownImage) && a.ImageCount == b.ImageCount;
        if (a.TextHash != b.TextHash)
        {
            return maybeSameImages || (a.ImageCount == b.ImageCount && a.ImageHash == b.ImageHash) ? QuestionMatchKind.CaseOnly : null;
        }

        var sameContent = a.ContentHash == b.ContentHash;
        if (!sameContent && !maybeSameImages)
        {
            return null;
        }

        var answersComparable = sameContent || !(a.HasUnknownOptionImage || b.HasUnknownOptionImage);
        return answersComparable && a.AnswerHash != b.AnswerHash ? QuestionMatchKind.AnswerConflict : QuestionMatchKind.Exact;
    }

    private static QuestionImageCheck CompareImages(QuestionContentKeys a, int otherCount, Guid? otherHash, bool otherUnknown)
    {
        if (a.ImageCount != otherCount)
        {
            return QuestionImageCheck.Different;
        }

        if (a.ImageCount == 0)
        {
            return QuestionImageCheck.None;
        }

        if (a.ImageHash == otherHash)
        {
            return QuestionImageCheck.Same;
        }

        return a.HasUnknownImage || otherUnknown ? QuestionImageCheck.Unknown : QuestionImageCheck.Different;
    }

    // ------------------------------------------------------------------ Gộp kết quả

    private sealed class Found
    {
        public int Total { get; set; }

        public List<QuestionMatch> Items { get; } = [];
    }

    private static Found[] NewFound(int count) => Enumerable.Range(0, count).Select(_ => new Found()).ToArray();

    /// <summary>Loại cần xem trước lên đầu; trong một loại: câu đang bật, câu trong file, câu đang tắt.</summary>
    private static DuplicateMatches Merge(Found bank, Found file) => new(
        bank.Total + file.Total,
        bank.Items.Concat(file.Items)
            .OrderBy(m => m.Kind)
            .ThenBy(m => m.IsActive switch { true => 0, null => 1, false => 2 })
            .ThenBy(m => m.Code, StringComparer.Ordinal)
            .ThenBy(m => m.FileIndex)
            .Take(MaxMatches)
            .ToList());

    // ------------------------------------------------------------------ Ảnh chờ tải

    /// <summary>
    /// Ảnh chờ có mã băm: đã có trong kho thì so bằng mã ảnh thật, chưa có thì chắc chắn khác mọi ảnh của kho. Ảnh không có
    /// mã băm hoặc chưa đính kèm thì chưa so được, trừ khi hai câu của file cùng ghi một tên.
    /// </summary>
    private async Task<Func<string, QuestionImageKey>> PendingImageResolverAsync(
        IReadOnlyList<DuplicateCandidate> candidates, IReadOnlyDictionary<string, string>? pendingImageHashes, CancellationToken ct)
    {
        if (pendingImageHashes is not { Count: > 0 })
        {
            return QuestionContentKeys.ResolveStoredImage;
        }

        var sent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, hash) in pendingImageHashes)
        {
            if (hash is { Length: MediaFile.Sha256Length } && hash.All(char.IsAsciiHexDigit))
            {
                sent[PendingScheme + name] = hash.ToLowerInvariant();
            }
        }

        // Chỉ tra các ảnh thật sự có trong file, không theo số lượng client gửi
        var used = candidates.SelectMany(c => QuestionService.MediaTexts(c.Input))
            .SelectMany(ExamMarkdownParser.ImageRefs)
            .Select(image => sent.GetValueOrDefault(image.Target))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var stored = await db.MediaFiles.AsNoTracking()
            .Where(m => used.Contains(m.Sha256))
            .ToDictionaryAsync(m => m.Sha256, m => m.Id, StringComparer.Ordinal, ct);

        return target => !sent.TryGetValue(target, out var hash)
            ? QuestionContentKeys.ResolveStoredImage(target)
            : stored.TryGetValue(hash, out var id)
                ? QuestionContentKeys.StoredImage(id)
                : new QuestionImageKey("sha256:" + hash, IsKnown: true);
    }
}
