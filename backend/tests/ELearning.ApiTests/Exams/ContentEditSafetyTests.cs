using System.Net;
using System.Text.Json;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Questions;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Exams;

/// <summary>Bổ sung của TESTER cho tab "Sửa nội dung" (D-11, D-79): AC-204, 205, 220, 224, 226. So nguyên dữ liệu phiên bản cũ trong database.</summary>
public class ContentEditSafetyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] AnswerKeys =
        ["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "theoryBasis", "correctOptions"];

    private const string Latex = "Tính $\\frac{a}{b} < 3 \\& x > 2$ với \"dấu nháy\" & <b>đậm</b>\n\n| a | b |\n|---|---|\n| 1 | 2 |";

    /// <summary>205-01 đến 08, 10, 11, 12, 13: đủ dạng câu, trước và sau khi phát hành bản mới.</summary>
    [Fact]
    public async Task Revision_never_touches_the_old_version_even_after_publishing_the_new_one()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "AFTER_SUBMIT", extraQuestions:
        [
            new
            {
                content = "Các mệnh đề sau đúng hay sai?", questionType = "TRUE_FALSE", explanation = "Giải thích 4 ý", theoryBasis = "Cơ sở lý thuyết",
                options = new[]
                {
                    new { optionCode = "A", content = "Ý a", isCorrect = true }, new { optionCode = "B", content = "Ý b", isCorrect = false },
                    new { optionCode = "C", content = "Ý c", isCorrect = true }, new { optionCode = "D", content = "Ý d", isCorrect = false },
                },
            },
            new { content = "Trình bày", questionType = "ESSAY" },
        ], essayGradingMode: "NONE");
        var (submitted, _, _) = await kit.CreateStudentAsync();
        var (running, _, _) = await kit.CreateStudentAsync();
        var (fresh, _, _) = await kit.CreateStudentAsync();
        var done = await AttemptTestKit.StartAsync(submitted, exam.Id);
        await SaveCorrectAsync(submitted, done);
        await submitted.PostJsonAsync<object>($"/api/student/attempts/{done.AttemptId}/submit");
        var open = await AttemptTestKit.StartAsync(running, exam.Id);
        var v1 = exam.PublishedVersionId!.Value;
        var url = $"/api/exams/{exam.Id}/versions/{v1}";
        var questions = (await VersionAsync(kit, url)).Questions.OrderBy(q => q.Order).ToList();

        // Hủy câu 5 trước, rồi chụp dữ liệu v1 và điểm
        (await kit.Admin.PostJsonAsync<object>($"{url}/questions/{questions[4].Id}/void", new { reason = "Câu lỗi" })).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var rows = await SnapshotAsync(v1);
        var resultJson = Stable(await submitted.GetStringAsync(Url($"/api/student/attempts/{done.AttemptId}/result")));
        var adminJson = Stable(await kit.Admin.GetStringAsync(Url($"/api/admin/attempts/{done.AttemptId}")));

        var (created, draft) = await kit.Admin.PostJsonAsync<VersionDetail>($"{url}/content-revisions", new
        {
            questions = new object[]
            {
                new { examQuestionId = questions[1].Id, content = Latex, options = new[] { new { optionCode = "A", content = "$x^2$ & \"y\"" } }, isCorrect = false, score = 99, questionType = "ESSAY" },
                new { examQuestionId = questions[5].Id, content = questions[5].Content, options = new[] { new { optionCode = "B", content = "Ý b mới" } } },
                new { examQuestionId = questions[6].Id, content = "Trình bày chi tiết" },
            },
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", draft.Errors.Select(e => e.Message)));
        var draftUrl = $"/api/exams/{exam.Id}/versions/{draft.Data!.Id}";
        var copied = draft.Data.Questions.OrderBy(q => q.Order).ToList();
        copied[1].Content.Should().Be(Latex);
        copied[1].Options.Select(o => (o.OptionCode, o.Content, o.IsCorrect)).Should().Equal(("A", "$x^2$ & \"y\"", true), ("B", "B", false), ("C", "C", true));
        copied[5].Options.Select(o => (o.OptionCode, o.Content, o.IsCorrect)).Should().Equal(("A", "Ý a", true), ("B", "Ý b mới", false), ("C", "Ý c", true), ("D", "Ý d", false));
        copied.Select(q => (q.QuestionType, q.Score, q.SourceQuestionId)).Should().Equal(questions.Select(q => (q.QuestionType, q.Score, q.SourceQuestionId)));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
            var old = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamVersionId == v1).OrderBy(q => q.QuestionOrder).ToListAsync();
            var now = await db.ExamQuestions.AsNoTracking().Where(q => q.ExamVersionId == draft.Data.Id).OrderBy(q => q.QuestionOrder).ToListAsync();
            now.Select(q => (q.Explanation, q.TheoryBasis, q.CorrectAnswerNumber, q.NumericTolerance)).Should()
                .Equal(old.Select(q => (q.Explanation, q.TheoryBasis, q.CorrectAnswerNumber, q.NumericTolerance)));
            old[4].IsVoided.Should().BeTrue();
            now[4].IsVoided.Should().BeFalse("câu đã hủy trở lại bình thường trong bản nháp");
            var versions = await db.ExamVersions.AsNoTracking().Where(v => v.ExamId == exam.Id).OrderBy(v => v.VersionNumber).ToListAsync();
            versions[1].Settings.Should().Be(versions[0].Settings);
        }

        // Còn nháp: học viên mới vẫn nhận v1
        (await SnapshotAsync(v1)).Should().Be(rows);
        var early = await AttemptTestKit.StartAsync(fresh, exam.Id);
        early.Questions.Select(q => q.Content).Should().BeEquivalentTo(questions.Select(q => q.Content));
        foreach (var path in new[] { $"exams/{exam.Id}", $"attempts/{early.AttemptId}", $"attempts/{open.AttemptId}" })
        {
            var json = await (path.Contains(early.AttemptId.ToString()) || path.StartsWith("exams") ? fresh : running).GetStringAsync(Url($"/api/student/{path}"));
            AttemptTestKit.AllPropertyNames(json).Should().NotContain(AnswerKeys);
            json.Should().NotContain("Ý b mới").And.NotContain(draft.Data.Id.ToString());
        }

        // Phát hành v2: bài cũ y nguyên, lượt đang làm nộp được và chấm theo v1, người đã nộp có lượt mới
        (await kit.Admin.PostJsonAsync<object>($"{draftUrl}/publish")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await SnapshotAsync(v1)).Should().Be(rows);
        Stable(await submitted.GetStringAsync(Url($"/api/student/attempts/{done.AttemptId}/result"))).Should().Be(resultJson);
        Stable(await kit.Admin.GetStringAsync(Url($"/api/admin/attempts/{done.AttemptId}"))).Should().Be(adminJson);
        (await running.GetJsonAsync<AttemptView>($"/api/student/attempts/{open.AttemptId}")).Body.Data!.Questions.Select(q => q.Content)
            .Should().BeEquivalentTo(questions.Select(q => q.Content), "lượt đang làm giữ chữ cũ");
        await SaveCorrectAsync(running, open);
        var (_, late) = await running.PostJsonAsync<ResultView>($"/api/student/attempts/{open.AttemptId}/submit");
        late.Data!.TotalScore.Should().Be(late.Data.MaxScore);

        (await submitted.GetJsonAsync<StudentExamItem>($"/api/student/exams/{exam.Id}")).Body.Data!.RemainingAttempts.Should().Be(1);
        var again = await AttemptTestKit.StartAsync(submitted, exam.Id);
        again.Questions.Single(q => q.Order == 2).Content.Should().Be(Latex);
    }

    /// <summary>205-09: câu gốc không đổi; đồng bộ từ ngân hàng ghi đè chữ vừa sửa.</summary>
    [Fact]
    public async Task Bank_question_is_unchanged_and_sync_overwrites_the_revised_text()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var first = (await VersionAsync(kit, url)).Questions.Single(q => q.Order == 1);
        var bankBefore = await kit.Admin.GetStringAsync(Url($"/api/questions/{first.SourceQuestionId}"));
        var draft = (await ReviseAsync(kit.Admin, url, first.Id, "Chữ mới")).Body.Data!;

        Stable(await kit.Admin.GetStringAsync(Url($"/api/questions/{first.SourceQuestionId}"))).Should().Be(Stable(bankBefore));
        var draftUrl = $"/api/exams/{exam.Id}/versions/{draft.Id}";
        var (sync, syncBody) = await kit.Admin.PostJsonAsync<object>($"{draftUrl}/questions/sync", new { examQuestionIds = new[] { draft.Questions.Single(q => q.Order == 1).Id } });
        sync.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", syncBody.Errors.Select(e => e.Message)));
        (await VersionAsync(kit, draftUrl)).Questions.Single(q => q.Order == 1).Content.Should().Be("Chọn B");
    }

    /// <summary>224-01, 02, 03, 05, 06, 07, 11.</summary>
    [Fact]
    public async Task Text_lock_and_permissions_are_enforced_by_the_api()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var version = exam.PublishedVersionId!.Value;
        var url = $"/api/exams/{exam.Id}/versions/{version}";
        var question = (await VersionAsync(kit, url)).Questions.Single(q => q.Order == 1);
        var (regrader, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, "Exam.View", "Exam.Regrade");
        var (editor, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, "Exam.View", "Exam.Update");
        var (viewer, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, "Exam.View", "Report.View");
        var key = new { correctOptionCodes = new[] { "C" }, reason = "Sai đáp án" };

        foreach (var (client, text, regrade) in new[] { (regrader, false, true), (editor, true, false), (viewer, false, false) })
        {
            if (!text)
            {
                (await ReviseAsync(client, url, question.Id, "Thử")).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            }

            (await client.PostJsonAsync<object>($"{url}/questions/{question.Id}/answer-key", key)).Response.StatusCode
                .Should().Be(regrade ? HttpStatusCode.OK : HttpStatusCode.Forbidden);
            if (!regrade)
            {
                (await client.PostJsonAsync<object>($"{url}/questions/{question.Id}/void", new { reason = "Hủy" })).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            }
        }

        // Xáo câu, xáo đáp án: chữ bị từ chối, đáp án vẫn sửa được
        foreach (var (questionsShuffled, optionsShuffled) in new[] { (true, false), (false, true) })
        {
            await SetShuffleAsync(version, questionsShuffled, optionsShuffled);
            var (refused, body) = await ReviseAsync(kit.Admin, url, question.Id, "Thử");
            refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            body.Errors.Single().Code.Should().Be("VALIDATION_FAILED");
            (await kit.Admin.PostJsonAsync<object>($"{url}/questions/{question.Id}/answer-key", key)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        await SetShuffleAsync(version, false, false);

        (await kit.Admin.PostJsonAsync<object>($"{url}/content-revisions", new { })).Response.StatusCode.Should().Be(HttpStatusCode.BadRequest, "thiếu danh sách câu");
        (await kit.Admin.GetJsonAsync<ExamDetail>($"/api/exams/{exam.Id}")).Body.Data!.DraftVersionId.Should().BeNull();

        // Đề đã đóng: vẫn tạo được bản nháp, đề vẫn đóng
        await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/close", new { forceSubmitInProgress = false });
        (await ReviseAsync(editor, url, question.Id, "Sửa sau khi đóng")).Response.StatusCode.Should().Be(HttpStatusCode.Created);
        var after = (await kit.Admin.GetJsonAsync<ExamDetail>($"/api/exams/{exam.Id}")).Body.Data!;
        (after.Status, after.PublishedVersionId).Should().Be(("CLOSED", version));
    }

    /// <summary>224-03: đề bốc ngẫu nhiên.</summary>
    [Fact]
    public async Task Exam_with_random_questions_cannot_revise_text()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, category) = await kit.Admin.PostJsonAsync<ResultMatrixTests.CreatedId>("/api/question-categories", new { code = ApiClientExtensions.UniqueName("KHO-"), name = "Kho" });
        for (var i = 0; i < 3; i++)
        {
            await kit.Admin.PostJsonAsync<object>("/api/questions", new
            {
                content = $"Kho {i}",
                categoryId = category.Data!.Id,
                questionType = "SINGLE_CHOICE",
                options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
            });
        }

        var (_, exam) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new { code = ApiClientExtensions.UniqueName("KHO-"), name = "Đề kho", maxAttempts = 1, accessMode = "PUBLIC", durationMinutes = 30 });
        var url = $"/api/exams/{exam.Data!.Id}/versions/{exam.Data.DraftVersionId}";
        await kit.Admin.PostJsonAsync<object>($"{url}/pool-rules", new { categoryIds = new[] { category.Data!.Id }, drawCount = 2, scorePerQuestion = 1 });
        (await kit.Admin.PostJsonAsync<object>($"{url}/publish")).Response.StatusCode.Should().Be(HttpStatusCode.OK);

        var (refused, body) = await ReviseAsync(kit.Admin, url, (await VersionAsync(kit, url)).Questions[0].Id, "Mới");

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body.Errors.Single().Code.Should().Be("VALIDATION_FAILED");
    }

    // ----- AC-204, 220 -----

    /// <summary>204-01, 02, 03, 04, 09, 11; 220-05.</summary>
    [Fact]
    public async Task Every_key_type_is_corrected_with_history_and_running_attempts_use_the_new_key()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER", extraQuestions:
        [
            new
            {
                content = "Bốn ý", questionType = "TRUE_FALSE",
                options = new[]
                {
                    new { optionCode = "A", content = "a", isCorrect = true }, new { optionCode = "B", content = "b", isCorrect = true },
                    new { optionCode = "C", content = "c", isCorrect = true }, new { optionCode = "D", content = "d", isCorrect = true },
                },
            },
            new { content = "Trình bày", questionType = "ESSAY" },
        ], essayGradingMode: "NONE");
        var (done, _, _) = await kit.CreateStudentAsync();
        var (running, _, _) = await kit.CreateStudentAsync();
        // Cả hai chọn theo đáp án MỚI, nên ban đầu 0 điểm và sau khi sửa được trọn điểm
        object[] answers =
        [
            new { selectedOptions = new[] { "A" } }, new { selectedOptions = new[] { "B" } }, new { selectedOptions = new[] { "FALSE" } },
            new { answerText = "Huế" }, new { answerText = "-1,5" }, new { answerText = "{\"A\":false,\"B\":false,\"C\":false,\"D\":false}" },
        ];
        var attempts = new List<AttemptView>();
        foreach (var student in new[] { done, running })
        {
            var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
            var (saved, savedBody) = await AttemptTestKit.SaveAsync(student, attempt, attempt.Questions.OrderBy(q => q.Order).Take(6).Select((q, i) => AttemptTestKit.Merge(answers[i], q.Id, 1)));
            saved.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", savedBody.Errors.Select(e => e.Message)));
            attempts.Add(attempt);
        }

        var (_, before) = await done.PostJsonAsync<ResultView>($"/api/student/attempts/{attempts[0].AttemptId}/submit");
        before.Data!.TotalScore.Should().Be(0);
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var questions = (await VersionAsync(kit, url)).Questions.OrderBy(q => q.Order).ToList();
        var answersBefore = await AnswerRowsAsync(attempts[0].AttemptId);

        foreach (var reason in new[] { null, "", "   " })
        {
            (await kit.Admin.PostJsonAsync<object>($"{url}/questions/{questions[0].Id}/answer-key", new { correctOptionCodes = new[] { "A" }, reason })).Response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await kit.Admin.PostJsonAsync<object>($"{url}/questions/{questions[0].Id}/void", new { reason })).Response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        object[] bodies =
        [
            new { correctOptionCodes = new[] { "A" }, reason = "Lý do chung" }, new { correctOptionCodes = new[] { "B" }, reason = "Lý do chung" },
            new { correctOptionCodes = new[] { "FALSE" }, reason = "Lý do chung" }, new { acceptedAnswers = new[] { "Huế" }, reason = "Lý do chung" },
            new { correctAnswerNumber = -1.5, numericTolerance = 0, reason = "Lý do chung" }, new { correctOptionCodes = Array.Empty<string>(), reason = "Lý do chung" },
        ];
        for (var i = 0; i < bodies.Length; i++)
        {
            var (response, body) = await kit.Admin.PostJsonAsync<RegradeSummary>($"{url}/questions/{questions[i].Id}/answer-key", bodies[i]);
            response.StatusCode.Should().Be(HttpStatusCode.OK, $"câu {i + 1}: {string.Join(",", body.Errors.Select(e => e.Message))}");
            (body.Data!.AffectedAttempts, body.Data.ChangedResults).Should().Be((1, 1));
        }

        var expected = questions.Take(6).Sum(q => q.Score);
        (await done.GetJsonAsync<ResultView>($"/api/student/attempts/{attempts[0].AttemptId}/result")).Body.Data!.TotalScore.Should().Be(expected);
        (await running.PostJsonAsync<ResultView>($"/api/student/attempts/{attempts[1].AttemptId}/submit")).Body.Data!.TotalScore.Should().Be(expected, "lượt nộp sau chấm theo đáp án mới");
        (await AnswerRowsAsync(attempts[0].AttemptId)).Should().Be(answersBefore, "câu trả lời của học viên không đổi");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
            var result = await db.ExamResults.AsNoTracking().SingleAsync(r => r.AttemptId == attempts[0].AttemptId);
            result.GradingRevision.Should().Be(7);
            (await db.ExamResultHistory.CountAsync(h => h.ExamResultId == result.Id)).Should().Be(6);
        }

        // Câu tự luận: không sửa được đáp án, vẫn hủy được; hủy lần hai bị từ chối
        (await kit.Admin.PostJsonAsync<object>($"{url}/questions/{questions[6].Id}/answer-key", new { acceptedAnswers = new[] { "x" }, reason = "Thử" })).Response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await kit.Admin.PostJsonAsync<object>($"{url}/questions/{questions[6].Id}/void", new { reason = "Hủy" })).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        var (twice, _) = await kit.Admin.PostJsonAsync<object>($"{url}/questions/{questions[6].Id}/void", new { reason = "Hủy lần hai" });
        ((int)twice.StatusCode).Should().BeInRange(400, 499);
        var (_, corrections) = await kit.Admin.GetJsonAsync<List<CorrectionRow>>($"/api/exams/{exam.Id}/answer-key-corrections");
        corrections.Data!.Should().HaveCount(7);
    }

    /// <summary>220-01, 02: phiên bản lưu trữ sửa riêng, chỉ lượt của nó được chấm lại.</summary>
    [Fact]
    public async Task Correcting_an_archived_version_leaves_the_current_one_alone()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");
        var url = $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}";
        var question = (await VersionAsync(kit, url)).Questions.Single(q => q.Order == 1);
        var (old, _, _) = await kit.CreateStudentAsync();
        var (current, _, _) = await kit.CreateStudentAsync();
        var first = await SubmitWithAsync(old, exam.Id, "A");
        var draft = (await ReviseAsync(kit.Admin, url, question.Id, "Bản hai")).Body.Data!;
        var v2 = $"/api/exams/{exam.Id}/versions/{draft.Id}";
        await kit.Admin.PostJsonAsync<object>($"{v2}/publish");
        var second = await SubmitWithAsync(current, exam.Id, "A");

        var (_, summary) = await kit.Admin.PostJsonAsync<RegradeSummary>($"{url}/questions/{question.Id}/answer-key", new { correctOptionCodes = new[] { "A" }, reason = "Bản cũ sai" });

        summary.Data!.AffectedAttempts.Should().Be(1);
        (await old.GetJsonAsync<ResultView>($"/api/student/attempts/{first}/result")).Body.Data!.TotalScore.Should().Be(1);
        (await current.GetJsonAsync<ResultView>($"/api/student/attempts/{second}/result")).Body.Data!.TotalScore.Should().Be(0);
        (await VersionAsync(kit, v2)).Questions.Single(q => q.Order == 1).Options.Single(o => o.IsCorrect).OptionCode.Should().Be("B");
    }

    // ----- Trợ giúp -----

    private static Uri Url(string path) => new(path, UriKind.Relative);

    /// <summary>Bỏ phần đổi theo từng request (traceId, URL ảnh ký lại).</summary>
    private static string Stable(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("data").GetRawText();
    }

    private static async Task<VersionDetail> VersionAsync(AttemptTestKit kit, string url) => (await kit.Admin.GetJsonAsync<VersionDetail>(url)).Body.Data!;

    private static Task<(HttpResponseMessage Response, Envelope<VersionDetail> Body)> ReviseAsync(HttpClient client, string versionUrl, Guid questionId, string content) =>
        client.PostJsonAsync<VersionDetail>($"{versionUrl}/content-revisions", new { questions = new[] { new { examQuestionId = questionId, content } } });

    private static async Task SaveCorrectAsync(HttpClient student, AttemptView attempt)
    {
        var questions = attempt.Questions.OrderBy(q => q.Order).ToList();
        var items = questions.Take(5).Select((q, i) => AttemptTestKit.Merge(AttemptTestKit.CorrectAnswers[i], q.Id, 1)).ToList();
        items.Add(AttemptTestKit.Merge(new { answerText = "{\"A\":true,\"B\":false,\"C\":true,\"D\":false}" }, questions[5].Id, 1));
        (await AttemptTestKit.SaveAsync(student, attempt, items)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<Guid> SubmitWithAsync(HttpClient student, Guid examId, string option)
    {
        var attempt = await AttemptTestKit.StartAsync(student, examId);
        await AttemptTestKit.SaveAsync(student, attempt, [AttemptTestKit.Merge(new { selectedOptions = new[] { option } }, attempt.Questions.Single(q => q.Order == 1).Id, 1)]);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        return attempt.AttemptId;
    }

    private async Task SetShuffleAsync(Guid versionId, bool questions, bool options)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        await db.ExamVersions.Where(v => v.Id == versionId).ExecuteUpdateAsync(s => s.SetProperty(v => v.ShuffleQuestions, questions).SetProperty(v => v.ShuffleOptions, options));
    }

    /// <summary>Mọi cột của các dòng thuộc phiên bản (trừ trạng thái phát hành), kèm điểm và lịch sử điểm.</summary>
    private Task<string> SnapshotAsync(Guid versionId) => QueryAsync($"""
        SELECT concat(
          (SELECT string_agg((to_jsonb(v) - 'Status' - 'ArchivedAt' - 'RowVersion' - 'UpdatedAt' - 'UpdatedBy')::text, '|') FROM "ExamVersions" v WHERE v."Id" = '{versionId}'),
          (SELECT string_agg(to_jsonb(q)::text, '|' ORDER BY q."Id") FROM "ExamQuestions" q WHERE q."ExamVersionId" = '{versionId}'),
          (SELECT string_agg(to_jsonb(o)::text, '|' ORDER BY o."Id") FROM "ExamQuestionOptions" o JOIN "ExamQuestions" q ON q."Id" = o."ExamQuestionId" WHERE q."ExamVersionId" = '{versionId}'),
          (SELECT string_agg(to_jsonb(x)::text, '|' ORDER BY x::text) FROM "ExamQuestionAcceptedAnswers" x JOIN "ExamQuestions" q ON q."Id" = x."ExamQuestionId" WHERE q."ExamVersionId" = '{versionId}'),
          (SELECT string_agg(to_jsonb(r)::text, '|' ORDER BY r."Id") FROM "ExamResults" r WHERE r."ExamVersionId" = '{versionId}')) AS "Value"
        """);

    private Task<string> AnswerRowsAsync(Guid attemptId) => QueryAsync($"""
        SELECT string_agg(concat(s."AnswerText", s."AnswerNumber", s."ClientSeq", s."AnsweredAt"), '|' ORDER BY q."QuestionOrder") AS "Value"
        FROM "AttemptQuestions" q JOIN "AttemptAnswers" s ON s."AttemptQuestionId" = q."Id" WHERE q."AttemptId" = '{attemptId}'
        """);

    private async Task<string> QueryAsync(string sql)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        return await db.Database.SqlQueryRaw<string>(sql).SingleAsync();
    }
}
