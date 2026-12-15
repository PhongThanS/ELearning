using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.Application.Users;
using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ELearning.ApiTests.Attempts;

public sealed record PersonalPractice(Guid ExamId, string Name, int QuestionCount, bool Reused);

/// <summary>Đề luyện cá nhân sinh từ câu làm sai (D-64).</summary>
[Collection(ApiCollection.Name)]
public class PersonalPracticeTests(ApiFactory factory)
{
    [Fact]
    public async Task Wrong_question_creates_a_private_exam_of_the_same_topic_from_easy_to_hard()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var (other, _, _) = await kit.CreateStudentAsync();
        var tag = ApiClientExtensions.UniqueName("dang-");
        var exam = await kit.CreatePublishedExamAsync(kind: "PRACTICE", extraQuestions: [Tagged("Câu gốc", tag, "LEVEL1")]);
        // Ngân hàng: 6 câu cùng tag ở các mức khác nhau, đưa vào ngân hàng sau khi đề gốc đã publish
        foreach (var level in new[] { 1, 2, 3, 4, 5, 6 })
        {
            await kit.Admin.PostJsonAsync<object>("/api/questions", Tagged($"Cùng dạng mức {level}", tag, $"LEVEL{level}"));
        }

        var (attempt, wrong) = await SubmitBlankAsync(student, exam.Id);
        var url = $"/api/student/attempts/{attempt}/questions/{wrong}/practice";

        var (response, created) = await student.PostJsonAsync<PersonalPractice>(url);
        var (_, again) = await student.PostJsonAsync<PersonalPractice>(url);

        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", created.Errors.Select(e => e.Code)));
        created.Data!.QuestionCount.Should().Be(5);
        again.Data!.Should().Match<PersonalPractice>(p => p.ExamId == created.Data.ExamId && p.Reused);

        var practice = await AttemptTestKit.StartAsync(student, created.Data.ExamId);
        practice.Questions.OrderBy(q => q.Order).Select(q => q.Content).Should()
            .OnlyContain(c => c.StartsWith("Cùng dạng"))
            .And.BeInAscendingOrder(StringComparer.Ordinal);

        // Người khác không thấy đề; đề không lọt vào danh sách của quản trị và của chủ đề
        var (foreign, _) = await other.PostJsonAsync<object>($"/api/student/exams/{created.Data.ExamId}/start");
        var (foreignAttempt, _) = await other.PostJsonAsync<object>(url);
        var (_, mine) = await student.GetJsonAsync<Paged<StudentExamItem>>("/api/student/exams?pageSize=100");
        var (_, admin) = await kit.Admin.GetJsonAsync<Paged<StudentExamItem>>($"/api/exams?keyword={tag}");
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        foreignAttempt.StatusCode.Should().Be(HttpStatusCode.NotFound);
        mine.Data!.Items.Should().NotContain(e => e.ExamId == created.Data.ExamId);
        admin.Data!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Questions_of_an_unfinished_graded_exam_are_not_leaked_and_hidden_review_blocks_practice()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var tag = ApiClientExtensions.UniqueName("dang-");
        var source = await kit.CreatePublishedExamAsync(kind: "PRACTICE", extraQuestions: [Tagged("Câu gốc", tag, "LEVEL1")]);
        await kit.CreatePublishedExamAsync(extraQuestions: [Tagged("Câu của đề thi sắp tới", tag, "LEVEL2")]);
        var hidden = await kit.CreatePublishedExamAsync(reviewPolicy: "NEVER");

