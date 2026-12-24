using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Application.Users;
using ELearning.Domain.Attempts;
using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>Ghi điểm kèm ảnh đã chữa và hiển thị ảnh đã chữa (D-95; 01c AC-08, 12, 14, 15, 17 tới 20).</summary>
[Collection(ApiCollection.Name)]
public class GradedImageTests(ApiFactory factory)
{
    private sealed record GradeResult(decimal TotalScore, decimal MaxScore, decimal Percentage, bool? Passed, int PendingManualCount);

    private sealed record QueueItem(
        Guid AttemptId, Guid AttemptQuestionId, decimal? ManualScore, string? ManualComment, string? ManualGradedAt, List<AnswerImage> Images,
        List<AnswerImage> GradedImages);

    private sealed record StudentResult(decimal? TotalScore, bool PendingManualGrading, List<Review>? Questions);

    private sealed record Review(Guid Id, string? ManualComment, List<AnswerImage> Images, List<AnswerImage> GradedImages);

    private sealed record AdminDetail(List<AdminAnswer> Answers);

    private sealed record AdminAnswer(Guid AttemptQuestionId, List<AnswerImage> GradedImages);

    private sealed record Submitted(AttemptTestKit Kit, ExamDetail Exam, HttpClient Student, Guid StudentId, Guid AttemptId, List<Guid> Essays);

    private string FolderPath => Path.Combine(factory.MediaRoot, "answers");

    private int FileCount => Directory.Exists(FolderPath) ? Directory.GetFiles(FolderPath).Length : 0;

