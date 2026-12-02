using System.Net;
using ELearning.ApiTests.Admin;

namespace ELearning.ApiTests.Attempts;

public sealed record HistoryRow(Guid AttemptId, Guid ExamId, int AttemptNumber, string Status);

public sealed record ExamDeleteCheck(Guid Id, string Code, string Name, string Status, int AttemptCount, int StudentCount, int ActiveAttemptCount);

public sealed record BulkDeleteResult(int Deleted, int DeletedAttempts);

/// <summary>Xóa đề đã có học sinh làm: báo trước, chặn khi đang có người thi, xóa kèm kết quả khi xác nhận.</summary>
[Collection(ApiCollection.Name)]
public class ExamDeleteTests(ApiFactory factory)
{
    [Fact]
    public async Task Exam_with_submitted_attempt_needs_force_and_force_removes_results()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(maxAttempts: 1, durationMinutes: 30);
        var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
        await AttemptTestKit.SaveAllCorrectAsync(student, attempt);
        (await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        var (plain, plainBody) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}");
        var (forced, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}?force=true");
        var (after, _) = await kit.Admin.GetJsonAsync<object>($"/api/exams/{exam.Id}");
        var (_, history) = await student.GetJsonAsync<Paged<HistoryRow>>("/api/student/history");

        plain.StatusCode.Should().Be(HttpStatusCode.Conflict);
        plainBody.Errors.Single().Code.Should().Be("EXAM_HAS_ATTEMPTS");
        forced.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
        history.Data!.Items.Should().NotContain(h => h.ExamId == exam.Id);
    }

    [Fact]
    public async Task Exam_with_in_progress_attempt_cannot_be_deleted_even_with_force()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(maxAttempts: 1, durationMinutes: 30);
        await AttemptTestKit.StartAsync(student, exam.Id);

        var (resp, body) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{exam.Id}?force=true");

        resp.StatusCode.Should().Be(HttpStatusCode.Conflict);
        body.Errors.Single().Code.Should().Be("EXAM_HAS_ACTIVE_ATTEMPTS");
    }

    [Fact]
    public async Task Bulk_delete_checks_all_exams_first_and_removes_results_when_forced()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var (other, _, _) = await kit.CreateStudentAsync();
        var done = await kit.CreatePublishedExamAsync(maxAttempts: 1, durationMinutes: 30);
        var running = await kit.CreatePublishedExamAsync(maxAttempts: 1, durationMinutes: 30);
        var unused = await kit.CreatePublishedExamAsync(maxAttempts: 1, durationMinutes: 30);
        var attempt = await AttemptTestKit.StartAsync(student, done.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        var active = await AttemptTestKit.StartAsync(other, running.Id);
        var all = new[] { done.Id, running.Id, unused.Id };

        var (_, check) = await kit.Admin.PostJsonAsync<List<ExamDeleteCheck>>("/api/exams/delete-check", new { examIds = all });
        check.Data!.Should().HaveCount(3);
        check.Data.Single(c => c.Id == done.Id).Should().Match<ExamDeleteCheck>(c => c.AttemptCount == 1 && c.StudentCount == 1 && c.ActiveAttemptCount == 0);
        check.Data.Single(c => c.Id == running.Id).ActiveAttemptCount.Should().Be(1);

        // Một đề còn học sinh đang thi: không xóa đề nào, kể cả force
        var (blocked, blockedBody) = await kit.Admin.PostJsonAsync<BulkDeleteResult>("/api/exams/bulk-delete", new { examIds = all, force = true });
        blocked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        blockedBody.Errors.Single().Code.Should().Be("EXAM_HAS_ACTIVE_ATTEMPTS");
        (await kit.Admin.GetJsonAsync<object>($"/api/exams/{unused.Id}")).Item1.StatusCode.Should().Be(HttpStatusCode.OK);

        // Bắt nộp bài (đóng đề + buộc nộp) rồi xóa: chưa force thì báo đã có học sinh làm
        await kit.Admin.PostJsonAsync<object>($"/api/exams/{running.Id}/close", new { forceSubmitInProgress = true });
        var (needForce, needForceBody) = await kit.Admin.PostJsonAsync<BulkDeleteResult>("/api/exams/bulk-delete", new { examIds = all });
        needForce.StatusCode.Should().Be(HttpStatusCode.Conflict);
        needForceBody.Errors.Single().Code.Should().Be("EXAM_HAS_ATTEMPTS");

        var (ok, okBody) = await kit.Admin.PostJsonAsync<BulkDeleteResult>("/api/exams/bulk-delete", new { examIds = all, force = true });
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        okBody.Data!.Deleted.Should().Be(3);
        okBody.Data.DeletedAttempts.Should().Be(2);
        foreach (var id in all)
        {
            (await kit.Admin.GetJsonAsync<object>($"/api/exams/{id}")).Item1.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        var (_, history) = await other.GetJsonAsync<Paged<HistoryRow>>("/api/student/history");
        history.Data!.Items.Should().NotContain(h => h.AttemptId == active.AttemptId);
        (await student.PostJsonAsync<object>("/api/exams/bulk-delete", new { examIds = all })).Item1.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await kit.Admin.PostJsonAsync<object>("/api/exams/bulk-delete", new { examIds = Array.Empty<Guid>() })).Item1.StatusCode
            .Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task History_shows_only_latest_finished_attempt_of_practice_exam()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var exam = await kit.CreatePublishedExamAsync(maxAttempts: 1, durationMinutes: 30, kind: "PRACTICE");
        for (var i = 0; i < 3; i++)
        {
            var attempt = await AttemptTestKit.StartAsync(student, exam.Id);
            await student.PostJsonAsync<object>($"/api/student/attempts/{attempt.AttemptId}/submit");
        }

        var (_, history) = await student.GetJsonAsync<Paged<HistoryRow>>("/api/student/history");

        history.Data!.Items.Where(h => h.ExamId == exam.Id).Should().ContainSingle().Which.AttemptNumber.Should().Be(3);
    }
}
