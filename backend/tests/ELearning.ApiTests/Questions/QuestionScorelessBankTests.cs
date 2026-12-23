using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClosedXML.Excel;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Questions;

public sealed record ExcelImportView(bool Imported, int TotalRows, int ValidRows, int ImportedCount);

/// <summary>Ngân hàng câu hỏi không có điểm (D-82).</summary>
[Collection(ApiCollection.Name)]
public class QuestionScorelessBankTests(ApiFactory factory)
{
    /// <summary>AC-16.</summary>
    [Fact]
    public async Task Default_score_is_ignored_on_input_absent_on_output_and_untouched_in_the_database()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (created, body) = await kit.Admin.PostJsonAsync<QuestionDetail>("/api/questions", Number("Câu cũ", 0.3));
        var id = body.Data!.Id;
        created.StatusCode.Should().Be(HttpStatusCode.Created, "client cũ gửi điểm không hợp lệ cũng chỉ bị bỏ qua");
        (await StoredScoreAsync(id)).Should().Be(1m);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
            await db.Database.ExecuteSqlAsync($"""UPDATE "Questions" SET "DefaultScore" = 2.5 WHERE "Id" = {id}""");
        }

        var (updated, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/questions/{id}", new
        {
            content = "Câu cũ đã sửa",
            questionType = "FILL_IN",
            answerDataType = "NUMBER",
            correctAnswerNumber = 2,
            defaultScore = 9,
            rowVersion = body.Data.RowVersion,
        });

        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredScoreAsync(id)).Should().Be(2.5m, "sửa câu không ghi đè điểm cũ");
        foreach (var url in new[] { $"/api/questions/{id}", "/api/questions?pageSize=5" })
        {
            var json = await kit.Admin.GetStringAsync(new Uri(url, UriKind.Relative));
            AttemptTestKit.AllPropertyNames(json).Should().Contain("questionType").And.NotContain(["defaultScore", "score"]);
        }
    }

    /// <summary>AC-14, AC-15: bản xem trước trả điểm trong đề; điểm sai chặn cả file.</summary>
    [Fact]
    public async Task Markdown_preview_returns_the_exam_score_and_an_invalid_one_blocks_the_file()
    {
        var kit = await ExamFileKit.CreateAsync(factory);

        var preview = await kit.ImportAsync(ExamFileKit.SingleChoice(["0.2", null, "0,05"]), dryRun: true);
        preview.Questions.Select(q => q.Score).Should().Equal(0.2m, null, 0.05m);
        preview.TotalScore.Should().Be(0.25m);

        foreach (var score in new[] { "0", "0.125", "101", "hai" })
        {
            var result = await kit.ImportAsync(ExamFileKit.SingleChoice(["0.2", score]));
            result.Imported.Should().BeFalse();
            result.QuestionSetId.Should().BeNull();
            result.Questions[0].QuestionId.Should().BeNull();
            result.Questions[1].Issues.Should().ContainSingle(i => i.Code == "SCORE_INVALID" && i.Line == 13);
        }
    }

    /// <summary>AC-17.</summary>
    [Fact]
    public async Task Excel_template_has_no_score_column_and_old_files_with_one_still_import()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var template = await kit.Admin.GetByteArrayAsync(new Uri("/api/questions/import/template", UriKind.Relative));
        using (var workbook = new XLWorkbook(new MemoryStream(template)))
        {
            workbook.Worksheet(1).Row(1).CellsUsed().Select(c => c.GetString()).Should().Contain("Nội dung").And.NotContain("Điểm");
            workbook.Worksheet("HuongDan").Column(1).CellsUsed().Select(c => c.GetString()).Should().NotContain("Điểm");
        }

        var (_, examples) = await ImportAsync(kit.Admin, template, dryRun: true);
        examples.Data!.ValidRows.Should().Be(examples.Data.TotalRows, "các dòng ví dụ của file mẫu phải nhập được");

        using var old = new XLWorkbook();
        var sheet = old.Worksheets.Add("CauHoi");
        string[][] rows =
        [
            ["Loại", "Nội dung", "Kiểu đáp án", "Đáp án số", "Điểm"],
            ["FILL_IN", "File cũ một", "NUMBER", "1", "0,3"],
            ["FILL_IN", "File cũ hai", "NUMBER", "2", "hai điểm"],
        ];
        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                sheet.Cell(r + 1, c + 1).Value = rows[r][c];
            }
        }

        using var stream = new MemoryStream();
        old.SaveAs(stream);
        var (_, imported) = await ImportAsync(kit.Admin, stream.ToArray(), dryRun: false);
        imported.Data!.Should().Match<ExcelImportView>(r => r.Imported && r.ImportedCount == 2);
    }

    private static object Number(string content, double defaultScore) =>
        new { content, questionType = "FILL_IN", answerDataType = "NUMBER", correctAnswerNumber = 1, defaultScore };

    private async Task<decimal> StoredScoreAsync(Guid id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        return await db.Database.SqlQuery<decimal>($"""SELECT "DefaultScore" AS "Value" FROM "Questions" WHERE "Id" = {id}""").SingleAsync();
    }

    private static async Task<(HttpResponseMessage Response, Envelope<ExcelImportView> Body)> ImportAsync(HttpClient client, byte[] bytes, bool dryRun)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "cau-hoi.xlsx");
        var response = await client.PostAsync(new Uri($"/api/questions/import?dryRun={(dryRun ? "true" : "false")}", UriKind.Relative), form);
        var text = await response.Content.ReadAsStringAsync();
        return (response, JsonSerializer.Deserialize<Envelope<ExcelImportView>>(text, ApiClientExtensions.Json)!);
    }
}
