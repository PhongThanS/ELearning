using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Exams;
using ELearning.Application.Questions;
using ELearning.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Questions;

public sealed record PairedQuestionView(Guid Id, string Code, string ContentPreview, string QuestionType, string? CategoryName, bool IsActive);

public sealed record PairView(Guid Id, string Kind, int Similarity, string ImageCheck, PairedQuestionView Left, PairedQuestionView Right)
{
    public Guid Other(Guid questionId) => Left.Id == questionId ? Right.Id : Left.Id;

    public bool Joins(Guid a, Guid b) => (Left.Id == a && Right.Id == b) || (Left.Id == b && Right.Id == a);
}

public sealed record ExamReferenceView(Guid Id, string Name);

public sealed record QuestionUsageView(List<ExamReferenceView> DraftExams, int DraftExamCount, int PublishedExamCount);

public sealed record PairSideView(QuestionDetail Question, string? CreatedByName, QuestionUsageView Usage);

public sealed record PairDetailView(Guid Id, string Kind, int Similarity, string ImageCheck, PairSideView Left, PairSideView Right)
{
    public object RowVersions => new { leftRowVersion = Left.Question.RowVersion, rightRowVersion = Right.Question.RowVersion };
}

public sealed record PairProgressView(int TotalQuestions, int ProcessedQuestions, int OpenPairs);

public sealed record VariantGroupView(Guid? GroupId, int Size, List<PairedQuestionView> Questions);

/// <summary>Tạo câu, dò cặp và gọi API màn "Rà câu trùng" (docs/05-api.md mục 6.3, D-105).</summary>
internal sealed class SimilarPairKit(ApiFactory factory, HttpClient admin)
{
    public const string Pairs = "/api/questions/similar-pairs";
    public const string Groups = "/api/questions/variant-groups";

    public HttpClient Admin => admin;

    public static async Task<SimilarPairKit> CreateAsync(ApiFactory factory)
    {
        var admin = factory.CreateHttpsClient();
        await admin.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        return new SimilarPairKit(factory, admin);
    }

    /// <summary>Một từ không trùng test khác, chỉ gồm chữ cái: chữ số bị coi là số liệu của đề.</summary>
    public static string Word() =>
        string.Concat(Guid.NewGuid().ToString("N").Take(10).Select(c => (char)(char.IsAsciiDigit(c) ? 'g' + (c - '0') : c)));

    public static object Number(string content, decimal answer = 1, Guid? categoryId = null, string? difficulty = null, string[]? tags = null, string? explanation = null) =>
        new
        {
            content,
            contentFormat = "MARKDOWN",
            questionType = "FILL_IN",
            answerDataType = "NUMBER",
            correctAnswerNumber = answer,
            categoryId,
            difficulty,
            tags,
            explanation,
        };

    public static object Choice(string content, params (string Content, bool IsCorrect)[] options) =>
        new { content, questionType = "SINGLE_CHOICE", options = options.Select(o => new { content = o.Content, isCorrect = o.IsCorrect }) };

    public async Task<QuestionDetail> CreateQuestionAsync(object body)
    {
        var (response, created) = await admin.PostJsonAsync<QuestionDetail>("/api/questions", body);
        response.StatusCode.Should().Be(HttpStatusCode.Created, ExamFileKit.Codes(created));
        return created.Data!;
    }

    public async Task<QuestionDetail> GetQuestionAsync(Guid id) => (await admin.GetJsonAsync<QuestionDetail>($"/api/questions/{id}")).Body.Data!;

    /// <summary>Sửa thành câu điền số; bản <c>rowVersion</c> lấy ngay trước khi sửa.</summary>
    public async Task UpdateAsync(Guid id, string content, decimal answer = 1, string[]? tags = null, string? explanation = null)
    {
        var (response, updated) = await admin.SendJsonAsync<QuestionDetail>(HttpMethod.Put, $"/api/questions/{id}", new
        {
            content,
            contentFormat = "MARKDOWN",
            questionType = "FILL_IN",
            answerDataType = "NUMBER",
            correctAnswerNumber = answer,
            tags,
            explanation,
            rowVersion = (await GetQuestionAsync(id)).RowVersion,
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(updated));
    }

    public async Task SetActiveAsync(Guid id, bool isActive)
    {
        var (response, body) = await admin.SendJsonAsync<object>(HttpMethod.Patch, $"/api/questions/{id}/status", new { isActive });
        response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(body));
    }

