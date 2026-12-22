using System.Net;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Admin;

/// <summary>Bổ sung của TESTER cho bảng học sinh × câu: AC-201, 202, 203, 219 (trên 100 lượt, xáo câu, nhiều phiên bản, quyền).</summary>
public class ResultMatrixScaleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>201-03, 09, 12, 13; 202-01, 02.</summary>
    [Fact]
    public async Task Totals_and_order_are_stable_over_a_hundred_attempts()
    {
        const int count = 104;
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");
        await Parallel.ForEachAsync(Enumerable.Range(0, count), new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (i, _) =>
        {
            var (client, _, _) = await kit.CreateStudentAsync();
            var attempt = await AttemptTestKit.StartAsync(client, exam.Id);
            // Một nửa đúng câu 1: rất nhiều người bằng điểm
            await AttemptTestKit.SaveAsync(client, attempt, [AttemptTestKit.Merge(new { selectedOptions = new[] { i % 2 == 0 ? "B" : "A" } }, attempt.Questions.Single(q => q.Order == 1).Id, 1)]);
            await client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        });
        // Lượt đang làm và lượt đã hủy không vào bảng
        var (running, _, _) = await kit.CreateStudentAsync();
        await AttemptTestKit.StartAsync(running, exam.Id);
        var (cancelled, _, cancelledName) = await kit.CreateStudentAsync();
        var gone = await AttemptTestKit.StartAsync(cancelled, exam.Id);
        await cancelled.PostJsonAsync<object>($"/api/student/attempts/{gone.AttemptId}/submit");
        await kit.Admin.PostJsonAsync<object>($"/api/admin/attempts/{gone.AttemptId}/cancel", new { reason = "Hủy" });
        var url = $"/api/admin/exams/{exam.Id}/results/matrix";

        var big = (await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=1000")).Response;
        var hundred = (await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=100")).Body.Data!;
        var rest = (await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=100&page=2")).Body.Data!;

        if (big.IsSuccessStatusCode)
        {
            (await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=1000")).Body.Data!.Rows.Items.Count.Should().BeLessThanOrEqualTo(100);
        }
        else
        {
            big.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        hundred.Rows.TotalCount.Should().Be(count);
        hundred.Rows.Items.Should().HaveCount(100);
        rest.Rows.Items.Should().HaveCount(4);
        var all = hundred.Rows.Items.Concat(rest.Rows.Items).ToList();
        all.Select(r => r.UserName).Should().OnlyHaveUniqueItems().And.NotContain(cancelledName);
        all.Select(r => r.TotalScore).Should().BeInDescendingOrder();
        foreach (var page in new[] { hundred, rest })
        {
            page.Questions[0].Should().Match<MatrixQuestion>(q => q.AttemptCount == count && q.CorrectCount == count / 2);
            page.Questions[4].Should().Match<MatrixQuestion>(q => q.AttemptCount == count && q.CorrectCount == 0 && q.AverageTimeSeconds == null);
        }

        // Nhiều người bằng điểm: đi hết các trang nhỏ, cả hai chiều, không trùng không sót
        foreach (var direction in new[] { "asc", "desc" })
        {
            var seen = new List<string>();
            for (var page = 1; page <= 6; page++)
            {
                seen.AddRange((await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=20&page={page}&sortBy=totalScore&sortDir={direction}")).Body.Data!.Rows.Items.Select(r => r.UserName));
            }

            seen.Should().HaveCount(count).And.OnlyHaveUniqueItems();
        }

        var ascending = (await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=1&sortBy=totalScore&sortDir=asc")).Body.Data!;
        ascending.Rows.Items.Single().TotalScore.Should().Be(0, "đảo chiều trên toàn bộ dữ liệu");
    }

    /// <summary>201-04, 201-08, 201-09, 219-01: xáo câu, đúng một phần, thời gian làm câu.</summary>
    [Fact]
    public async Task Shuffled_exam_keeps_original_columns_and_matches_the_attempt_popup()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER", extraQuestions:
        [
            .. Enumerable.Range(0, 5).Select(i => (object)new { content = $"Phụ {i}", questionType = "SINGLE_CHOICE", options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } } }),
            new { content = "Bốn ý", questionType = "TRUE_FALSE", options = new[] { new { optionCode = "A", content = "a", isCorrect = true }, new { optionCode = "B", content = "b", isCorrect = true }, new { optionCode = "C", content = "c", isCorrect = true }, new { optionCode = "D", content = "d", isCorrect = true } } },
        ]);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
            await db.ExamVersions.Where(v => v.Id == exam.PublishedVersionId).ExecuteUpdateAsync(s => s.SetProperty(v => v.ShuffleQuestions, true));
        }

        var orders = new List<string>();
        var attempts = new List<(Guid Id, string UserName)>();
        for (var i = 0; i < 3; i++)
        {
            var (client, _, userName) = await kit.CreateStudentAsync();
            var attempt = await AttemptTestKit.StartAsync(client, exam.Id);
            orders.Add(string.Join("|", attempt.Questions.OrderBy(q => q.Order).Select(q => q.Content)));
            await AttemptTestKit.SaveAsync(client, attempt,
            [
                AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, attempt.Questions.Single(q => q.Content == "Chọn B").Id, 1),
                AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, attempt.Questions.Single(q => q.Content == "Phụ 2").Id, 1),
                AttemptTestKit.Merge(new { answerText = "{\"A\":true,\"B\":true,\"C\":false,\"D\":false}" }, attempt.Questions.Single(q => q.Content == "Bốn ý").Id, 1),
            ]);
            factory.Time.Advance(TimeSpan.FromSeconds(90));
            await client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/question-times",
                new { items = new[] { new { questionId = attempt.Questions.Single(q => q.Content == "Chọn B").Id, seconds = i == 0 ? 72 : 30 } } });
            await client.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
            attempts.Add((attempt.AttemptId, userName));
        }

        orders.Distinct().Should().HaveCountGreaterThan(1, "đề phải thật sự được xáo");
        var matrix = (await kit.Admin.GetJsonAsync<Matrix>($"/api/admin/exams/{exam.Id}/results/matrix")).Body.Data!;
        matrix.Questions.Select(q => q.Order).Should().Equal(Enumerable.Range(1, 11));
        matrix.Questions[0].AverageTimeSeconds.Should().Be(44, "(72 + 30 + 30) / 3");
        foreach (var (id, userName) in attempts)
        {
            var cells = matrix.Rows.Items.Single(r => r.UserName == userName).Cells;
            cells.Select((c, i) => (i + 1, c!.State)).Where(x => x.State != "BLANK").Should().Equal((1, "CORRECT"), (8, "WRONG"), (11, "WRONG"));
            var detail = (await kit.Admin.GetJsonAsync<PopupDetail>($"/api/admin/attempts/{id}")).Body.Data!;
            foreach (var answer in detail.Answers)
            {
                matrix.Questions[answer.QuestionOrder - 1].ContentPreview.Should().Be(answer.Content);
            }
        }
    }

    /// <summary>201-13, 15; 203-01 đến 04.</summary>
    [Fact]
    public async Task Versions_are_separate_and_permissions_are_split()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");
        var other = await kit.CreatePublishedExamAsync();
        var (both, _, bothName) = await kit.CreateStudentAsync();
        var (oldOnly, _, oldName) = await kit.CreateStudentAsync();
        foreach (var student in new[] { both, oldOnly })
        {
            var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
            await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        }

        var (_, draft) = await kit.Admin.PostJsonAsync<VersionDetail>($"/api/exams/{exam.Id}/versions", new { copyFromVersionId = exam.PublishedVersionId });
        var url = $"/api/admin/exams/{exam.Id}/results/matrix";
        (await kit.Admin.GetJsonAsync<Matrix>($"{url}?versionId={draft.Data!.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound, "bản nháp");
        (await kit.Admin.GetJsonAsync<Matrix>($"{url}?versionId={other.PublishedVersionId}")).Response.StatusCode.Should().Be(HttpStatusCode.NotFound, "đề khác");
        await kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/versions/{draft.Data.Id}/publish");
        var second = await AttemptTestKit.StartAsync(both, exam.Id);
        await AttemptTestKit.SaveAllCorrectAsync(both, second);
        await both.PostJsonAsync<object>($"/api/student/attempts/{second.AttemptId}/submit");

        var current = (await kit.Admin.GetJsonAsync<Matrix>(url)).Body.Data!;
        var old = (await kit.Admin.GetJsonAsync<Matrix>($"{url}?versionId={exam.PublishedVersionId}")).Body.Data!;
        current.VersionNumber.Should().Be(2);
        current.Rows.Items.Select(r => r.UserName).Should().Equal(bothName);
        old.Rows.Items.Select(r => r.UserName).Should().Equal(oldName);
        current.Versions.Select(v => (v.VersionNumber, v.ResultCount)).Should().Equal((2, 1), (1, 1));

        var stats = $"/api/admin/reports/question-statistics?examId={exam.Id}";
        var popup = $"/api/admin/attempts/{second.AttemptId}";
        foreach (var (permissions, matrixStatus, statsStatus, popupStatus) in new[]
        {
            (new[] { "Exam.View", "Report.View" }, HttpStatusCode.Forbidden, HttpStatusCode.OK, HttpStatusCode.Forbidden),
            (["Exam.View", "Result.View"], HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
            (["Exam.View", "Result.View", "Attempt.View"], HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.OK),
            (["Exam.View"], HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
        })
        {
            var (staff, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, permissions);
            (await staff.GetJsonAsync<object>(url)).Response.StatusCode.Should().Be(matrixStatus);
            (await staff.GetJsonAsync<object>(stats)).Response.StatusCode.Should().Be(statsStatus);
            (await staff.GetJsonAsync<object>(popup)).Response.StatusCode.Should().Be(popupStatus);
            // 211-03: xem lượt thi không kèm quyền thao tác
            foreach (var action in new[] { "extend", "force-submit", "cancel" })
            {
                (await staff.PostJsonAsync<object>($"{popup}/{action}", new { minutes = 5, reason = "Thử" })).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            }
        }
    }

    public sealed record PopupAnswer(int Order, int QuestionOrder, string Content);

    public sealed record PopupDetail(List<PopupAnswer> Answers);
}
