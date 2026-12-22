using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Application.Users;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

/// <summary>Ảnh bài làm câu tự luận (D-80; AC-510 tới AC-516, AC-531).</summary>
[Collection(ApiCollection.Name)]
public class AnswerImageTests(ApiFactory factory)
{
    private sealed record PlayerView(List<PlayerQuestionView> Questions);

    private sealed record PlayerQuestionView(Guid Id, string Type, List<AnswerImage> Images);

    private string FolderPath => Path.Combine(factory.MediaRoot, "answers");

    private int FileCount => Directory.Exists(FolderPath) ? Directory.GetFiles(FolderPath).Length : 0;

    private async Task<(AttemptTestKit Kit, ExamDetail Exam, HttpClient Student, Guid UserId, AttemptView Attempt, Guid EssayId)> StartAsync()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(extraQuestions: [EssaySubmissionKit.Essay()]);
        var (student, userId, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        return (kit, exam, student, userId, attempt, attempt.Questions.Single(q => q.Type == "ESSAY").Id);
    }

    [Fact]
    public async Task Images_can_be_added_reordered_deleted_and_survive_a_reload()
    {
        var (_, exam, student, _, attempt, essayId) = await StartAsync();
        var url = $"/api/student/attempts/{attempt.AttemptId}/questions/{essayId}/images";
        for (var i = 0; i < 3; i++)
        {
            await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Jpeg(1000 + i));
        }

