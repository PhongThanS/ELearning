using System.Globalization;
using System.Net;
using System.Text;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Exams;

public sealed record FileQuestion(int Index, int Line, Guid? QuestionId, decimal? Score, List<FileIssue> Issues);

public sealed record FileIssue(int? Line, string Code);

public sealed record FileImport(bool Imported, decimal TotalScore, Guid? QuestionSetId, List<FileQuestion> Questions)
{
    public List<Guid> Ids => Questions.ConvertAll(q => q.QuestionId!.Value);
}

public sealed record PoolRuleView(
    Guid Id, int DrawCount, decimal ScorePerQuestion, int CandidateCount, Guid? QuestionSetId, string? QuestionSetName);

public sealed record ScoredVersion(
    Guid Id, string Status, int QuestionCount, decimal MaxScore, int MissingScoreCount,
    List<ScoredVersionQuestion> Questions, List<PoolRuleView> PoolRules);

public sealed record ScoredVersionQuestion(
    Guid Id, int Order, Guid? SourceQuestionId, string Content, string QuestionType, decimal Score, Guid? PoolRuleId);

public sealed record ScoredQuestionItem(Guid QuestionId, decimal? Score);

/// <summary>Nhập file đề .md rồi lập đề từ file đó (D-81, D-82).</summary>
internal sealed class ExamFileKit(AttemptTestKit kit)
{
    public static async Task<ExamFileKit> CreateAsync(ApiFactory factory) => new(await AttemptTestKit.CreateAsync(factory));

    public HttpClient Admin => kit.Admin;

    public AttemptTestKit Attempts => kit;

    /// <summary>File toàn câu trắc nghiệm, đáp án luôn là B. <paramref name="scores"/>: null = không ghi <c>@score</c>.</summary>
    public static string SingleChoice(IEnumerable<string?> scores, string? title = null)
    {
        var text = Header(title);
        var index = 0;
        foreach (var score in scores)
        {
            index++;
            text.Append(CultureInfo.InvariantCulture, $"\n@question: {index}\n@type: SINGLE_CHOICE\n");
            if (score is not null)
            {
                text.Append("@score: ").Append(score).Append('\n');
            }

            text.Append(CultureInfo.InvariantCulture, $"@content: Câu {index} của file\n@option A: Sai\n@option B: Đúng\n@answer: B\n");
        }

        return text.ToString();
    }

    public static string SingleChoice(int count, string? score, string? title = null) =>
        SingleChoice(Enumerable.Repeat(score, count), title);

    /// <summary>2 trắc nghiệm mức 1, 1 trả lời số mức 2, 1 tự luận.</summary>
    public static string Mixed() => Header("Đề trộn").Append("""

        @question: 1
        @type: SINGLE_CHOICE
        @score: 0.2
        @difficulty: 1
        @content: Trắc nghiệm một
        @option A: Sai
        @option B: Đúng
        @answer: B

        @question: 2
        @type: SINGLE_CHOICE
        @score: 0.2
        @difficulty: 1
        @content: Trắc nghiệm hai
        @option A: Sai
        @option B: Đúng
        @answer: B

        @question: 3
        @type: NUMBER
        @score: 0.5
        @difficulty: 2
        @content: Trả lời số
        @answer: 3

        @question: 4
        @type: ESSAY
        @content: Trình bày lời giải
        @explanation: LOIGIAI-MAU
        """).ToString();

    public async Task<FileImport> ImportAsync(string markdown, string? fileName = "btvn.md", Guid? categoryId = null, bool dryRun = false)
    {
        var (response, body) = await Admin.PostJsonAsync<FileImport>(
            "/api/questions/import-markdown", new { markdown, fileName, categoryId, dryRun });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return body.Data!;
    }

    /// <summary>Đề nháp trống, trả về đường dẫn của phiên bản nháp.</summary>
    public async Task<(ExamDetail Exam, string VersionUrl)> CreateDraftAsync(
        string kind = "GRADED", string? essayGradingMode = null, int maxAttempts = 1)
    {
        var (response, exam) = await Admin.PostJsonAsync<ExamDetail>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("FILE-"),
            name = "Bài tập về nhà",
            kind,
            maxAttempts,
            accessMode = "PUBLIC",
            durationMinutes = 30,
            reviewPolicy = "NEVER",
            scoreVisibility = "IMMEDIATE",
            essayGradingMode,
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (exam.Data!, $"/api/exams/{exam.Data!.Id}/versions/{exam.Data.DraftVersionId}");
    }

    public async Task<ScoredVersion> AddItemsAsync(string versionUrl, FileImport file)
    {
        var (response, body) = await Admin.PostJsonAsync<ScoredVersion>(
            $"{versionUrl}/questions", new { items = file.Questions.ConvertAll(q => new ScoredQuestionItem(q.QuestionId!.Value, q.Score)) });
        response.StatusCode.Should().Be(HttpStatusCode.OK, Codes(body));
        return body.Data!;
    }

    public Task<(HttpResponseMessage Response, Envelope<ScoredVersion> Body)> AddRuleAsync(string versionUrl, object rule) =>
        Admin.PostJsonAsync<ScoredVersion>($"{versionUrl}/pool-rules", rule);

    public async Task<ScoredVersion> VersionAsync(string versionUrl) =>
        (await Admin.GetJsonAsync<ScoredVersion>(versionUrl)).Body.Data!;

    public async Task PublishAsync(string versionUrl)
    {
        var (response, body) = await Admin.PostJsonAsync<object>($"{versionUrl}/publish");
        response.StatusCode.Should().Be(HttpStatusCode.OK, Codes(body));
    }

    public static string Codes<T>(Envelope<T> body) => string.Join(",", body.Errors.Select(e => $"{e.Field}:{e.Code}"));

    private static StringBuilder Header(string? title)
    {
        var text = new StringBuilder("@format: elearning-exam/1\n");
        return title is null ? text : text.Append("@title: ").Append(title).Append('\n');
    }
}
