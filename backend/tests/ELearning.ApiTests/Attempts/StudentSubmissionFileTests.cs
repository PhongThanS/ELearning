using System.Net;

namespace ELearning.ApiTests.Attempts;

/// <summary>File .md bài làm của học sinh và JSON phía học sinh (D-80; AC-530 tới AC-532).</summary>
[Collection(ApiCollection.Name)]
public class StudentSubmissionFileTests(ApiFactory factory)
{
    private static readonly object Statements = new
    {
        content = "Xét các mệnh đề",
        questionType = "TRUE_FALSE",
        explanation = "LOIGIAI-DUNGSAI",
        options = new[]
        {
            new { optionCode = "A", content = "a", isCorrect = true }, new { optionCode = "B", content = "b", isCorrect = false },
            new { optionCode = "C", content = "c", isCorrect = false }, new { optionCode = "D", content = "d", isCorrect = true },
        },
    };

    [Theory]
    [InlineData("AFTER_SUBMIT", "IMMEDIATE", "MANUAL")]
    [InlineData("AFTER_SUBMIT", "IMMEDIATE", "NONE")]
    [InlineData("NEVER", "HIDDEN", "MANUAL")]
    public async Task File_has_only_the_students_own_answers(string reviewPolicy, string scoreVisibility, string mode)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync(
            reviewPolicy: reviewPolicy, scoreVisibility: scoreVisibility, essayGradingMode: mode, extraQuestions: [Statements, EssaySubmissionKit.Essay()]);
        var (student, _, userName) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        var essay = attempt.Questions.Single(q => q.Type == "ESSAY");
        Guid Id(string content) => attempt.Questions.Single(q => q.Content == content).Id;
        // Mọi câu tự chấm đều sai: file không được để lộ "Hà Nội", "3,5" hay chữ B
        await AttemptTestKit.SaveAsync(student, attempt,
        [
            AttemptTestKit.Merge(new { selectedOptions = new[] { "C" } }, Id("Chọn B"), 1),
            AttemptTestKit.Merge(new { answerText = "Huế | <b>x</b>" }, Id("Thủ đô?"), 1),
            AttemptTestKit.Merge(new { answerText = "{\"A\":false,\"B\":true}" }, Id("Xét các mệnh đề"), 1),
            AttemptTestKit.Merge(new { answerText = "Dòng 1\nDòng 2" }, essay.Id, 1),
        ]);
        await EssaySubmissionKit.UploadAsync(student, attempt.AttemptId, essay.Id, EssaySubmissionKit.Png);

        var url = $"/api/student/results/{attempt.AttemptId}/submission-file";
        (await student.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "lượt đang làm");
        var submitted = await student.PostAsync($"/api/student/attempts/{attempt.AttemptId}/submit", null);
        var response = await student.GetAsync(url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/markdown");
        response.Content.Headers.ContentDisposition!.FileName.Should().StartWith($"bai-lam_{userName}_").And.EndWith(".md");
        var md = await response.Content.ReadAsStringAsync();
        md.Should().Contain("# Bài nộp: Đề làm bài").And.Contain("**Đã trả lời:** 4/7 câu").And.Contain("| 1 | C |").And.Contain("| 2 | — |")
            .And.Contain("| 4 | Huế \\| \\<b>x\\</b> |").And.Contain("| 6 | S | Đ | — | — |").And.Contain("**Câu 7:** 1 ảnh").And.Contain("  > Dòng 1\n  > Dòng 2");
        md.Should().NotContainAny("✓", "✗", "Đáp án", "điểm", "Điểm", "câu đúng", "Hà Nội", "3,5", "LOIGIAI", "B là đáp án đúng", "ket-qua");

        var json = await submitted.Content.ReadAsStringAsync();
        json.Should().NotContain("@", "không có email giáo viên");
        if (reviewPolicy == "NEVER" || mode == "MANUAL")
        {
            AttemptTestKit.AllPropertyNames(json).Should()
                .NotContain(["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation"]);
        }
    }

    [Fact]
    public async Task Someone_elses_file_is_not_found()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var exam = await kit.CreatePublishedExamAsync();
        var (owner, _, _) = await kit.CreateStudentAsync();
        var (stranger, _, _) = await kit.CreateStudentAsync();
        var attempt = await AttemptTestKit.StartAsync(owner, exam.Id);
        await owner.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");

        (await stranger.GetAsync($"/api/student/results/{attempt.AttemptId}/submission-file")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.GetAsync($"/api/student/results/{attempt.AttemptId}/submission-file")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