        var (attempt, wrong) = await SubmitBlankAsync(student, source.Id);
        var (leak, leakBody) = await student.PostJsonAsync<object>($"/api/student/attempts/{attempt}/questions/{wrong}/practice");
        var started = await AttemptTestKit.StartAsync(student, hidden.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{started.AttemptId}/submit");
        var (blocked, blockedBody) = await student.PostJsonAsync<object>(
            $"/api/student/attempts/{started.AttemptId}/questions/{started.Questions[0].Id}/practice");

        leak.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        leakBody.Errors.Should().Contain(e => e.Code == "PRACTICE_NO_QUESTIONS");
        blocked.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        blockedBody.Errors.Should().Contain(e => e.Code == "PRACTICE_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Attempt_practice_has_five_questions_for_each_wrong_question()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var (other, _, _) = await kit.CreateStudentAsync();
        var first = ApiClientExtensions.UniqueName("dang-a-");
        var second = ApiClientExtensions.UniqueName("dang-b-");
        var exam = await kit.CreatePublishedExamAsync(
            kind: "PRACTICE", extraQuestions: [Tagged("Câu gốc", first, "LEVEL1"), Tagged("Câu gốc 2", second, "LEVEL1")]);
        foreach (var level in new[] { 1, 2, 3, 4, 5, 6 })
        {
            await kit.Admin.PostJsonAsync<object>("/api/questions", Tagged($"Nhóm A mức {level}", first, $"LEVEL{level}"));
            await kit.Admin.PostJsonAsync<object>("/api/questions", Tagged($"Nhóm B mức {level}", second, $"LEVEL{level}"));
        }

        // Nộp bài trắng: hai câu có tag đều sai; các câu khác của đề không được phân dạng nên bỏ qua
        var (attempt, _) = await SubmitBlankAsync(student, exam.Id);
        var url = $"/api/student/attempts/{attempt}/practice";

        var (response, created) = await student.PostJsonAsync<PersonalPractice>(url);
        var (_, again) = await student.PostJsonAsync<PersonalPractice>(url);
        var (foreign, _) = await other.PostJsonAsync<object>(url);

        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", created.Errors.Select(e => e.Code)));
        created.Data!.QuestionCount.Should().Be(10);
        again.Data!.Should().Match<PersonalPractice>(p => p.ExamId == created.Data.ExamId && p.Reused);
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var practice = await AttemptTestKit.StartAsync(student, created.Data.ExamId);
        var contents = practice.Questions.OrderBy(q => q.Order).Select(q => q.Content).ToList();
        contents.Should().OnlyHaveUniqueItems();
        foreach (var group in contents.Chunk(5))
        {
            var prefix = group[0].Substring(0, 6);
            group.Should().OnlyContain(c => c.StartsWith(prefix)).And.BeInAscendingOrder(StringComparer.Ordinal);
        }
    }

    [Fact]
    public async Task Locked_account_cleanup_removes_personal_practice_exams()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var tag = ApiClientExtensions.UniqueName("dang-");
        var source = await kit.CreatePublishedExamAsync(kind: "PRACTICE", extraQuestions: [Tagged("Câu gốc", tag, "LEVEL1")]);
        await kit.Admin.PostJsonAsync<object>("/api/questions", Tagged("Cùng dạng", tag, "LEVEL2"));
        var (attempt, wrong) = await SubmitBlankAsync(student, source.Id);
        var (_, created) = await student.PostJsonAsync<PersonalPractice>($"/api/student/attempts/{attempt}/questions/{wrong}/practice");
        await AttemptTestKit.StartAsync(student, created.Data!.ExamId);
        await kit.Admin.PostJsonAsync<object>(
            "/api/users/bulk-status", new { userIds = new[] { studentId }, isActive = false, reason = "Nghỉ học" });

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();
        await db.Database.ExecuteSqlAsync($"""UPDATE "Users" SET "DeactivatedAt" = now() - interval '100 days' WHERE "Id" = {studentId}""");
        await scope.ServiceProvider.GetRequiredService<ILockedUserCleanupService>().DeleteExpiredAsync(CancellationToken.None);

        (await db.Users.AnyAsync(u => u.Id == studentId)).Should().BeFalse();
        (await db.Exams.AnyAsync(e => e.Id == created.Data.ExamId)).Should().BeFalse();
    }

    private static object Tagged(string content, string tag, string difficulty) => new
    {
        content,
        questionType = "SINGLE_CHOICE",
        difficulty,
        tags = new[] { tag },
        options = new[] { new { content = "A", isCorrect = true }, new { content = "B", isCorrect = false } },
    };

    /// <summary>Nộp bài trắng: mọi câu đều sai; trả về câu cuối (câu có tag).</summary>
    private static async Task<(Guid AttemptId, Guid QuestionId)> SubmitBlankAsync(HttpClient student, Guid examId)
    {
        var attempt = await AttemptTestKit.StartAsync(student, examId);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        return (attempt.AttemptId, attempt.Questions.Single(q => q.Content == "Câu gốc").Id);
    }
}
