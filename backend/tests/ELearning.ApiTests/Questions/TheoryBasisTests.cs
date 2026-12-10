using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClosedXML.Excel;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Questions;

/// <summary>Cơ sở lý thuyết của câu hỏi (D-48): nhập tay, import Excel / Markdown, chỉ hiện khi được xem lại bài.</summary>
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
        await admin.PostJsonAsync<object>($"{versionUrl}/questions", new { questionIds = new[] { question.Data.GetProperty("id").GetGuid() } });
        var (publish, _) = await admin.PostJsonAsync<object>($"{versionUrl}/publish");
        publish.StatusCode.Should().Be(HttpStatusCode.OK);

        var (student, _, _) = await kit.CreateStudentAsync();
        var start = await student.PostAsync(new Uri($"/api/student/exams/{examId}/start", UriKind.Relative), null);
        var startJson = await start.Content.ReadAsStringAsync();
        var attemptId = JsonElement.Parse(startJson).GetProperty("data").GetProperty("attemptId").GetGuid();
        var submit = await student.PostAsync(new Uri($"/api/student/attempts/{attemptId}/submit", UriKind.Relative), null);
        var resultJson = await submit.Content.ReadAsStringAsync();

        startJson.Should().NotContain("theoryBasis").And.NotContain("Py-ta-go", "đang thi không được thấy cơ sở lý thuyết");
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
