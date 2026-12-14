using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.ApiTests.Exams;

namespace ELearning.ApiTests.Classes;

public sealed record ClassPolicyView(Guid Id, string? ReviewPolicy);

public sealed record ClassPoliciesView(List<ClassPolicyView> Classrooms);

/// <summary>Mở đáp án riêng cho từng lớp được gán đề (D-65).</summary>
[Collection(ApiCollection.Name)]
public class ClassroomReviewPolicyTests(ApiFactory factory)
{
    private static readonly string[] AnswerKeys =
        ["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "theoryBasis", "correctOptions"];

    [Fact]
    public async Task Closed_class_gets_no_answers_while_open_class_does()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (closedStudent, closedClass) = await StudentInNewClassAsync(kit);
        var (openStudent, openClass) = await StudentInNewClassAsync(kit);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "NEVER", assignClassroomIds: [closedClass, openClass]);
        var closedAttempt = await SubmitAsync(closedStudent, exam.Id);
        var openAttempt = await SubmitAsync(openStudent, exam.Id);

        var (set, assignments) = await SetPolicyAsync(kit.Admin, exam.Id, openClass, "AFTER_SUBMIT");

        set.StatusCode.Should().Be(HttpStatusCode.OK);
        assignments.Data!.Classrooms.Single(c => c.Id == openClass).ReviewPolicy.Should().Be("AFTER_SUBMIT");
        assignments.Data.Classrooms.Single(c => c.Id == closedClass).ReviewPolicy.Should().BeNull();
        (await HasReviewAsync(openStudent, openAttempt)).Should().BeTrue();
        var closedJson = await closedStudent.GetStringAsync(new Uri($"/api/student/attempts/{closedAttempt}/result", UriKind.Relative));
        AttemptTestKit.AllPropertyNames(closedJson).Should().NotContain(AnswerKeys, "lớp chưa mở không nhận đáp án");
        (await HasReviewAsync(closedStudent, closedAttempt)).Should().BeFalse();
    }

    [Fact]
    public async Task Class_setting_overrides_exam_policy_and_can_be_reset_to_inherit()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, classroom) = await StudentInNewClassAsync(kit);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "AFTER_SUBMIT", assignClassroomIds: [classroom]);
        var attempt = await SubmitAsync(student, exam.Id);

        await SetPolicyAsync(kit.Admin, exam.Id, classroom, "NEVER");
        (await HasReviewAsync(student, attempt)).Should().BeFalse();

        // Đổi chính sách chung của đề (D-37) không ghi đè thiết lập riêng của lớp
        await kit.Admin.SendJsonAsync<ExamDetail>(HttpMethod.Patch, $"/api/exams/{exam.Id}/review-policy", new { reviewPolicy = "AFTER_SUBMIT" });
        (await HasReviewAsync(student, attempt)).Should().BeFalse();

        await SetPolicyAsync(kit.Admin, exam.Id, classroom, null);
        (await HasReviewAsync(student, attempt)).Should().BeTrue("null = theo đề");
    }

    [Fact]
    public async Task One_open_class_is_enough_and_inactive_class_is_ignored()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, userId, _) = await kit.CreateStudentAsync();
        var (other, otherUserId, _) = await kit.CreateStudentAsync();
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var closed = await CreateClassAsync(kit.Admin, studentId, otherUserId);
        var open = await CreateClassAsync(kit.Admin, studentId, userId);
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "NEVER", assignClassroomIds: [closed.Id, open.Id]);
        await SetPolicyAsync(kit.Admin, exam.Id, open.Id, "AFTER_SUBMIT");
        var attempt = await SubmitAsync(student, exam.Id);
        var otherAttempt = await SubmitAsync(other, exam.Id);

        (await HasReviewAsync(student, attempt)).Should().BeTrue("thuộc hai lớp, một lớp mở là xem được");
        (await HasReviewAsync(other, otherAttempt)).Should().BeFalse();

        // Tắt lớp đang mở: chỉ còn lớp đóng
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/classes/{open.Id}", new { name = "Đã tắt", isActive = false, rowVersion = open.RowVersion });
        (await HasReviewAsync(student, attempt)).Should().BeFalse();
    }

    [Fact]
    public async Task Student_outside_assigned_classes_follows_the_exam_policy()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (member, classroom) = await StudentInNewClassAsync(kit);
        var (outsider, outsiderId, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(
            accessMode: "ASSIGNED", reviewPolicy: "AFTER_SUBMIT", assignUserIds: [outsiderId], assignClassroomIds: [classroom]);
        await SetPolicyAsync(kit.Admin, exam.Id, classroom, "NEVER");

        (await HasReviewAsync(member, await SubmitAsync(member, exam.Id))).Should().BeFalse();
        (await HasReviewAsync(outsider, await SubmitAsync(outsider, exam.Id))).Should().BeTrue();
    }

    [Fact]
    public async Task Setting_an_unassigned_class_or_by_a_student_is_rejected()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, classroom) = await StudentInNewClassAsync(kit);
        var exam = await kit.CreatePublishedExamAsync();

        var (missing, missingBody) = await SetPolicyAsync(kit.Admin, exam.Id, classroom, "AFTER_SUBMIT");
        var (forbidden, _) = await SetPolicyAsync(student, exam.Id, classroom, "AFTER_SUBMIT");

        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingBody.Errors.Single().Code.Should().Be("CLASSROOM_NOT_FOUND");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private static Task<(HttpResponseMessage Response, Envelope<ClassPoliciesView> Body)> SetPolicyAsync(
        HttpClient client, Guid examId, Guid classroomId, string? reviewPolicy) =>
        client.SendJsonAsync<ClassPoliciesView>(HttpMethod.Patch, $"/api/exams/{examId}/classrooms/{classroomId}/review-policy", new { reviewPolicy });

    private static async Task<ClassItem> CreateClassAsync(HttpClient admin, params Guid[] userIds)
    {
        var (_, created) = await admin.PostJsonAsync<ClassItem>(
            "/api/classes", new { code = ApiClientExtensions.UniqueName("CL-"), name = "Lớp xem đáp án" });
        var (add, body) = await admin.PostJsonAsync<ClassItem>($"/api/classes/{created.Data!.Id}/students", new { userIds });
        add.StatusCode.Should().Be(HttpStatusCode.OK);
        return body.Data!;
    }

    private static async Task<(HttpClient Client, Guid ClassroomId)> StudentInNewClassAsync(AttemptTestKit kit)
    {
        var (client, userId, _) = await kit.CreateStudentAsync();
        return (client, (await CreateClassAsync(kit.Admin, userId)).Id);
    }

    private static async Task<Guid> SubmitAsync(HttpClient student, Guid examId)
    {
        var attempt = await AttemptTestKit.StartAsync(student, examId);
        await student.PostJsonAsync<ResultView>($"/api/student/attempts/{attempt.AttemptId}/submit");
        return attempt.AttemptId;
    }

    private static async Task<bool> HasReviewAsync(HttpClient student, Guid attemptId)
    {
        var (_, result) = await student.GetJsonAsync<ResultView>($"/api/student/attempts/{attemptId}/result");
        result.Data!.ReviewAvailable.Should().Be(result.Data.Questions is not null);
        return result.Data.ReviewAvailable;
    }
}