        async Task<List<AnswerImage>> ReloadAsync()
        {
            // Vào lại lượt đang làm, như khi tải lại trang
            var response = await student.PostAsync($"/api/student/exams/{exam.Id}/start", null);
            var json = await response.Content.ReadAsStringAsync();
            AttemptTestKit.AllPropertyNames(json).Should()
                .NotContain(["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "storageKey"]);
            return System.Text.Json.JsonSerializer.Deserialize<Envelope<PlayerView>>(json, ApiClientExtensions.Json)!
                .Data!.Questions.Single(q => q.Id == essayId).Images;
        }

        var uploaded = await ReloadAsync();
        uploaded.Select(i => (i.SizeBytes, i.Order)).Should().Equal((1000, 1), (1001, 2), (1002, 3));

        var (_, reordered) = await student.SendJsonAsync<List<AnswerImage>>(
            HttpMethod.Put, $"{url}/order", new { imageIds = new[] { uploaded[2].Id, uploaded[0].Id, uploaded[1].Id } });
        reordered.Data!.Select(i => i.SizeBytes).Should().Equal(1002, 1000, 1001);
        var (incomplete, _) = await student.SendJsonAsync<object>(HttpMethod.Put, $"{url}/order", new { imageIds = new[] { uploaded[0].Id } });
        incomplete.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var files = FileCount;
        var (_, deleted) = await student.SendJsonAsync<List<AnswerImage>>(HttpMethod.Delete, $"{url}/{uploaded[0].Id}");
        deleted.Data!.Select(i => (i.SizeBytes, i.Order)).Should().Equal((1002, 1), (1001, 2));
        FileCount.Should().Be(files - 1);
        (await ReloadAsync()).Select(i => i.SizeBytes).Should().Equal(1002, 1001);
        (await student.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/{uploaded[0].Id}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wrong_type_size_and_question_are_rejected_without_touching_existing_images()
    {
        var (_, _, student, _, attempt, essayId) = await StartAsync();
        await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);
        var files = FileCount;
        var choiceId = attempt.Questions.First(q => q.Type == "SINGLE_CHOICE").Id;

        var fake = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, "<script>không phải ảnh</script>"u8.ToArray());
        var gif = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, "GIF89a\u0001\u0000\u0001\u0000"u8.ToArray());
        var large = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Jpeg((10 * 1024 * 1024) + 1));
        var limit = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Jpeg(10 * 1024 * 1024));
        var choice = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, choiceId, EssaySubmissionKit.Png);
        var unknown = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, Guid.NewGuid(), EssaySubmissionKit.Png);

        (fake.Response.StatusCode, fake.Body.Errors.Single().Code).Should().Be((HttpStatusCode.BadRequest, "MEDIA_TYPE_NOT_ALLOWED"));
        gif.Response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (large.Response.StatusCode, large.Body.Errors.Single().Code).Should().Be((HttpStatusCode.BadRequest, "MEDIA_TOO_LARGE"));
        (limit.Response.StatusCode, limit.Body.Data!.Count).Should().Be((HttpStatusCode.Created, 2));
        (choice.Response.StatusCode, choice.Body.Errors.Single().Code).Should().Be((HttpStatusCode.BadRequest, "INVALID_ANSWER_SHAPE"));
        unknown.Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        FileCount.Should().Be(files + 1, "ảnh bị từ chối không để lại file");
    }

    [Fact]
    public async Task Concurrent_uploads_never_exceed_ten_images()
    {
        var (_, _, student, _, attempt, essayId) = await StartAsync();
        for (var i = 0; i < 8; i++)
        {
            await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);
        }

        var files = FileCount;
        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png)));

        results.Count(r => r.Response.StatusCode == HttpStatusCode.Created).Should().Be(2);
        results.Where(r => r.Response.StatusCode != HttpStatusCode.Created)
            .Should().OnlyContain(r => r.Response.StatusCode == HttpStatusCode.BadRequest && r.Body.Errors.Single().Code == "TOO_MANY_ANSWER_IMAGES");
        FileCount.Should().Be(files + 2);
    }

    [Fact]
    public async Task Answer_with_only_images_stays_answered_after_autosave_and_marking()
    {
        var (kit, exam, student, _, attempt, essayId) = await StartAsync();
        await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);

        await AttemptTestKit.SaveAsync(student, attempt, [AttemptTestKit.Merge(new { answerText = (string?)null }, essayId, 5, marked: true)]);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        var (_, queue) = await kit.Admin.GetJsonAsync<Paged<GradingRef>>($"/api/admin/exams/{exam.Id}/manual-grading?status=PENDING");
        queue.Data!.Items.Should().ContainSingle("câu chỉ có ảnh vẫn là đã trả lời nên phải chờ chấm");
    }

    [Fact]
    public async Task Images_are_private_and_frozen_after_submit()
    {
        var (kit, _, student, _, attempt, essayId) = await StartAsync();
        var (_, uploaded) = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);
        var image = uploaded.Data!.Single();
        var url = $"/api/student/attempts/{attempt.AttemptId}/questions/{essayId}/images";
        var (stranger, _, _) = await kit.CreateStudentAsync();
        var anonymous = factory.CreateHttpsClient();

        (await EssaySubmissionKit.UploadAsync(stranger, attempt.AttemptId, essayId, EssaySubmissionKit.Png)).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/{image.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var ok = await anonymous.GetAsync(image.Url);
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        ok.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await ok.Content.ReadAsByteArrayAsync()).Should().Equal(EssaySubmissionKit.Png);
        ok.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        (await anonymous.GetAsync($"/api/attempt-images/{image.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await anonymous.GetAsync(image.Url[..^2] + "xx")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await anonymous.GetAsync(image.Url.Replace("/api/attempt-images/", "/api/media/", StringComparison.Ordinal)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound, "chữ ký ảnh bài làm không dùng được cho ảnh đề");

        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var late = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);
        (late.Response.StatusCode, late.Body.Errors.Single().Code).Should().Be((HttpStatusCode.Conflict, "ATTEMPT_NOT_IN_PROGRESS"));
        (await student.SendJsonAsync<object>(HttpMethod.Delete, $"{url}/{image.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await student.SendJsonAsync<object>(HttpMethod.Put, $"{url}/order", new { imageIds = new[] { image.Id } }))
            .Response.StatusCode.Should().Be(HttpStatusCode.Conflict);

        factory.Time.Advance(TimeSpan.FromHours(2));
        (await anonymous.GetAsync(image.Url)).StatusCode.Should().Be(HttpStatusCode.NotFound, "URL chỉ dùng được 1–2 giờ");
    }

    [Fact]
    public async Task Upload_after_the_grace_period_submits_the_attempt_and_stores_nothing()
    {
        var (_, _, student, _, attempt, essayId) = await StartAsync();
        var files = FileCount;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
            var past = factory.Time.GetUtcNow().UtcDateTime.AddMinutes(-5);
            var start = past.AddMinutes(-30);
            await db.Database.ExecuteSqlAsync(
                $"""UPDATE "ExamAttempts" SET "StartedAt" = {start}, "ExpiredAt" = {past} WHERE "Id" = {attempt.AttemptId}""");
        }

        var (response, body) = await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);

        (response.StatusCode, body.Errors.Single().Code).Should().Be((HttpStatusCode.UnprocessableEntity, "ATTEMPT_EXPIRED"));
        FileCount.Should().Be(files);
        var (_, result) = await student.GetJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/result");
        result.Data!.Status.Should().Be("AUTO_SUBMITTED");
    }

    [Fact]
    public async Task Deleting_a_long_locked_account_removes_images_and_files()
    {
        var (kit, _, student, userId, attempt, essayId) = await StartAsync();
        var before = FileCount;
        await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        await kit.Admin.PostJsonAsync<object>("/api/users/bulk-status", new { userIds = new[] { userId }, isActive = false, reason = "Nghỉ học" });

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        var answerId = await db.AttemptAnswers.Where(a => a.AttemptQuestionId == essayId).Select(a => a.Id).SingleAsync();
        await db.Database.ExecuteSqlAsync($"""UPDATE "Users" SET "DeactivatedAt" = now() - interval '200 days' WHERE "Id" = {userId}""");
        await scope.ServiceProvider.GetRequiredService<ILockedUserCleanupService>().DeleteExpiredAsync(CancellationToken.None);

        (await db.Users.AnyAsync(u => u.Id == userId)).Should().BeFalse("nộp ảnh không phải là tác giả nội dung");
        (await db.AttemptAnswerImages.AnyAsync(i => i.AttemptAnswerId == answerId)).Should().BeFalse();
        FileCount.Should().Be(before);
    }

    [Fact]
    public async Task Deleting_an_exam_removes_its_answer_images()
    {
        var (kit, exam, student, _, attempt, essayId) = await StartAsync();
        var before = FileCount;
        await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essayId, EssaySubmissionKit.Png);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        var (response, body) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}?force=true");

        response.IsSuccessStatusCode.Should().BeTrue(string.Join(",", body.Errors.Select(e => e.Code)));
        FileCount.Should().Be(before);
    }

    private sealed record GradingRef(Guid AttemptId);
}
