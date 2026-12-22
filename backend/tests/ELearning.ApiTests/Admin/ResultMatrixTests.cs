using System.Net;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;

namespace ELearning.ApiTests.Admin;

public sealed record MatrixVersion(Guid VersionId, int VersionNumber, int ResultCount);

public sealed record MatrixQuestion(
    Guid ExamQuestionId, int Order, string Type, bool IsVoided, string ContentPreview, int AttemptCount, int? CorrectCount, int? AverageTimeSeconds);

public sealed record MatrixCell(string State, int? TimeSpentSeconds);

public sealed record MatrixRow(Guid AttemptId, string UserName, int AttemptNumber, decimal TotalScore, decimal MaxScore, List<MatrixCell?> Cells);

public sealed record Matrix(Guid VersionId, int VersionNumber, List<MatrixVersion> Versions, List<MatrixQuestion> Questions, Paged<MatrixRow> Rows);

public sealed record OrderedAnswer(int Order, int QuestionOrder, string Type);

public sealed record OrderedDetail(List<OrderedAnswer> Answers);

/// <summary>Bảng học sinh × câu ở tab Thống kê (D-76; AC-201, AC-202, AC-203).</summary>
[Collection(ApiCollection.Name)]
public class ResultMatrixTests(ApiFactory factory)
{
    [Fact]
    public async Task Matrix_uses_official_attempts_and_totals_cover_every_page()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(
            maxAttempts: 2, reviewPolicy: "NEVER", extraQuestions: [new { content = "Trình bày lời giải", questionType = "ESSAY" }], essayGradingMode: "NONE");
        var (good, _, goodName) = await kit.CreateStudentAsync();
        var (weak, _, weakName) = await kit.CreateStudentAsync();

        // Học viên giỏi: lượt 1 bỏ trống, lượt 2 đúng hết; điểm chính thức là lượt cao nhất (D-08)
        var firstTry = await AttemptTestKit.StartAsync(good, exam.Id);
        await good.PostJsonAsync<object>($"/api/student/attempts/{firstTry.AttemptId}/submit");
        var best = await AttemptTestKit.StartAsync(good, exam.Id);
        var scored = best.Questions.Where(q => q.Type != "ESSAY").OrderBy(q => q.Order).ToList();
        await AttemptTestKit.SaveAsync(good, best, scored.Select((q, i) => AttemptTestKit.Merge(AttemptTestKit.CorrectAnswers[i], q.Id, 1)));
        await good.PostJsonAsync<object>($"/api/student/attempts/{best.AttemptId}/submit");

