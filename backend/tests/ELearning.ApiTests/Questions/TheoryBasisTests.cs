using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClosedXML.Excel;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Questions;

/// <summary>Gợi ý của câu hỏi (D-48): nhập tay, import Excel / Markdown, mở khi đang làm đề luyện (D-63) hoặc khi xem lại.</summary>
[Collection(ApiCollection.Name)]
public class TheoryBasisTests(ApiFactory factory)
{
    private const string Theory = "Định lý Py-ta-go: $a^2 + b^2 = c^2$.";

    [Theory]
    [InlineData("PRACTICE", "AFTER_SUBMIT", true)]
    [InlineData("PRACTICE", "NEVER", false)]
    [InlineData("GRADED", "AFTER_SUBMIT", false)]
    public async Task Student_sees_theory_only_in_practice_exams_when_review_is_allowed(string kind, string reviewPolicy, bool visible)
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var admin = kit.Admin;
        var (created, question) = await admin.PostJsonAsync<JsonElement>("/api/questions", new
        {
            content = "Cạnh huyền của tam giác vuông 3 - 4 là?",
            contentFormat = "MARKDOWN",
            questionType = "SINGLE_CHOICE",
            options = new[] { new { content = "5", isCorrect = true }, new { content = "7", isCorrect = false } },
            theoryBasis = Theory,
        });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        question.Data.GetProperty("theoryBasis").GetString().Should().Be(Theory);

