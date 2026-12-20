using System.Net;
using System.Text.Json;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;

namespace ELearning.ApiTests.Exams;

public sealed record SectionView(
    Guid Id, string Name, string? Description, bool IsActive, int SortOrder, int ExamCount, string RowVersion, Guid? ParentId = null);

public sealed record SectionExamView(
    Guid ExamId, string Code, string Name, string Kind, string Status, string AccessMode, int AssignmentCount,
    bool Added, int? Position, List<string> OtherSections);

public sealed record SectionChangeView(int Changed, int ExamCount);

public sealed record StudentSectionView(Guid Id, string Name, string? Description, int ExamCount, int DoneCount = 0);

/// <summary>Phòng luyện theo mục do quản trị quản lý (D-49).</summary>
[Collection(ApiCollection.Name)]
public class PracticeRoomTests(ApiFactory factory)
{
    private const string Admin = "/api/practice-room/sections";

    private static async Task<SectionView> CreateSectionAsync(HttpClient admin, bool isActive = true)
    {
        var (response, body) = await admin.PostJsonAsync<SectionView>(
            Admin, new { name = ApiClientExtensions.UniqueName("Mục "), isActive });
        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", body.Errors.Select(e => e.Code)));
        return body.Data!;
    }

    private static async Task<SectionChangeView> AddAsync(HttpClient admin, Guid sectionId, params Guid[] examIds)
    {
        var (response, body) = await admin.PostJsonAsync<SectionChangeView>($"{Admin}/{sectionId}/exams", new { examIds });
        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Code)));
        return body.Data!;
    }

    private static async Task<Paged<SectionExamView>> ListAsync(HttpClient admin, string url)
    {
        var (response, body) = await admin.GetJsonAsync<Paged<SectionExamView>>(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", body.Errors.Select(e => e.Code)));
        return body.Data!;
    }

    private static async Task<List<Guid>> StudentListAsync(HttpClient student, string filter) =>
        (await student.GetJsonAsync<Paged<StudentExamItem>>($"/api/student/exams?pageSize=100&{filter}"))
        .Body.Data!.Items.Select(e => e.ExamId).ToList();

    [Fact]
    public async Task Default_sections_exist_and_only_permitted_users_can_manage_them()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, _, _) = await kit.CreateStudentAsync();
        var teacher = factory.CreateHttpsClient();
        await teacher.LoginAsync("teacher01", "Teacher@123456");
        var anonymous = factory.CreateHttpsClient();

        var (_, sections) = await kit.Admin.GetJsonAsync<List<SectionView>>(Admin);
        var section = sections.Data![0];

        sections.Data.Select(s => s.Name).Should().Contain(["Toán 10", "Toán 11", "Toán 12", "HSA", "Đề thi THPT Quốc gia"]);
        foreach (var client in new[] { student, teacher })
        {
            (await client.GetJsonAsync<object>(Admin)).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.PostJsonAsync<object>(Admin, new { name = "Chen ngang" })).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.GetJsonAsync<object>($"{Admin}/{section.Id}/candidates")).Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.PostJsonAsync<object>($"{Admin}/{section.Id}/exams", new { examIds = new[] { Guid.NewGuid() } }))
                .Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.PostJsonAsync<object>($"{Admin}/{section.Id}/exams/remove", new { examIds = new[] { Guid.NewGuid() } }))
                .Response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await client.SendJsonAsync<object>(HttpMethod.Delete, $"{Admin}/{section.Id}")).Response.StatusCode
                .Should().Be(HttpStatusCode.Forbidden);
        }

        (await anonymous.GetJsonAsync<object>(Admin)).Response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anonymous.GetJsonAsync<object>("/api/student/practice-room")).Response.StatusCode
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sections_can_be_created_renamed_reordered_and_deleted_with_audit()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var first = await CreateSectionAsync(kit.Admin);
        var second = await CreateSectionAsync(kit.Admin);

        var (duplicate, duplicateBody) = await kit.Admin.PostJsonAsync<object>(Admin, new { name = $"  {first.Name.ToUpperInvariant()} " });
        var (blank, _) = await kit.Admin.PostJsonAsync<object>(Admin, new { name = "  " });
        var (updated, updatedBody) = await kit.Admin.SendJsonAsync<SectionView>(
            HttpMethod.Put, $"{Admin}/{first.Id}",
            new { name = first.Name + " mới", description = "Mô tả", isActive = false, rowVersion = first.RowVersion });
        var (stale, staleBody) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"{Admin}/{first.Id}", new { name = "Đè", isActive = true, rowVersion = first.RowVersion });

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        duplicateBody.Errors.Single().Code.Should().Be("PRACTICE_SECTION_NAME_EXISTS");
        blank.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        updatedBody.Data!.Should().Match<SectionView>(s => !s.IsActive && s.Description == "Mô tả");
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        staleBody.Errors.Single().Code.Should().Be("CONCURRENCY_CONFLICT");

        var (_, all) = await kit.Admin.GetJsonAsync<List<SectionView>>(Admin);
        // Sắp xếp theo từng cấp: chỉ gửi các mục gốc (mục con sắp xếp riêng trong mục cha)
        var reversed = all.Data!.Where(s => s.ParentId is null).Select(s => s.Id).Reverse().ToList();
        var (reorder, reorderBody) = await kit.Admin.SendJsonAsync<List<SectionView>>(
            HttpMethod.Put, $"{Admin}/order", new { sectionIds = reversed });
        var (partial, _) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"{Admin}/order", new { sectionIds = new[] { second.Id } });

        reorder.StatusCode.Should().Be(HttpStatusCode.OK);
        reorderBody.Data!.Where(s => s.ParentId is null).Select(s => s.Id).Should().Equal(reversed);
        partial.StatusCode.Should().Be(HttpStatusCode.Conflict, "phải gửi đủ mọi mục");

        var exam = await kit.CreatePublishedExamAsync();
        await AddAsync(kit.Admin, second.Id, exam.Id);
        var (deleted, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"{Admin}/{second.Id}");
        var (gone, _) = await kit.Admin.GetJsonAsync<object>($"{Admin}/{second.Id}/exams");
        var (examStill, _) = await kit.Admin.GetJsonAsync<object>($"/api/exams/{exam.Id}");

        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
        examStill.StatusCode.Should().Be(HttpStatusCode.OK, "xóa mục không xóa đề");
        foreach (var action in new[] { "PRACTICE_SECTION_CREATED", "PRACTICE_SECTION_EXAMS_CHANGED", "PRACTICE_SECTION_DELETED" })
        {
            var (_, audit) = await kit.Admin.GetJsonAsync<Paged<AuditRow>>($"/api/admin/audit-logs?action={action}&entityId={second.Id}");
            audit.Data!.Items.Should().ContainSingle(action);
        }
    }

    [Fact]
    public async Task Admin_adds_searches_orders_and_removes_exams_in_a_section()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var section = await CreateSectionAsync(kit.Admin);
        var other = await CreateSectionAsync(kit.Admin);
        var a = await kit.CreatePublishedExamAsync();
        var b = await kit.CreatePublishedExamAsync(kind: "PRACTICE");
        var c = await kit.CreatePublishedExamAsync();
        var (_, draft) = await kit.Admin.PostJsonAsync<ExamDetail>("/api/exams", new
        {
            code = ApiClientExtensions.UniqueName("AT-"),
            name = "Đề nháp",
            maxAttempts = 1,
            accessMode = "PUBLIC",
            durationMinutes = 30,
            passPercentage = 50,
        });

        // Cả lô hoặc không: có đề nháp thì không thêm đề nào
        var (rejected, rejectedBody) = await kit.Admin.PostJsonAsync<object>(
            $"{Admin}/{section.Id}/exams", new { examIds = new[] { a.Id, draft.Data!.Id } });
        var (empty, _) = await kit.Admin.PostJsonAsync<object>($"{Admin}/{section.Id}/exams", new { examIds = Array.Empty<Guid>() });
        rejected.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        rejectedBody.Errors.Single().Code.Should().Be("PRACTICE_ROOM_EXAM_NOT_ALLOWED");
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ListAsync(kit.Admin, $"{Admin}/{section.Id}/exams")).TotalCount.Should().Be(0);

        (await AddAsync(kit.Admin, section.Id, a.Id, b.Id)).Should().Be(new SectionChangeView(2, 2));
        (await AddAsync(kit.Admin, section.Id, b.Id, c.Id)).Should().Be(new SectionChangeView(1, 3), "đề đã có thì bỏ qua");
        await AddAsync(kit.Admin, other.Id, b.Id);

        var (moved, _) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"{Admin}/{section.Id}/exams/{c.Id}/position", new { position = 1 });
        var (missing, _) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"{Admin}/{other.Id}/exams/{c.Id}/position", new { position = 1 });
        moved.StatusCode.Should().Be(HttpStatusCode.NoContent);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var page2 = await ListAsync(kit.Admin, $"{Admin}/{section.Id}/exams?pageSize=2&page=2");
        page2.TotalCount.Should().Be(3);
        page2.Items.Should().ContainSingle().Which.Should().Match<SectionExamView>(e => e.ExamId == b.Id && e.Position == 3);
        var byKeyword = await ListAsync(kit.Admin, $"{Admin}/{section.Id}/exams?keyword={b.Code}");
        byKeyword.Items.Should().ContainSingle().Which.Position.Should().Be(3, "vị trí thật trong mục, không phải trong kết quả tìm");
        byKeyword.Items[0].OtherSections.Should().Equal(other.Name);

        var candidates = await ListAsync(kit.Admin, $"{Admin}/{section.Id}/candidates?keyword={b.Code}");
        candidates.Items.Should().ContainSingle().Which.Should().Match<SectionExamView>(e => e.Added && e.Kind == "PRACTICE");
        (await ListAsync(kit.Admin, $"{Admin}/{section.Id}/candidates?keyword={b.Code}&hideAdded=true")).Items.Should().BeEmpty();
        (await ListAsync(kit.Admin, $"{Admin}/{section.Id}/candidates?keyword={a.Code}&kind=PRACTICE")).Items.Should().BeEmpty();
        (await ListAsync(kit.Admin, $"{Admin}/{other.Id}/candidates?keyword={a.Code}&unplaced=true")).Items.Should().BeEmpty();
        (await ListAsync(kit.Admin, $"{Admin}/{other.Id}/candidates?keyword={a.Code}"))
            .Items.Should().ContainSingle().Which.Added.Should().BeFalse();
        (await ListAsync(kit.Admin, $"{Admin}/{section.Id}/candidates?keyword={draft.Data.Code}"))
            .Items.Should().BeEmpty("đề nháp không chọn được");

        var (removed, removedBody) = await kit.Admin.PostJsonAsync<SectionChangeView>(
            $"{Admin}/{section.Id}/exams/remove", new { examIds = new[] { a.Id } });
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        removedBody.Data.Should().Be(new SectionChangeView(1, 2));
        var left = await ListAsync(kit.Admin, $"{Admin}/{section.Id}/exams");
        left.Items.Select(e => e.ExamId).Should().Equal(c.Id, b.Id);
        left.Items.Select(e => e.Position).Should().Equal(1, 2);

        // Xóa đề: chỉ mất liên kết ở các mục
        var (deleteExam, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/exams/{c.Id}?force=true");
        deleteExam.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var afterDelete = await ListAsync(kit.Admin, $"{Admin}/{section.Id}/exams");
        afterDelete.Items.Should().ContainSingle().Which.Should().Match<SectionExamView>(e => e.ExamId == b.Id && e.Position == 1);
    }

    [Fact]
    public async Task Student_sees_only_added_exams_they_may_take_in_section_order()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var (_, otherId, _) = await kit.CreateStudentAsync();
        var section = await CreateSectionAsync(kit.Admin);
        var hidden = await CreateSectionAsync(kit.Admin, isActive: false);
        var open = await kit.CreatePublishedExamAsync(kind: "PRACTICE");
        var graded = await kit.CreatePublishedExamAsync();
        var restricted = await kit.CreatePublishedExamAsync(accessMode: "ASSIGNED", assignUserIds: [otherId]);
        var notAdded = await kit.CreatePublishedExamAsync();
        var inHidden = await kit.CreatePublishedExamAsync();
        await AddAsync(kit.Admin, section.Id, graded.Id, restricted.Id, open.Id);
        await AddAsync(kit.Admin, hidden.Id, inHidden.Id);

        var (_, sections) = await student.GetJsonAsync<List<StudentSectionView>>("/api/student/practice-room");
        var (listResponse, list) = await student.GetJsonAsync<JsonElement>($"/api/student/exams?sectionId={section.Id}");

        sections.Data!.Should().ContainSingle(s => s.Id == section.Id).Which.ExamCount.Should().Be(2, "đề chưa được gán không tính");
        sections.Data.Single(s => s.Id == section.Id).DoneCount.Should().Be(0);

        // Tiến độ (D-75): đề đã nộp ít nhất một lượt; lượt đang làm chưa tính
        var done = await AttemptTestKit.StartAsync(student, graded.Id);
        await student.PostJsonAsync<object>($"/api/student/attempts/{done.AttemptId}/submit");
        await AttemptTestKit.StartAsync(student, open.Id);
        var (_, progress) = await student.GetJsonAsync<List<StudentSectionView>>("/api/student/practice-room");
        progress.Data!.Single(s => s.Id == section.Id).DoneCount.Should().Be(1);
        sections.Data.Should().NotContain(s => s.Id == hidden.Id);
        (await StudentListAsync(student, $"sectionId={section.Id}")).Should().Equal(graded.Id, open.Id);
        (await StudentListAsync(student, $"sectionId={hidden.Id}")).Should().BeEmpty("mục đang ẩn");
        (await StudentListAsync(student, "inPracticeRoom=true"))
            .Should().Contain([graded.Id, open.Id]).And.NotContain([restricted.Id, notAdded.Id, inHidden.Id]);
        (await StudentListAsync(student, $"sectionId={section.Id}&keyword={open.Code}")).Should().Equal(open.Id);

        // Đưa vào Phòng luyện không cấp quyền: đề chỉ gán cho người khác vẫn là 404
        (await student.GetJsonAsync<object>($"/api/student/exams/{restricted.Id}")).Response.StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await student.PostJsonAsync<object>($"/api/student/exams/{restricted.Id}/start")).Response.StatusCode
            .Should().Be(HttpStatusCode.NotFound);

        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        AttemptTestKit.AllPropertyNames(list.Data.GetRawText()).Should()
            .NotContain(["isCorrect", "acceptedAnswers", "correctAnswerNumber", "numericTolerance", "explanation", "theoryBasis"]);

        await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/exams/{restricted.Id}/assignments", new { userIds = new[] { otherId, studentId } });
        (await StudentListAsync(student, $"sectionId={section.Id}")).Should().Equal(graded.Id, restricted.Id, open.Id);

        // Bỏ khỏi mục: đề rời Phòng luyện nhưng quyền làm đề giữ nguyên
        await kit.Admin.PostJsonAsync<object>($"{Admin}/{section.Id}/exams/remove", new { examIds = new[] { open.Id } });
        (await StudentListAsync(student, $"sectionId={section.Id}")).Should().Equal(graded.Id, restricted.Id);
        (await student.GetJsonAsync<object>($"/api/student/exams/{open.Id}")).Response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
