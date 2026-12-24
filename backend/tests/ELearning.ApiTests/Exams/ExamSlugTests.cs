using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Classes;

namespace ELearning.ApiTests.Exams;

public sealed record SlugView(Guid Id, string Name, string Status, string? Slug, Guid? PublishedVersionId, Guid? DraftVersionId, string RowVersion);

public sealed record StudentSlugView(Guid ExamId, string Name, string? Slug);

public sealed record SectionSlugView(Guid ExamId, string? Slug);

/// <summary>Trang đề của học viên có địa chỉ theo tên (D-91).</summary>
[Collection(ApiCollection.Name)]
public class ExamSlugTests(ApiFactory factory)
{
    [Fact]
    public async Task Address_is_set_at_first_publish_and_duplicates_are_numbered()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var questionId = await CreateQuestionAsync(kit);
        var word = ApiClientExtensions.UniqueName("Truong");
        var draft = await CreateDraftAsync(kit, questionId, "Tên lúc nháp");
        draft.Slug.Should().BeNull();

        await RenameAsync(kit, draft, $"Đề HK2 – {word}");
        var first = await PublishAsync(kit, draft.Id);
        var second = await PublishAsync(kit, (await CreateDraftAsync(kit, questionId, $"ĐỀ HK2 {word.ToUpperInvariant()}")).Id);
        var third = await PublishAsync(kit, (await CreateDraftAsync(kit, questionId, $"Đề HK2 {word}")).Id);