        var (_, exam) = await admin.PostJsonAsync<JsonElement>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("THEORY-"),
            name = "Đề có cơ sở lý thuyết",
            maxAttempts = 1,
            accessMode = "PUBLIC",
            kind,
            durationMinutes = 30,
            reviewPolicy,
            scoreVisibility = "IMMEDIATE",
        });
        var examId = exam.Data.GetProperty("id").GetGuid();
        var versionUrl = $"/api/exams/{examId}/versions/{exam.Data.GetProperty("draftVersionId").GetGuid()}";
        await admin.PostJsonAsync<object>($"{versionUrl}/questions", new { questionIds = new[] { question.Data.GetProperty("id").GetGuid() }, score = 1 });
        var (publish, _) = await admin.PostJsonAsync<object>($"{versionUrl}/publish");
        publish.StatusCode.Should().Be(HttpStatusCode.OK);

        var (student, _, _) = await kit.CreateStudentAsync();
        var start = await student.PostAsync(new Uri($"/api/student/exams/{examId}/start", UriKind.Relative), null);
        var startJson = await start.Content.ReadAsStringAsync();
        var attemptId = JsonElement.Parse(startJson).GetProperty("data").GetProperty("attemptId").GetGuid();
        var submit = await student.PostAsync(new Uri($"/api/student/attempts/{attemptId}/submit", UriKind.Relative), null);
        var resultJson = await submit.Content.ReadAsStringAsync();

        startJson.Should().NotContain("theoryBasis").And.NotContain("Py-ta-go", "chưa bấm mở thì không trả gợi ý");
        submit.StatusCode.Should().Be(HttpStatusCode.OK);
        if (visible)
        {
            var review = JsonElement.Parse(resultJson).GetProperty("data").GetProperty("questions")[0];
            review.GetProperty("theoryBasis").GetString().Should().Be(Theory);
        }
        else
        {
            resultJson.Should().NotContain("Py-ta-go");
        }

        // Đề tính điểm vẫn cho xem lại bài như thường, chỉ không có gợi ý (D-58)
        if (kind == "GRADED")
        {
            JsonElement.Parse(resultJson).GetProperty("data").GetProperty("reviewAvailable").GetBoolean().Should().BeTrue();
        }
    }

    [Fact]
    public async Task Hints_can_be_opened_while_taking_a_practice_exam()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (start, student, attemptId) = await StartPracticeAsync(kit, hintsEnabled: true, maxHints: 1);
        var questions = start.GetProperty("questions");
        var first = questions[0].GetProperty("id").GetGuid();
        var second = questions[1].GetProperty("id").GetGuid();
        string HintUrl(Guid questionId) => $"/api/student/attempts/{attemptId}/questions/{questionId}/hint";

        start.ToString().Should().NotContain("Py-ta-go", "chưa mở thì không trả nội dung gợi ý");
        start.GetProperty("hintLimit").GetInt32().Should().Be(1);
        questions[0].GetProperty("hintAvailable").GetBoolean().Should().BeTrue();

        var (opened, openedBody) = await student.PostJsonAsync<JsonElement>(HintUrl(first));
        var (again, againBody) = await student.PostJsonAsync<JsonElement>(HintUrl(first));
        var (over, overBody) = await student.PostJsonAsync<JsonElement>(HintUrl(second));
        var (_, resumed) = await student.GetJsonAsync<JsonElement>($"/api/student/attempts/{attemptId}");

        opened.StatusCode.Should().Be(HttpStatusCode.OK);
        openedBody.Data.GetProperty("theoryBasis").GetString().Should().Be(Theory);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        againBody.Data.GetProperty("hintsUsed").GetInt32().Should().Be(1, "mở lại câu cũ không tính thêm");
        over.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        overBody.Errors.Should().Contain(e => e.Code == "HINT_LIMIT_REACHED");
        resumed.Data.GetProperty("hintsUsed").GetInt32().Should().Be(1);
        resumed.Data.GetProperty("questions")[0].GetProperty("theoryBasis").GetString().Should().Be(Theory);
        resumed.Data.GetProperty("questions")[1].TryGetProperty("theoryBasis", out _).Should().BeFalse();
        resumed.Data.ToString().Should().NotContain("isCorrect").And.NotContain("explanation");

        // Nộp rồi thì xem lại thấy hết gợi ý, kể cả câu vượt giới hạn; không còn bấm mở
        var (_, submitted) = await student.PostJsonAsync<JsonElement>($"/api/student/attempts/{attemptId}/submit");
        var (afterSubmit, _) = await student.PostJsonAsync<JsonElement>(HintUrl(second));
        var review = submitted.Data.GetProperty("questions");
        review[0].GetProperty("theoryBasis").GetString().Should().Be(Theory);
        review[1].GetProperty("theoryBasis").GetString().Should().Be(Theory);
        afterSubmit.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Graded_exams_have_no_hint_while_taking()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (start, student, attemptId) = await StartPracticeAsync(kit, hintsEnabled: true, maxHints: null, kind: "GRADED");
        var questionId = start.GetProperty("questions")[0].GetProperty("id").GetGuid();

        var (opened, _) = await student.PostJsonAsync<JsonElement>($"/api/student/attempts/{attemptId}/questions/{questionId}/hint");

        start.ToString().Should().NotContain("Py-ta-go");
        start.GetProperty("questions")[0].GetProperty("hintAvailable").GetBoolean().Should().BeFalse();
        opened.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Turned_off_hints_are_never_returned()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (start, student, attemptId) = await StartPracticeAsync(kit, hintsEnabled: false, maxHints: null);
        var questionId = start.GetProperty("questions")[0].GetProperty("id").GetGuid();

        var (opened, _) = await student.PostJsonAsync<JsonElement>($"/api/student/attempts/{attemptId}/questions/{questionId}/hint");
        var (_, submitted) = await student.PostJsonAsync<JsonElement>($"/api/student/attempts/{attemptId}/submit");

        start.GetProperty("questions")[0].GetProperty("hintAvailable").GetBoolean().Should().BeFalse();
        opened.StatusCode.Should().Be(HttpStatusCode.NotFound);
        submitted.Data.ToString().Should().NotContain("Py-ta-go");
    }

    /// <summary>Đề 2 câu đều có gợi ý, một học viên bắt đầu làm; trả về lượt thi.</summary>
    private static async Task<(JsonElement Start, HttpClient Student, Guid AttemptId)> StartPracticeAsync(
        AttemptTestKit kit, bool hintsEnabled, int? maxHints, string kind = "PRACTICE")
    {
        var admin = kit.Admin;
        var questionIds = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var (_, question) = await admin.PostJsonAsync<JsonElement>("/api/questions", new
            {
                content = $"Câu {i}: cạnh huyền của tam giác vuông 3 - 4 là?",
                questionType = "SINGLE_CHOICE",
                options = new[] { new { content = "5", isCorrect = true }, new { content = "7", isCorrect = false } },
                theoryBasis = Theory,
            });
            questionIds.Add(question.Data.GetProperty("id").GetGuid());
        }

        var (_, exam) = await admin.PostJsonAsync<JsonElement>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("HINT-"),
            name = "Đề luyện có gợi ý",
            maxAttempts = 1,
            accessMode = "PUBLIC",
            kind,
            durationMinutes = 30,
            reviewPolicy = "AFTER_SUBMIT",
            scoreVisibility = "IMMEDIATE",
            hintsEnabled,
            maxHints,
        });
        var examId = exam.Data.GetProperty("id").GetGuid();
        var versionUrl = $"/api/exams/{examId}/versions/{exam.Data.GetProperty("draftVersionId").GetGuid()}";
        await admin.PostJsonAsync<object>($"{versionUrl}/questions", new { questionIds, score = 1 });
        await admin.PostJsonAsync<object>($"{versionUrl}/publish");

        var (student, _, _) = await kit.CreateStudentAsync();
        var (_, start) = await student.PostJsonAsync<JsonElement>($"/api/student/exams/{examId}/start");
        return (start.Data, student, start.Data.GetProperty("attemptId").GetGuid());
    }

    [Fact]
    public async Task Excel_and_markdown_import_keep_the_theory()
    {
        var admin = factory.CreateHttpsClient();
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        var excelCode = ApiClientExtensions.UniqueName("TH-");

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("CauHoi");
        string[] headers = ["Mã", "Loại", "Nội dung", "Đáp án đúng", "Cơ sở lý thuyết"];
        string[] values = [excelCode, "TRUE_FALSE", "Tổng ba góc của tam giác bằng 180 độ.", "Đúng", Theory];
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
            sheet.Cell(2, i + 1).Value = values[i];
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(stream.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "cau-hoi.xlsx");
        var excel = await admin.PostAsync(new Uri("/api/questions/import?dryRun=false", UriKind.Relative), form);
        var excelList = await ReadTheoryAsync(admin, excelCode);

        var markdown = "@format: elearning-exam/1\n@question: 1\n@type: ESSAY\n@score: 1\n@content: Chứng minh.\n@theory:\n" + Theory + "\n";
        var (_, category) = await admin.PostJsonAsync<JsonElement>(
            "/api/question-categories", new { code = ApiClientExtensions.UniqueName("THC"), name = "Lý thuyết" });
        var (_, imported) = await admin.PostJsonAsync<JsonElement>(
            "/api/questions/import-markdown",
            new { markdown, dryRun = false, categoryId = category.Data.GetProperty("id").GetGuid() });

        excel.StatusCode.Should().Be(HttpStatusCode.OK, await excel.Content.ReadAsStringAsync());
        excelList.Should().Be(Theory);
        imported.Data.GetProperty("imported").GetBoolean().Should().BeTrue(imported.Data.ToString());
        var (_, list) = await admin.GetJsonAsync<JsonElement>(
            $"/api/questions?categoryId={category.Data.GetProperty("id").GetGuid()}");
        var id = list.Data.GetProperty("items")[0].GetProperty("id").GetGuid();
        var (_, detail) = await admin.GetJsonAsync<JsonElement>($"/api/questions/{id}");
        detail.Data.GetProperty("theoryBasis").GetString().Should().Be(Theory);
    }

    private static async Task<string?> ReadTheoryAsync(HttpClient admin, string code)
    {
        var (_, list) = await admin.GetJsonAsync<JsonElement>($"/api/questions?keyword={code}");
        var id = list.Data.GetProperty("items")[0].GetProperty("id").GetGuid();
        var (_, detail) = await admin.GetJsonAsync<JsonElement>($"/api/questions/{id}");
        return detail.Data.GetProperty("theoryBasis").GetString();
    }
}