    /// <summary>Học sinh nộp mỗi câu tự luận một ảnh.</summary>
    private async Task<Submitted> SubmitAsync(string reviewPolicy = "AFTER_SUBMIT", int essays = 1)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(
            reviewPolicy: reviewPolicy, questions: [.. Enumerable.Range(1, essays).Select(i => EssaySubmissionKit.Essay($"Bài {i}", 2))]);
        return await SubmitAsync(kit, exam);
    }

    private static async Task<Submitted> SubmitAsync(AttemptTestKit kit, ExamDetail exam)
    {
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var ids = attempt.Questions.OrderBy(q => q.Order).Select(q => q.Id).ToList();
        foreach (var id in ids)
        {
            (await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, id, EssaySubmissionKit.Jpeg())).Response.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        (await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        return new Submitted(kit, exam, student, studentId, attempt.AttemptId, ids);
    }

    private static string GradeUrl(Guid attemptId, Guid questionId) => $"/api/admin/attempts/{attemptId}/questions/{questionId}/manual-grade";

    private static async Task<(HttpStatusCode Status, Envelope<GradeResult> Body)> PostAsync(
        HttpClient client, Guid attemptId, Guid questionId, string? score, string? comment = null, string? expected = null,
        (int Page, byte[] Content)[]? images = null, int[]? pages = null)
    {
        using var form = new MultipartFormDataContent();
        void Add(string name, string? value)
        {
            if (value is not null)
            {
                form.Add(new StringContent(value), name);
            }
        }

        Add("score", score);
        Add("comment", comment);
        Add("expectedGradedAt", expected);
        foreach (var (_, content) in images ?? [])
        {
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(file, "images", "../../trang.jpg");
        }

        foreach (var page in pages ?? (images ?? []).Select(i => i.Page))
        {
            Add("pages", page.ToString(CultureInfo.InvariantCulture));
        }

        var response = await client.PostAsync($"{GradeUrl(attemptId, questionId)}/with-images", form);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? null! : JsonSerializer.Deserialize<Envelope<GradeResult>>(text, ApiClientExtensions.Json)!);
    }

    private static Task<(HttpStatusCode Status, Envelope<GradeResult> Body)> PostAsync(
        Submitted s, string? score, string? comment = null, string? expected = null, params (int Page, byte[] Content)[] images) =>
        PostAsync(s.Kit.Admin, s.AttemptId, s.Essays[0], score, comment, expected, images);

    private static async Task GradeByHandAsync(Submitted s, decimal score, int essay = 0) =>
        (await s.Kit.Admin.PostJsonAsync<object>(GradeUrl(s.AttemptId, s.Essays[essay]), new { score, comment = "tay" }))
            .Response.StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task<QueueItem> ItemAsync(Submitted s, int essay = 0) =>
        (await s.Kit.Admin.GetJsonAsync<Paged<QueueItem>>($"/api/admin/exams/{s.Exam.Id}/manual-grading?status=ALL&userId={s.StudentId}"))
            .Body.Data!.Items.Single(i => i.AttemptQuestionId == s.Essays[essay]);

    private static async Task<(string Json, StudentResult Result)> ResultAsync(Submitted s)
    {
        var json = await (await s.Student.GetAsync($"/api/student/attempts/{s.AttemptId}/result")).Content.ReadAsStringAsync();
        return (json, JsonSerializer.Deserialize<Envelope<StudentResult>>(json, ApiClientExtensions.Json)!.Data!);
    }

    private async Task<T> DbAsync<T>(Func<ELearningDbContext, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ELearningDbContext>());
    }

    private Task<List<AttemptAnswerGradedImage>> StoredAsync(Submitted s) => DbAsync(db => (
        from i in db.AttemptAnswerGradedImages.AsNoTracking()
        join a in db.AttemptAnswers on i.AttemptAnswerId equals a.Id
        where s.Essays.Contains(a.AttemptQuestionId)
        orderby i.CreatedAt, i.PageNumber
        select i).ToListAsync());

    // ----- Ghi điểm -----

    [Theory]
    [InlineData("1.25")]
    [InlineData("1,25")]
    public async Task Import_saves_score_comment_and_images_like_grading_by_hand(string score)
    {
        var s = await SubmitAsync();
        var byHand = await SubmitAsync(s.Kit, s.Exam);
        var (_, manual) = await s.Kit.Admin.PostJsonAsync<GradeResult>(GradeUrl(byHand.AttemptId, byHand.Essays[0]), new { score = 1.25m, comment = "Thiếu nghiệm" });
        var original = (await ItemAsync(s)).Images;

        var (status, body) = await PostAsync(s, score, "Thiếu nghiệm", null, (3, EssaySubmissionKit.Jpeg(3000)), (1, EssaySubmissionKit.Png));

        status.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Message)));
        body.Data.Should().Be(manual.Data, "tổng điểm và trạng thái giống hệt chấm tay");
        var item = await ItemAsync(s);
        (item.ManualScore, item.ManualComment).Should().Be((1.25m, "Thiếu nghiệm"));
        item.GradedImages.Select(i => (i.Order, i.SizeBytes)).Should().Equal((1, EssaySubmissionKit.Png.Length), (3, 3000));
        item.Images.Select(i => i.Id).Should().Equal(original.Select(i => i.Id), "ảnh gốc không đổi");
        (await (await factory.CreateHttpsClient().GetAsync(item.GradedImages[0].Url)).Content.ReadAsByteArrayAsync()).Should().Equal(EssaySubmissionKit.Png);
        (await factory.CreateHttpsClient().GetAsync(item.GradedImages[0].Url[..^2] + "xx")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var (_, detail) = await s.Kit.Admin.GetJsonAsync<AdminDetail>($"/api/admin/attempts/{s.AttemptId}");
        detail.Data!.Answers.Single().GradedImages.Select(i => i.Id).Should().Equal(item.GradedImages.Select(i => i.Id));

        var attemptId = s.AttemptId.ToString();
        var log = await DbAsync(db => db.AuditLogs.SingleAsync(l => l.Action == "ANSWER_MANUALLY_GRADED" && l.NewValue!.Contains(attemptId)));
        log.NewValue.Should().Contain("\"source\":\"IMPORT\"").And.Contain("\"imageCount\":2");
        log.UserId.Should().NotBeNull("người chấm là người bấm xác nhận");
    }

    [Fact]
    public async Task Grade_changed_since_the_preview_is_a_conflict_and_writes_nothing()
    {
        var s = await SubmitAsync();
        await GradeByHandAsync(s, 0.5m);
        var files = FileCount;

        // Lúc xem trước chưa chấm (không gửi expectedGradedAt), nay đã có điểm
        var first = await PostAsync(s, "2", "ghi đè", null, (1, EssaySubmissionKit.Png));
        (first.Status, first.Body.Errors.Single().Code).Should().Be((HttpStatusCode.Conflict, "GRADE_CHANGED"));

        var seen = (await ItemAsync(s)).ManualGradedAt;
        factory.Time.Advance(TimeSpan.FromMilliseconds(1));
        await GradeByHandAsync(s, 0.75m);
        var second = await PostAsync(s, "2", "ghi đè", seen, (1, EssaySubmissionKit.Png));
        (second.Status, second.Body.Errors.Single().Code).Should().Be((HttpStatusCode.Conflict, "GRADE_CHANGED"));

        var item = await ItemAsync(s);
        (item.ManualScore, item.ManualComment, item.GradedImages.Count).Should().Be((0.75m, "tay", 0));
        FileCount.Should().Be(files);
        (await PostAsync(s, "2", "ghi đè", item.ManualGradedAt)).Status.Should().Be(HttpStatusCode.OK, "giờ chấm gửi lại nguyên chuỗi thì khớp");
        (await ItemAsync(s)).ManualScore.Should().Be(2);
    }

    [Fact]
    public async Task Two_teachers_confirming_at_once_only_one_wins()
    {
        var s = await SubmitAsync();
        var files = FileCount;

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => PostAsync(s, $"0.{i}", null, null, (1, EssaySubmissionKit.Png))));

        results.Select(r => r.Status).Should().BeEquivalentTo(
            [HttpStatusCode.OK, HttpStatusCode.Conflict, HttpStatusCode.Conflict, HttpStatusCode.Conflict]);
        (await StoredAsync(s)).Should().ContainSingle();
        FileCount.Should().Be(files + 1);
    }

    [Fact]
    public async Task Reimport_hides_old_images_and_keeps_them_when_no_image_is_sent()
    {
        var s = await SubmitAsync();
        await PostAsync(s, "1", null, null, (1, EssaySubmissionKit.Jpeg(3001)), (2, EssaySubmissionKit.Jpeg(3002)));
        var files = FileCount;
        var before = await ItemAsync(s);

        factory.Time.Advance(TimeSpan.FromMilliseconds(1));
        (await PostAsync(s, "1.5", null, before.ManualGradedAt)).Status.Should().Be(HttpStatusCode.OK);
        var kept = await ItemAsync(s);
        kept.GradedImages.Select(i => i.Id).Should().Equal(before.GradedImages.Select(i => i.Id), "nạp lại không kèm ảnh thì giữ ảnh chữa đang có");
        await GradeByHandAsync(s, 1.75m);
        (await ItemAsync(s)).GradedImages.Should().HaveCount(2, "sửa điểm bằng tay không đụng tới ảnh chữa");

        factory.Time.Advance(TimeSpan.FromMilliseconds(1));
        (await PostAsync(s, "2", null, (await ItemAsync(s)).ManualGradedAt, (1, EssaySubmissionKit.Jpeg(4001)))).Status.Should().Be(HttpStatusCode.OK);

        (await ItemAsync(s)).GradedImages.Select(i => (i.Order, i.SizeBytes)).Should().Equal((1, 4001));
        var stored = await StoredAsync(s);
        stored.Select(i => (i.PageNumber, i.SizeBytes, i.ReplacedAt is null)).Should().Equal((1, 3001, false), (2, 3002, false), (1, 4001, true));
        stored.Should().OnlyContain(i => File.Exists(Path.Combine(FolderPath, i.StorageKey)));
        FileCount.Should().Be(files + 1);
        (await ItemAsync(s)).Images.Select(i => i.Id).Should().Equal(before.Images.Select(i => i.Id));
    }

    /// <summary>BUG-01 (TESTER-FE): ghi đè bằng file để trống @comment từng xóa nhận xét cũ.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Import_without_a_comment_keeps_the_current_one(string? comment)
    {
        var s = await SubmitAsync();
        await GradeByHandAsync(s, 0.5m);

        (await PostAsync(s, "1.5", comment, (await ItemAsync(s)).ManualGradedAt)).Status.Should().Be(HttpStatusCode.OK);
        var kept = await ItemAsync(s);
        (kept.ManualScore, kept.ManualComment).Should().Be((1.5m, "tay"));

        (await PostAsync(s, "1.5", "mới", kept.ManualGradedAt)).Status.Should().Be(HttpStatusCode.OK);
        (await ItemAsync(s)).ManualComment.Should().Be("mới");
        await s.Kit.Admin.PostJsonAsync<object>(GradeUrl(s.AttemptId, s.Essays[0]), new { score = 1, comment = "" });
        (await ItemAsync(s)).ManualComment.Should().BeNull("chấm tay để trống vẫn là xóa nhận xét");
    }

    [Fact]
    public async Task Invalid_input_saves_neither_the_score_nor_any_file()
    {
        var s = await SubmitAsync();
        var files = FileCount;
        var png = EssaySubmissionKit.Png;
        var big = EssaySubmissionKit.Jpeg(10 * 1024 * 1024);

        async Task RejectAsync(string code, string? score = "1", string? expected = null, (int, byte[])[]? images = null, int[]? pages = null)
        {
            var (status, body) = await PostAsync(s.Kit.Admin, s.AttemptId, s.Essays[0], score, null, expected, images, pages);
            ((int)status).Should().BeInRange(400, 422);
            body.Errors.First().Code.Should().Be(code);
        }

        await RejectAsync("MEDIA_TYPE_NOT_ALLOWED", images: [(1, png), (2, "<script>không phải ảnh</script>"u8.ToArray())]);
        await RejectAsync("MEDIA_TYPE_NOT_ALLOWED", images: [(1, "GIF89a\u0001\u0000\u0001\u0000"u8.ToArray())]);
        await RejectAsync("TOO_MANY_ANSWER_IMAGES", images: [.. Enumerable.Range(1, 11).Select(i => (i, png))]);
        await RejectAsync("MEDIA_TOO_LARGE", images: [(1, EssaySubmissionKit.Jpeg((10 * 1024 * 1024) + 1))]);
        await RejectAsync("MEDIA_TOO_LARGE", images: [(1, big), (2, big), (3, big), (4, png)]);
        await RejectAsync("VALIDATION_FAILED", images: [(1, png), (1, png)]);
        await RejectAsync("VALIDATION_FAILED", images: [(0, png)]);
        await RejectAsync("VALIDATION_FAILED", images: [(11, png)]);
        await RejectAsync("VALIDATION_FAILED", images: [(1, png), (2, png)], pages: [1]);
        await RejectAsync("VALIDATION_FAILED", expected: "hôm qua");
        await RejectAsync("INVALID_NUMBER_FORMAT", score: "");
        await RejectAsync("INVALID_NUMBER_FORMAT", score: "1.25/2");
        // Hỏng khi file đã nằm trên đĩa: lỗi điểm chỉ phát hiện trong transaction
        await RejectAsync("INVALID_ATTEMPT", score: "2.5", images: [(1, png)]);
        await RejectAsync("INVALID_ATTEMPT", score: "1.255", images: [(1, png)]);
        await RejectAsync("INVALID_ATTEMPT", score: "-1", images: [(1, png)]);

        FileCount.Should().Be(files);
        (await StoredAsync(s)).Should().BeEmpty();
        (await ItemAsync(s)).ManualScore.Should().BeNull();
    }

    [Fact]
    public async Task Thirty_megabytes_in_ten_images_are_accepted()
    {
        var s = await SubmitAsync();

        var (status, body) = await PostAsync(
            s, "1", null, null, [.. Enumerable.Range(1, 10).Select(i => (i, EssaySubmissionKit.Jpeg(3 * 1024 * 1024)))]);

        status.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Message)));
        (await ItemAsync(s)).GradedImages.Should().HaveCount(10);
    }

    [Fact]
    public async Task Requires_grade_permission_and_an_existing_answer()
    {
        var s = await SubmitAsync();
        var (teacher, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptGrade);
        var (viewer, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptView, Permissions.ExamView);
        var other = await SubmitAsync();

        (await PostAsync(viewer, s.AttemptId, s.Essays[0], "1")).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(s.Student, s.AttemptId, s.Essays[0], "1")).Status.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(teacher, Guid.CreateVersion7(), s.Essays[0], "1")).Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync(teacher, s.AttemptId, other.Essays[0], "1")).Status.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync(teacher, s.AttemptId, s.Essays[0], "1")).Status.Should().Be(HttpStatusCode.OK, "không cần là chủ nhiệm (D-92)");
    }

    // ----- Học sinh xem -----

    [Fact]
    public async Task Student_sees_graded_images_only_when_every_essay_is_graded()
    {
        var s = await SubmitAsync(essays: 2);
        await PostAsync(s, "1", "Nhận xét kín", null, (1, EssaySubmissionKit.Png));
        var gradedId = (await StoredAsync(s)).Single().Id.ToString();

        var (json, pending) = await ResultAsync(s);
        (pending.PendingManualGrading, pending.Questions).Should().Be((true, null));
        AttemptTestKit.AllPropertyNames(json).Should().NotContain("gradedImages");
        json.Should().NotContain(gradedId).And.NotContain("Nhận xét kín");

        await GradeByHandAsync(s, 2, essay: 1);
        var (_, done) = await ResultAsync(s);
        var review = done.Questions!.Single(q => q.Id == s.Essays[0]);
        (review.ManualComment, review.Images.Count).Should().Be(("Nhận xét kín", 1));
        review.GradedImages.Should().ContainSingle().Which.Id.ToString().Should().Be(gradedId);
        (await s.Student.GetAsync(review.GradedImages[0].Url)).StatusCode.Should().Be(HttpStatusCode.OK);
        done.Questions!.Single(q => q.Id == s.Essays[1]).GradedImages.Should().BeEmpty();
    }

    [Fact]
    public async Task Student_never_gets_graded_images_while_working_or_when_review_is_off()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(maxAttempts: 2, reviewPolicy: "NEVER", questions: [EssaySubmissionKit.Essay()]);
        var s = await SubmitAsync(kit, exam);
        await PostAsync(s, "1", null, null, (1, EssaySubmissionKit.Png));
        var gradedId = (await StoredAsync(s)).Single().Id.ToString();

        var (result, _) = await ResultAsync(s);
        var playing = await (await s.Student.PostAsync($"/api/student/exams/{exam.Id}/start", null)).Content.ReadAsStringAsync();
        playing.Should().Contain("\"questions\"");

        foreach (var json in new[] { result, playing })
        {
            AttemptTestKit.AllPropertyNames(json).Should().NotContain("gradedImages");
            json.Should().NotContain(gradedId);
        }
    }

    // ----- Xóa đề, xóa tài khoản -----

    [Fact]
    public async Task Deleting_an_exam_removes_current_and_replaced_graded_images()
    {
        var before = FileCount;
        var s = await SubmitAsync();
        await PostAsync(s, "1", null, null, (1, EssaySubmissionKit.Png));
        (await PostAsync(s, "2", null, (await ItemAsync(s)).ManualGradedAt, (1, EssaySubmissionKit.Png))).Status.Should().Be(HttpStatusCode.OK);
        FileCount.Should().Be(before + 3);

        var (response, body) = await s.Kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{s.Exam.Id}?force=true");

        response.IsSuccessStatusCode.Should().BeTrue(string.Join(",", body.Errors.Select(e => e.Code)));
        FileCount.Should().Be(before);
    }

    [Fact]
    public async Task Deleting_accounts_removes_the_students_images_but_only_unlinks_the_grader()
    {
        var before = FileCount;
        var s = await SubmitAsync();
        var (teacher, teacherId, _) = await EssaySubmissionKit.CreateStaffAsync(factory, s.Kit, Permissions.AttemptGrade);
        (await PostAsync(teacher, s.AttemptId, s.Essays[0], "1", images: [(1, EssaySubmissionKit.Png)])).Status.Should().Be(HttpStatusCode.OK);
        (await StoredAsync(s)).Single().CreatedBy.Should().Be(teacherId);

        await CleanUpAsync(s.Kit, teacherId);
        (await StoredAsync(s)).Should().ContainSingle().Which.CreatedBy.Should().BeNull();
        FileCount.Should().Be(before + 2);

        await CleanUpAsync(s.Kit, s.StudentId);
        (await DbAsync(db => db.Users.AnyAsync(u => u.Id == s.StudentId || u.Id == teacherId))).Should().BeFalse();
        FileCount.Should().Be(before);
    }

    private async Task CleanUpAsync(AttemptTestKit kit, Guid userId)
    {
        await kit.Admin.PostJsonAsync<object>("/api/users/bulk-status", new { userIds = new[] { userId }, isActive = false, reason = "Nghỉ" });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        await db.Database.ExecuteSqlAsync($"""UPDATE "Users" SET "DeactivatedAt" = now() - interval '200 days' WHERE "Id" = {userId}""");
        await scope.ServiceProvider.GetRequiredService<ILockedUserCleanupService>().DeleteExpiredAsync(CancellationToken.None);
    }
}