        first.Slug.Should().Be($"De-HK2-{word}");
        second.Slug.Should().Be($"DE-HK2-{word.ToUpperInvariant()}-2");
        third.Slug.Should().Be($"De-HK2-{word}-3");
        var (_, list) = await kit.Admin.GetJsonAsync<Paged<SlugView>>($"/api/exams?keyword={word}");
        list.Data!.Items.Select(e => e.Slug).Should().BeEquivalentTo(first.Slug, second.Slug, third.Slug);
    }

    [Fact]
    public async Task Exams_with_the_same_name_can_be_published_in_parallel()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var questionId = await CreateQuestionAsync(kit);
        var name = ApiClientExtensions.UniqueName("Song-song-");
        var drafts = new List<SlugView>();
        for (var i = 0; i < 6; i++)
        {
            drafts.Add(await CreateDraftAsync(kit, questionId, name));
        }

        var published = await Task.WhenAll(drafts.Select(d => PublishAsync(kit, d.Id)));

        published.Select(p => p.Slug).Should().BeEquivalentTo([name, $"{name}-2", $"{name}-3", $"{name}-4", $"{name}-5", $"{name}-6"]);
    }

    [Fact]
    public async Task Address_survives_rename_close_reopen_and_new_versions()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var name = ApiClientExtensions.UniqueName("Giu-link-");
        var exam = await PublishAsync(kit, (await CreateDraftAsync(kit, await CreateQuestionAsync(kit), name)).Id);

        await RenameAsync(kit, exam, "Tên đã sửa " + name);
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/close", new { forceSubmitInProgress = false }));
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/reopen"));
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/exams/{exam.Id}/versions", new { copyFromVersionId = exam.PublishedVersionId }));
        var after = await PublishAsync(kit, exam.Id);
        var (_, clone) = await kit.Admin.PostJsonAsync<SlugView>($"/api/exams/{exam.Id}/clone", new { name });

        after.PublishedVersionId.Should().NotBe(exam.PublishedVersionId!.Value);
        after.Slug.Should().Be(name);
        (await student.GetJsonAsync<StudentSlugView>($"/api/student/exams/by-slug/{name}")).Body.Data!
            .Should().Be(new StudentSlugView(exam.Id, "Tên đã sửa " + name, name));

        // Bản sao: nháp chưa có địa chỉ, phát hành thì có địa chỉ riêng
        clone.Data!.Slug.Should().BeNull();
        (await PublishAsync(kit, clone.Data.Id)).Slug.Should().Be($"{name}-2");
        (await GetAsync(kit, exam.Id)).Slug.Should().Be(name);
    }

    [Fact]
    public async Task Address_opens_the_same_exam_as_the_id_without_leaking_answers()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var name = ApiClientExtensions.UniqueName("Mo-link-");
        var exam = await kit.CreatePublishedExamAsync(name: name);
        // Đang làm dở: chưa được lộ gì về đáp án
        await AttemptTestKit.StartAsync(student, exam.Id);

        var byId = await student.GetStringAsync($"/api/student/exams/{exam.Id}");
        var bySlug = await student.GetStringAsync($"/api/student/exams/by-slug/{name}");
        var otherCase = await student.GetStringAsync($"/api/student/exams/by-slug/{name.ToUpperInvariant()}");

        DataOf(bySlug).Should().Be(DataOf(byId));
        DataOf(otherCase).Should().Be(DataOf(byId));
        AttemptTestKit.AllPropertyNames(bySlug).Should().Contain("slug")
            .And.NotContain(["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation"]);

        // Bắt đầu làm bài chỉ nhận mã dài
        (await student.PostAsync($"/api/student/exams/{name}/start", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Address_does_not_grant_access()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var (_, otherId, _) = await kit.CreateStudentAsync();
        var (staff, _, _) = await EssaySubmissionKit.CreateStaffAsync(factory, kit, Domain.Identity.Permissions.ExamView);
        var name = ApiClientExtensions.UniqueName("Khong-giao-");
        await kit.CreatePublishedExamAsync(name: name, accessMode: "ASSIGNED", assignUserIds: [otherId]);
        var draftName = ApiClientExtensions.UniqueName("Nhap-");
        await CreateDraftAsync(kit, await CreateQuestionAsync(kit), draftName);

        var errors = new List<EnvelopeError>();
        foreach (var slug in new[] { name, draftName, "Khong-ton-tai-bao-gio", new string('a', 500), "a%25", "%C4%91e", "a%20b", "a_b" })
        {
            var (response, body) = await student.GetJsonAsync<object>($"/api/student/exams/by-slug/{slug}");
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, slug);
            errors.Add(body.Errors.Should().ContainSingle().Subject);
        }

        errors.Distinct().Should().ContainSingle("không phân biệt được đề không được giao với đề không tồn tại").Which.Code.Should().Be("EXAM_NOT_FOUND");
        var url = $"/api/student/exams/by-slug/{name}";
        (await factory.CreateHttpsClient().GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await staff.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Address_follows_every_kind_of_assignment()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var (_, cls) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new { code = ApiClientExtensions.UniqueName("L-"), name = "Lớp link" });
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/classes/{cls.Data!.Id}/students", new { userIds = new[] { studentId } }));
        var (_, group) = await kit.Admin.PostJsonAsync<GroupItem>("/api/groups", new { code = ApiClientExtensions.UniqueName("N-"), name = "Nhóm link" });
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/groups/{group.Data!.Id}/members", new { userIds = new[] { studentId } }));
        var prefix = ApiClientExtensions.UniqueName("Giao-");
        await kit.CreatePublishedExamAsync(name: prefix + "-lop", accessMode: "ASSIGNED", assignClassroomIds: [cls.Data.Id]);
        await kit.CreatePublishedExamAsync(name: prefix + "-rieng", accessMode: "ASSIGNED", assignUserIds: [studentId]);
        await kit.CreatePublishedExamAsync(name: prefix + "-chung");
        var byGroup = await kit.CreatePublishedExamAsync(name: prefix + "-nhom");
        await OkAsync(kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/exams/{byGroup.Id}/assignments", new { groupIds = new[] { group.Data.Id }, accessMode = "ASSIGNED" }));

        foreach (var kind in new[] { "lop", "rieng", "chung", "nhom" })
        {
            (await StatusAsync(kind)).Should().Be(HttpStatusCode.OK, kind);
        }

        await OkAsync(kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/classes/{cls.Data.Id}/students/{studentId}"));
        (await StatusAsync("lop")).Should().Be(HttpStatusCode.NotFound, "đã rời lớp");

        async Task<HttpStatusCode> StatusAsync(string kind) => (await student.GetAsync($"/api/student/exams/by-slug/{prefix}-{kind}")).StatusCode;
    }

    [Fact]
    public async Task Practice_room_list_has_the_address_and_personal_practice_has_none()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var tag = ApiClientExtensions.UniqueName("dang-");
        object Tagged(string content) => new
        {
            content,
            questionType = "SINGLE_CHOICE",
            tags = new[] { tag },
            options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
        };
        var name = ApiClientExtensions.UniqueName("Phong-luyen-");
        var exam = await kit.CreatePublishedExamAsync(kind: "PRACTICE", name: name, questions: [Tagged("Câu gốc")]);
        await OkAsync(kit.Admin.PostJsonAsync<object>("/api/questions", Tagged("Câu cùng dạng")));
        var (_, section) = await kit.Admin.PostJsonAsync<SectionIdView>("/api/practice-room/sections", new { name = ApiClientExtensions.UniqueName("Mục ") });
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/practice-room/sections/{section.Data!.Id}/exams", new { examIds = new[] { exam.Id } }));

        var (_, inSection) = await kit.Admin.GetJsonAsync<Paged<SectionSlugView>>($"/api/practice-room/sections/{section.Data.Id}/exams");
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var (_, personal) = await student.PostJsonAsync<PersonalPractice>(
            $"/api/student/attempts/{attempt.AttemptId}/questions/{attempt.Questions[0].Id}/practice");
        var (opened, openedBody) = await student.GetJsonAsync<StudentSlugView>($"/api/student/exams/{personal.Data!.ExamId}");

        inSection.Data!.Items.Should().ContainSingle().Which.Should().Be(new SectionSlugView(exam.Id, name));
        opened.StatusCode.Should().Be(HttpStatusCode.OK);
        openedBody.Data!.Slug.Should().BeNull();
        await AttemptTestKit.StartAsync(student, personal.Data.ExamId);
    }

    private sealed record SectionIdView(Guid Id);

    private static string DataOf(string json) =>
        System.Text.Json.JsonElement.Parse(json).GetProperty("data").GetRawText();

    private static async Task OkAsync<T>(Task<(HttpResponseMessage Response, Envelope<T> Body)> call)
    {
        var (response, body) = await call;
        response.IsSuccessStatusCode.Should().BeTrue(string.Join(",", body.Errors.Select(e => e.Code)));
    }

    private static async Task<Guid> CreateQuestionAsync(AttemptTestKit kit)
    {
        var (response, body) = await kit.Admin.PostJsonAsync<Questions.QuestionDetail>("/api/questions", new
        {
            content = "Chọn A",
            questionType = "SINGLE_CHOICE",
            options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return body.Data!.Id;
    }

    private static async Task<SlugView> CreateDraftAsync(AttemptTestKit kit, Guid questionId, string name)
    {
        var (response, body) = await kit.Admin.PostJsonAsync<SlugView>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("SL-"),
            name,
            maxAttempts = 1,
            accessMode = "PUBLIC",
            durationMinutes = 30,
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", body.Errors.Select(e => e.Code)));
        await OkAsync(kit.Admin.PostJsonAsync<object>(
            $"/api/exams/{body.Data!.Id}/versions/{body.Data.DraftVersionId}/questions", new { items = new[] { new { questionId, score = 1 } } }));
        return await GetAsync(kit, body.Data.Id);
    }

    private static async Task<SlugView> PublishAsync(AttemptTestKit kit, Guid examId)
    {
        var draft = await GetAsync(kit, examId);
        await OkAsync(kit.Admin.PostJsonAsync<object>($"/api/exams/{examId}/versions/{draft.DraftVersionId}/publish"));
        return await GetAsync(kit, examId);
    }

    private static async Task RenameAsync(AttemptTestKit kit, SlugView exam, string name) =>
        await OkAsync(kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/exams/{exam.Id}", new { name, maxAttempts = 1, accessMode = "PUBLIC", rowVersion = exam.RowVersion }));

    private static async Task<SlugView> GetAsync(AttemptTestKit kit, Guid id) =>
        (await kit.Admin.GetJsonAsync<SlugView>($"/api/exams/{id}")).Body.Data!;
}