        // Học viên yếu: câu 1 đúng, câu 2 sai, còn lại bỏ trống
        var weakTry = await AttemptTestKit.StartAsync(weak, exam.Id);
        await AttemptTestKit.SaveAsync(weak, weakTry,
        [
            AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, weakTry.Questions.Single(q => q.Content == "Chọn B").Id, 1),
            AttemptTestKit.Merge(new { selectedOptions = new[] { "B" } }, weakTry.Questions.Single(q => q.Content == "Chọn A và C").Id, 1),
        ]);
        await weak.PostJsonAsync<object>($"/api/student/attempts/{weakTry.AttemptId}/submit");

        var url = $"/api/admin/exams/{exam.Id}/results/matrix";
        var (response, body) = await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=1");
        var (_, second) = await kit.Admin.GetJsonAsync<Matrix>($"{url}?pageSize=1&page=2");
        var (_, ascending) = await kit.Admin.GetJsonAsync<Matrix>($"{url}?sortBy=totalScore&sortDir=asc");
        var (_, byName) = await kit.Admin.GetJsonAsync<Matrix>($"{url}?sortBy=userName");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var matrix = body.Data!;
        matrix.VersionId.Should().Be(exam.PublishedVersionId!.Value);
        matrix.Versions.Should().ContainSingle().Which.ResultCount.Should().Be(2);
        matrix.Rows.TotalCount.Should().Be(2);
        var top = matrix.Rows.Items.Should().ContainSingle().Subject;
        (top.UserName, top.AttemptId, top.AttemptNumber, top.TotalScore).Should().Be((goodName, best.AttemptId, 2, 6m));
        top.Cells.Select(c => c!.State).Should().Equal("CORRECT", "CORRECT", "CORRECT", "CORRECT", "CORRECT", "ESSAY");
        second.Data!.Rows.Items.Single().Cells.Select(c => c!.State).Should().Equal("CORRECT", "WRONG", "BLANK", "BLANK", "BLANK", "ESSAY");

        // Tổng theo câu tính trên mọi lượt chính thức, không chỉ một dòng của trang đang xem
        matrix.Questions.Select(q => q.Order).Should().Equal(1, 2, 3, 4, 5, 6);
        matrix.Questions.Select(q => q.AttemptCount).Should().OnlyContain(n => n == 2);
        matrix.Questions.Select(q => q.CorrectCount).Should().Equal(2, 1, 1, 1, 1, null);
        ascending.Data!.Rows.Items.Select(r => r.UserName).Should().Equal(weakName, goodName);
        byName.Data!.Rows.Items.Select(r => r.UserName).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Voided_question_has_no_correct_count()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var url = $"/api/admin/exams/{exam.Id}/results/matrix";
        var (_, before) = await kit.Admin.GetJsonAsync<Matrix>(url);
        var first = before.Data!.Questions[0];

        await kit.Admin.PostJsonAsync<object>(
            $"/api/exams/{exam.Id}/versions/{exam.PublishedVersionId}/questions/{first.ExamQuestionId}/void", new { reason = "Câu lỗi" });
        var (_, after) = await kit.Admin.GetJsonAsync<Matrix>(url);

        first.CorrectCount.Should().Be(0);
        after.Data!.Questions[0].Should().Match<MatrixQuestion>(q => q.IsVoided && q.CorrectCount == null && q.AttemptCount == 1);
        after.Data.Questions[1].CorrectCount.Should().Be(0);
    }

    [Fact]
    public async Task Matrix_leaves_cells_empty_for_questions_not_drawn_and_matches_attempt_detail_order()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, category) = await kit.Admin.PostJsonAsync<CreatedId>(
            "/api/question-categories", new { code = ApiClientExtensions.UniqueName("CDM-"), name = "Chuyên đề ma trận" });
        for (var i = 0; i < 4; i++)
        {
            await kit.Admin.PostJsonAsync<object>("/api/questions", new
            {
                content = $"Câu kho {i}",
                categoryId = category.Data!.Id,
                questionType = "SINGLE_CHOICE",
                options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
            });
        }

        var (_, exam) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("MTX-"),
            name = "Đề rút câu",
            maxAttempts = 1,
            accessMode = "PUBLIC",
            durationMinutes = 30,
            passPercentage = 50,
            reviewPolicy = "NEVER",
            scoreVisibility = "IMMEDIATE",
        });
        var versionUrl = $"/api/exams/{exam.Data!.Id}/versions/{exam.Data.DraftVersionId}";
        var (rule, _) = await kit.Admin.PostJsonAsync<object>(
            $"{versionUrl}/pool-rules", new { categoryIds = new[] { category.Data!.Id }, drawCount = 2, scorePerQuestion = 1 });
        rule.IsSuccessStatusCode.Should().BeTrue();
        (await kit.Admin.PostJsonAsync<object>($"{versionUrl}/publish")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);
        var (student, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Data.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        var (_, body) = await kit.Admin.GetJsonAsync<Matrix>($"/api/admin/exams/{exam.Data.Id}/results/matrix");
        var (_, detail) = await kit.Admin.GetJsonAsync<OrderedDetail>($"/api/admin/attempts/{attempt.AttemptId}");

        var matrix = body.Data!;
        matrix.Questions.Should().HaveCount(4);
        matrix.Questions.Sum(q => q.AttemptCount).Should().Be(2);
        var cells = matrix.Rows.Items.Single().Cells;
        cells.Count(c => c is null).Should().Be(2);
        var drawn = matrix.Questions.Where((_, i) => cells[i] is not null).Select(q => q.Order).ToList();
        detail.Data!.Answers.Select(a => a.QuestionOrder).Should().BeEquivalentTo(drawn);
    }

    [Fact]
    public async Task Matrix_validates_sort_version_and_permission()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (student, _, _) = await kit.CreateStudentAsync();
        var url = $"/api/admin/exams/{exam.Id}/results/matrix";

        var (empty, emptyBody) = await kit.Admin.GetJsonAsync<Matrix>(url);
        empty.StatusCode.Should().Be(HttpStatusCode.OK);
        emptyBody.Data!.Rows.Items.Should().BeEmpty();
        emptyBody.Data.Questions.Should().HaveCount(5).And.OnlyContain(q => q.AttemptCount == 0 && q.CorrectCount == 0);

        (await kit.Admin.GetJsonAsync<object>($"{url}?sortBy=password")).Item1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await kit.Admin.GetJsonAsync<object>($"{url}?versionId={Guid.NewGuid()}")).Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await kit.Admin.GetJsonAsync<object>($"/api/admin/exams/{Guid.NewGuid()}/results/matrix")).Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await student.GetJsonAsync<object>(url)).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    public sealed record CreatedId(Guid Id);
}