    public async Task<Guid> CreateCategoryAsync(Guid? parentId = null)
    {
        var (_, category) = await admin.PostJsonAsync<CategoryItem>(
            "/api/question-categories", new { code = ApiClientExtensions.UniqueName("RA-"), name = ApiClientExtensions.UniqueName("Chuyên đề "), parentId });
        return category.Data!.Id;
    }

    /// <summary>Như job nền: tính bù rồi dò tới khi hết câu chờ.</summary>
    public async Task ScanAsync(int batchSize = 50)
    {
        while (await RunAsync<IQuestionFingerprintService>(s => s.BackfillAsync(200, CancellationToken.None)) > 0)
        {
        }

        while (await ScanBatchAsync(batchSize) > 0)
        {
        }
    }

    public Task<int> ScanBatchAsync(int batchSize) => RunAsync<IQuestionPairScanner>(s => s.ScanAsync(batchSize, CancellationToken.None));

    private async Task<int> RunAsync<TService>(Func<TService, Task<int>> action)
        where TService : notnull
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async Task<Paged<PairView>> ListAsync(string query)
    {
        var (response, body) = await admin.GetJsonAsync<Paged<PairView>>($"{Pairs}?{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(body));
        return body.Data!;
    }

    /// <summary>Các cặp có câu chứa <paramref name="word"/>.</summary>
    public async Task<List<PairView>> FindAsync(string word, string query = "") => (await ListAsync($"keyword={word}&pageSize=100&{query}")).Items;

    public async Task<PairDetailView> DetailAsync(Guid pairId)
    {
        var (response, body) = await admin.GetJsonAsync<PairDetailView>($"{Pairs}/{pairId}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, ExamFileKit.Codes(body));
        return body.Data!;
    }

    public async Task<(HttpStatusCode Status, string Codes)> DeactivateAsync(PairDetailView pair, Guid questionId, HttpClient? client = null) =>
        await SendAsync(HttpMethod.Post, $"{Pairs}/{pair.Id}/deactivate", new
        {
            questionId,
            leftRowVersion = pair.Left.Question.RowVersion,
            rightRowVersion = pair.Right.Question.RowVersion,
        }, client);

    public async Task<(HttpStatusCode Status, string Codes)> DismissAsync(Guid pairId) =>
        await SendAsync(HttpMethod.Post, $"{Pairs}/{pairId}/not-duplicate", (await DetailAsync(pairId)).RowVersions);

    public Task<(HttpStatusCode Status, string Codes)> GroupAsync(Guid a, Guid b, bool merge = false) =>
        SendAsync(HttpMethod.Post, Groups, new { questionIds = new[] { a, b }, merge });

    public async Task<VariantGroupView> GroupOfAsync(Guid questionId) =>
        (await admin.GetJsonAsync<VariantGroupView>($"/api/questions/{questionId}/variant-group")).Body.Data!;

    public Task<(HttpStatusCode Status, string Codes)> LeaveGroupAsync(Guid questionId) =>
        SendAsync(HttpMethod.Delete, $"/api/questions/{questionId}/variant-group");

    /// <summary>Trả mã HTTP và các mã lỗi; 204 không có nội dung.</summary>
    public async Task<(HttpStatusCode Status, string Codes)> SendAsync(HttpMethod method, string url, object? body = null, HttpClient? client = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(url, UriKind.Relative));
        if (body is not null)
        {
            request.Content = System.Net.Http.Json.JsonContent.Create(body, options: ApiClientExtensions.Json);
        }

        using var response = await (client ?? admin).SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var codes = text.Length == 0
            ? string.Empty
            : string.Join(",", System.Text.Json.JsonSerializer.Deserialize<Envelope<object>>(text, ApiClientExtensions.Json)!.Errors.Select(e => e.Code));
        return (response.StatusCode, codes);
    }

    public async Task<T> WithDbAsync<T>(Func<ELearningDbContext, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ELearningDbContext>());
    }
}
