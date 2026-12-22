using System.Net;
using ELearning.ApiTests.Admin;
using ELearning.ApiTests.Attempts;
using ELearning.Domain.Identity;

namespace ELearning.ApiTests.Classes;

public sealed record AttendanceClassItem(Guid Id, string Code, string Name, int StudentCount, string? HomeroomTeacherName);

public sealed record AttendanceStudentItem(
    Guid StudentId, string UserName, string FullName, string? ParentName, string? ParentPhone,
    string? Status, string? HomeworkStatus, decimal? HomeworkScore, string? Note, bool InClass, int? Level = null);

public sealed record RenamedContact(Guid StudentId, string? FullName);

public sealed record AttendanceSessionView(
    Guid ClassroomId, DateOnly SessionDate, bool Saved, string? Topic, string? NextHomework, List<AttendanceStudentItem> Students,
    List<string?>? LevelComments = null, string? HomeworkDeadline = null, string? ParentNote = null,
    bool CombinesComments = false);

public sealed record UserClassRef(Guid Id, string Code, string Name);

public sealed record UserClassRow(Guid Id, string UserName, List<UserClassRef> Classes);

public sealed record AttendanceHistoryItem(DateOnly SessionDate, string? Status, decimal? HomeworkScore, string? Note = null);

public sealed record AttendanceHistoryView(Guid StudentId, int Year, int Month, decimal? AverageScore, int? ClassRank, int RankedCount, List<AttendanceHistoryItem> Items);

public sealed record HomeworkSessionView(DateOnly SessionDate, string? Topic);

public sealed record HomeworkStudentView(
    Guid UserId, string FullName, int Rank, List<decimal?> Scores, int SubmittedCount, decimal? HomeworkAverage, decimal? FinalScore, decimal? Total, string Grade);

public sealed record HomeworkReportView(int Year, int Month, string? TeacherName, List<HomeworkSessionView> Sessions, List<HomeworkStudentView> Students, decimal? ClassAverage);

/// <summary>Điểm danh + BTVN theo buổi (D-31).</summary>
[Collection(ApiCollection.Name)]
public class AttendanceTests(ApiFactory factory)
{
    private DateTime Now => factory.Time.GetUtcNow().UtcDateTime;

    private string Today => Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Teacher_role_gets_attendance_permission_by_default()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, roles) = await kit.Admin.GetJsonAsync<List<RoleItem>>("/api/roles");

        roles.Data!.Single(r => r.Code == Role.TeacherCode).Permissions.Should().Contain(Permissions.AttendanceTake);
    }

    [Fact]
    public async Task Teacher_takes_attendance_only_for_own_classes()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, studentA, _) = await kit.CreateStudentAsync();
        var (_, studentB, _) = await kit.CreateStudentAsync();
        var mine = await CreateClassAsync(kit, teacherId, studentA, studentB);
        var other = await CreateClassAsync(kit, homeroomTeacherId: null, studentA);

        var (_, classes) = await teacher.GetJsonAsync<List<AttendanceClassItem>>("/api/attendance/classes");
        classes.Data!.Should().ContainSingle().Which.Id.Should().Be(mine);

        var (otherSession, otherBody) = await teacher.GetJsonAsync<object>($"/api/attendance/classes/{other}/sessions/{Today}");
        otherSession.StatusCode.Should().Be(HttpStatusCode.NotFound, "lớp không do mình chủ nhiệm");
        otherBody.Errors.Single().Code.Should().Be("CLASSROOM_NOT_FOUND");
        var (otherSave, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{other}/sessions/{Today}", new { records = Array.Empty<object>() });
        otherSave.StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Admin (Attendance.ManageAll) thấy mọi lớp
        var (adminSession, _) = await kit.Admin.GetJsonAsync<AttendanceSessionView>($"/api/attendance/classes/{other}/sessions/{Today}");
        adminSession.StatusCode.Should().Be(HttpStatusCode.OK);

        var (student, _, _) = await kit.CreateStudentAsync();
        var (forbidden, _) = await student.GetJsonAsync<object>("/api/attendance/classes");
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Save_upserts_records_and_reset_clears_them()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, studentA, _) = await kit.CreateStudentAsync();
        var (_, studentB, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, studentA, studentB);
        var url = $"/api/attendance/classes/{classId}/sessions/{Today}";

        var (_, empty) = await teacher.GetJsonAsync<AttendanceSessionView>(url);
        empty.Data!.Saved.Should().BeFalse();
        empty.Data.Students.Should().HaveCount(2).And.OnlyContain(s => s.Status == null && s.InClass);

        var (save, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            topic = "Hàm số bậc hai",
            nextHomework = "Bài 1–5 trang 40",
            homeworkDeadline = "18h30 Thứ 7",
            parentNote = "Mang compa",
            records = new object[]
            {
                new { studentId = studentA, status = "PRESENT", homeworkStatus = "EXCELLENT", homeworkScore = 9.5m, note = "Hăng hái" },
                new { studentId = studentB, status = "LATE", homeworkStatus = "PARTIAL", homeworkScore = 6m },
            },
        });
        save.StatusCode.Should().Be(HttpStatusCode.OK);

        // Lưu lại một học sinh (tự động lưu): chỉ dòng đó đổi
        await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            topic = "Hàm số bậc hai",
            nextHomework = "Bài 1–5 trang 40",
            homeworkDeadline = "18h30 Thứ 7",
            parentNote = "Mang compa",
            records = new[] { new { studentId = studentB, status = "PRESENT", homeworkStatus = "DONE", homeworkScore = 7.5m } },
        });

        var (_, saved) = await teacher.GetJsonAsync<AttendanceSessionView>(url);
        saved.Data!.Saved.Should().BeTrue();
        saved.Data.Topic.Should().Be("Hàm số bậc hai");
        saved.Data.HomeworkDeadline.Should().Be("18h30 Thứ 7");
        saved.Data.ParentNote.Should().Be("Mang compa");
        saved.Data.Students.Single(s => s.StudentId == studentA).Should()
            .Match<AttendanceStudentItem>(s => s.Status == "PRESENT" && s.HomeworkStatus == "EXCELLENT" && s.HomeworkScore == 9.5m && s.Note == "Hăng hái");
        saved.Data.Students.Single(s => s.StudentId == studentB).Should()
            .Match<AttendanceStudentItem>(s => s.Status == "PRESENT" && s.HomeworkStatus == "DONE" && s.HomeworkScore == 7.5m);

        var (reset, resetBody) = await teacher.PostJsonAsync<AttendanceSessionView>($"{url}/reset");
        reset.StatusCode.Should().Be(HttpStatusCode.OK);
        resetBody.Data!.Topic.Should().BeNull();
        resetBody.Data.Students.Should().OnlyContain(s => s.Status == null && s.HomeworkScore == null && s.Note == null);
    }

    [Fact]
    public async Task Level_and_shared_level_comments_are_saved_kept_and_reset()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, studentA, _) = await kit.CreateStudentAsync();
        var (_, studentB, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, studentA, studentB);
        var url = $"/api/attendance/classes/{classId}/sessions/{Today}";

        var (_, empty) = await teacher.GetJsonAsync<AttendanceSessionView>(url);
        empty.Data!.LevelComments.Should().HaveCount(5).And.OnlyContain(c => c == null);

        var (save, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            topic = "Phân số",
            levelComments = new[] { "Rất tốt, giữ vững phong độ", null, "Cần ôn lại phần quy đồng", null, null },
            records = new object[]
            {
                new { studentId = studentA, status = "PRESENT", level = 1 },
                new { studentId = studentB, status = "PRESENT", level = 3, note = "Thiếu bài 2" },
            },
        });
        save.StatusCode.Should().Be(HttpStatusCode.OK);

        // levelComments không gửi = giữ nguyên nhận xét phân loại
        await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            topic = "Phân số",
            records = new[] { new { studentId = studentA, status = "LATE", level = 1 } },
        });

        var (_, saved) = await teacher.GetJsonAsync<AttendanceSessionView>(url);
        saved.Data!.LevelComments.Should().Equal("Rất tốt, giữ vững phong độ", null, "Cần ôn lại phần quy đồng", null, null);
        saved.Data.Students.Single(s => s.StudentId == studentA).Level.Should().Be(1);
        saved.Data.Students.Single(s => s.StudentId == studentB).Level.Should().Be(3);

        // Lịch sử theo tháng (D-77): học sinh đã chọn nhóm hiện cả nhận xét riêng lẫn nhận xét chung của nhóm
        var month = Today[..7];
        var (_, historyA) = await teacher.GetJsonAsync<AttendanceHistoryView>($"/api/attendance/classes/{classId}/students/{studentA}/history?month={month}");
        var (_, historyB) = await teacher.GetJsonAsync<AttendanceHistoryView>($"/api/attendance/classes/{classId}/students/{studentB}/history?month={month}");
        historyA.Data!.Items.Single(i => i.Status != null).Note.Should().Be("Rất tốt, giữ vững phong độ");
        historyB.Data!.Items.Single(i => i.Status != null).Note.Should().Be("Thiếu bài 2\nCần ôn lại phần quy đồng");

        var (badLevel, badLevelBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            records = new[] { new { studentId = studentA, status = "PRESENT", level = 6 } },
        });
        badLevel.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badLevelBody.Errors.Should().Contain(e => e.Code == "LEVEL_INVALID");
        var (badComments, badCommentsBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new { levelComments = new[] { "A" } });
        badComments.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badCommentsBody.Errors.Should().Contain(e => e.Code == "LEVEL_COMMENTS_INVALID");

        var (_, reset) = await teacher.PostJsonAsync<AttendanceSessionView>($"{url}/reset");
        reset.Data!.LevelComments.Should().OnlyContain(c => c == null);
        reset.Data.Students.Should().OnlyContain(s => s.Level == null);
    }

    [Fact]
    public async Task Sessions_before_combined_comment_date_keep_individual_note_hidden()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, grouped, _) = await kit.CreateStudentAsync();
        var (_, single, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, grouped, single);

        // Ngày áp dụng mặc định là 2026-12-22 (App:CombinedCommentFrom)
        foreach (var date in new[] { "2026-12-21", "2026-12-22" })
        {
            await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{date}", new
            {
                levelComments = new[] { "Nhận xét nhóm", null, null, null, null },
                records = new object[]
                {
                    new { studentId = grouped, status = "PRESENT", level = 1, note = "Nhận xét riêng" },
                    new { studentId = single, status = "PRESENT", note = "Chỉ riêng" },
                },
            });
        }

        var (_, before) = await teacher.GetJsonAsync<AttendanceSessionView>($"/api/attendance/classes/{classId}/sessions/2026-12-21");
        var (_, after) = await teacher.GetJsonAsync<AttendanceSessionView>($"/api/attendance/classes/{classId}/sessions/2026-12-22");
        var (_, history) = await teacher.GetJsonAsync<AttendanceHistoryView>($"/api/attendance/classes/{classId}/students/{grouped}/history?month=2026-12");
        var (_, other) = await teacher.GetJsonAsync<AttendanceHistoryView>($"/api/attendance/classes/{classId}/students/{single}/history?month=2026-12");

        before.Data!.CombinesComments.Should().BeFalse();
        after.Data!.CombinesComments.Should().BeTrue();
        history.Data!.Items.Single(i => i.SessionDate == new DateOnly(2026, 12, 21)).Note.Should().Be("Nhận xét nhóm");
        history.Data.Items.Single(i => i.SessionDate == new DateOnly(2026, 12, 22)).Note.Should().Be("Nhận xét riêng\nNhận xét nhóm");
        other.Data!.Items.Should().OnlyContain(i => i.Note == "Chỉ riêng");
    }

    [Fact]
    public async Task Save_rejects_bad_score_future_date_and_outsiders()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, member, _) = await kit.CreateStudentAsync();
        var (_, outsider, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, member);
        var url = $"/api/attendance/classes/{classId}/sessions/{Today}";

        var (badScore, badScoreBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            records = new[] { new { studentId = member, homeworkScore = 7.355m } },
        });
        var (twoDecimals, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            records = new[] { new { studentId = member, homeworkScore = 8.75m } },
        });
        var (_, savedTwoDecimals) = await teacher.GetJsonAsync<AttendanceSessionView>(url);
        var (tooHigh, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            records = new[] { new { studentId = member, homeworkScore = 10.5m } },
        });
        var (notMember, notMemberBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new
        {
            records = new[] { new { studentId = outsider, status = "PRESENT" } },
        });
        var future = Now.AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var (futureSave, futureBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{future}", new
        {
            records = new[] { new { studentId = member, status = "PRESENT" } },
        });

        badScore.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badScoreBody.Errors.Should().Contain(e => e.Code == "SCORE_INVALID");
        twoDecimals.StatusCode.Should().Be(HttpStatusCode.OK, "điểm BTVN nhận 2 chữ số thập phân");
        savedTwoDecimals.Data!.Students.Single(st => st.StudentId == member).HomeworkScore.Should().Be(8.75m);
        tooHigh.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        notMember.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        notMemberBody.Errors.Single().Field.Should().Be("records");
        futureSave.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        futureBody.Errors.Single().Field.Should().Be("date");
    }

    [Fact]
    public async Task History_ranks_monthly_average_and_contact_shows_in_session()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, top, _) = await kit.CreateStudentAsync();
        var (_, second, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, top, second);
        var month = Now.AddDays(-40);
        var day1 = new DateOnly(month.Year, month.Month, 3).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var day2 = new DateOnly(month.Year, month.Month, 10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        foreach (var (day, topScore, secondScore) in new[] { (day1, 9m, 6m), (day2, 10m, 7m) })
        {
            var (save, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{day}", new
            {
                records = new object[]
                {
                    new { studentId = top, status = "PRESENT", homeworkScore = topScore },
                    new { studentId = second, status = "UNEXCUSED", homeworkScore = secondScore },
                },
            });
            save.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var monthText = $"{month.Year}-{month.Month:00}";
        var (_, history) = await teacher.GetJsonAsync<AttendanceHistoryView>($"/api/attendance/classes/{classId}/students/{second}/history?month={monthText}");
        history.Data!.Items.Should().HaveCount(2);
        history.Data.AverageScore.Should().Be(6.5m);
        history.Data.ClassRank.Should().Be(2);
        history.Data.RankedCount.Should().Be(2);
        history.Data.Items.Should().OnlyContain(i => i.Status == "UNEXCUSED");

        var (contact, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/students/{top}/contact",
            new { parentName = "Nguyễn Văn Bố", parentPhone = "0912 345 678" });
        var (badPhone, badPhoneBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/students/{top}/contact",
            new { parentPhone = "abc" });
        var (_, session) = await teacher.GetJsonAsync<AttendanceSessionView>($"/api/attendance/classes/{classId}/sessions/{day1}");

        contact.StatusCode.Should().Be(HttpStatusCode.OK);
        badPhone.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        badPhoneBody.Errors.Single().Code.Should().Be("PHONE_INVALID");
        session.Data!.Students.Single(s => s.StudentId == top).Should()
            .Match<AttendanceStudentItem>(s => s.ParentName == "Nguyễn Văn Bố" && s.ParentPhone == "0912 345 678");

        var export = await teacher.GetAsync($"/api/attendance/classes/{classId}/sessions/{day1}/export");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    [Fact]
    public async Task Only_teacher_or_admin_can_rename_student()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (otherTeacher, _) = await CreateTeacherAsync(kit);
        var (student, studentId, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, studentId);
        var url = $"/api/attendance/classes/{classId}/students/{studentId}/contact";

        var (renamed, renamedBody) = await teacher.SendJsonAsync<RenamedContact>(HttpMethod.Put, url, new { fullName = "  Trần Văn Mới  " });
        var (empty, emptyBody) = await teacher.SendJsonAsync<object>(HttpMethod.Put, url, new { fullName = " " });
        var (otherClass, _) = await otherTeacher.SendJsonAsync<object>(HttpMethod.Put, url, new { fullName = "Không được" });
        var (selfAttendance, _) = await student.SendJsonAsync<object>(HttpMethod.Put, url, new { fullName = "Tự đổi" });
        var (selfUser, _) = await student.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/users/{studentId}", new { email = "x@demo.local", fullName = "Tự đổi", rowVersion = "AAAAAAAAAAA=" });
        var (_, session) = await teacher.GetJsonAsync<AttendanceSessionView>($"/api/attendance/classes/{classId}/sessions/{Today}");

        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        renamedBody.Data!.FullName.Should().Be("Trần Văn Mới");
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        emptyBody.Errors.Single().Code.Should().Be("FULLNAME_REQUIRED");
        otherClass.StatusCode.Should().Be(HttpStatusCode.NotFound, "giáo viên lớp khác không đổi được");
        selfAttendance.StatusCode.Should().Be(HttpStatusCode.Forbidden, "học sinh không tự đổi tên");
        selfUser.StatusCode.Should().Be(HttpStatusCode.Forbidden, "học sinh không tự đổi tên");
        session.Data!.Students.Single(s => s.StudentId == studentId).FullName.Should().Be("Trần Văn Mới");
    }

    [Fact]
    public async Task Student_sees_only_own_monthly_history()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (student, me, _) = await kit.CreateStudentAsync();
        var (_, classmate, _) = await kit.CreateStudentAsync();
        var (outsider, _, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, homeroomTeacherId: null, me, classmate);
        var (save, _) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{Today}", new
        {
            records = new object[]
            {
                new { studentId = me, status = "PRESENT", homeworkScore = 8m },
                new { studentId = classmate, status = "PRESENT", homeworkScore = 9m },
            },
        });
        save.StatusCode.Should().Be(HttpStatusCode.OK);
        var month = Today[..7];

        var (mine, mineBody) = await student.GetJsonAsync<AttendanceHistoryView>($"/api/student/attendance/classes/{classId}/history?month={month}");
        var (other, _) = await outsider.GetJsonAsync<AttendanceHistoryView>($"/api/student/attendance/classes/{classId}/history?month={month}");
        var teacherApi = await student.GetAsync($"/api/attendance/classes/{classId}/students/{classmate}/history?month={month}");

        mine.StatusCode.Should().Be(HttpStatusCode.OK);
        mineBody.Data!.StudentId.Should().Be(me);
        mineBody.Data.Items.Should().ContainSingle().Which.HomeworkScore.Should().Be(8m);
        mineBody.Data.ClassRank.Should().Be(2);
        other.StatusCode.Should().Be(HttpStatusCode.NotFound, "học sinh không thuộc lớp");
        teacherApi.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task User_list_shows_classes_and_filters_by_class()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, teacherId) = await CreateTeacherAsync(kit);
        var (_, inClass, inClassName) = await kit.CreateStudentAsync();
        var (_, other, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, inClass);

        var (_, filtered) = await kit.Admin.GetJsonAsync<Paged<UserClassRow>>($"/api/users?classroomId={classId}&pageSize=100");
        var (_, byName) = await kit.Admin.GetJsonAsync<Paged<UserClassRow>>($"/api/users?keyword={inClassName}");

        filtered.Data!.Items.Select(u => u.Id).Should().BeEquivalentTo([inClass, teacherId], "học viên trong lớp và giáo viên chủ nhiệm");
        filtered.Data.Items.Should().NotContain(u => u.Id == other);
        byName.Data!.Items.Single().Classes.Should().ContainSingle(c => c.Id == classId);
    }

    [Fact]
    public async Task Online_status_is_saved_and_exported()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, student, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, homeroomTeacherId: null, student);

        var (save, saveBody) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{Today}", new
        {
            records = new[] { new { studentId = student, status = "ONLINE" } },
        });
        var (_, session) = await kit.Admin.GetJsonAsync<AttendanceSessionView>($"/api/attendance/classes/{classId}/sessions/{Today}");
        var export = await kit.Admin.GetAsync($"/api/attendance/classes/{classId}/sessions/{Today}/export");

        save.StatusCode.Should().Be(HttpStatusCode.OK, string.Join(",", saveBody.Errors.Select(e => e.Code)));
        session.Data!.Students.Single(s => s.StudentId == student).Status.Should().Be("ONLINE");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Class_with_attendance_cannot_be_deleted()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (_, student, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, homeroomTeacherId: null, student);
        await kit.Admin.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{Today}", new
        {
            records = new[] { new { studentId = student, status = "PRESENT" } },
        });

        var (delete, body) = await kit.Admin.SendJsonAsync<object>(HttpMethod.Delete, $"/api/classes/{classId}");

        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        body.Errors.Single().Code.Should().Be("CLASSROOM_IN_USE");
    }

    [Fact]
    public async Task Homework_report_matrix_counts_missing_as_zero_ranks_ties_and_grades()
    {
        var kit = await AttemptTestKit.CreateAsync(factory);
        var (teacher, teacherId) = await CreateTeacherAsync(kit);
        var (_, studentA, _) = await kit.CreateStudentAsync();
        var (_, studentB, _) = await kit.CreateStudentAsync();
        var (_, studentC, _) = await kit.CreateStudentAsync();
        var (_, outsider, _) = await kit.CreateStudentAsync();
        var classId = await CreateClassAsync(kit, teacherId, studentA, studentB, studentC);
        var otherClass = await CreateClassAsync(kit, homeroomTeacherId: null, studentA);
        var first = new DateOnly(Now.Year, Now.Month, 1);
        var month = first.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (date, a, b) in new[] { (first, 9.5m, (decimal?)6m), (first.AddDays(1), 8m, null) })
        {
            var (save, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"/api/attendance/classes/{classId}/sessions/{date:yyyy-MM-dd}", new
            {
                topic = $"Buổi {date:dd/MM}",
                records = new object[]
                {
                    new { studentId = studentA, status = "PRESENT", homeworkScore = a },
                    new { studentId = studentB, status = "PRESENT", homeworkScore = b },
                    new { studentId = studentC, status = "PRESENT", homeworkScore = a },
                },
            });
            save.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var url = $"/api/attendance/classes/{classId}/homework-report";
        var scoreUrl = $"{url}/{first.Year}/{first.Month}/students";
        await teacher.SendJsonAsync<HomeworkReportView>(HttpMethod.Put, $"{scoreUrl}/{studentC}", new { finalScore = 9m });
        var (setA, setABody) = await teacher.SendJsonAsync<HomeworkReportView>(HttpMethod.Put, $"{scoreUrl}/{studentA}", new { finalScore = 9m });
        await teacher.SendJsonAsync<HomeworkReportView>(HttpMethod.Put, $"{scoreUrl}/{studentB}", new { finalScore = 7m });
        var (_, report) = await teacher.GetJsonAsync<HomeworkReportView>($"{url}?month={month}");

        setA.StatusCode.Should().Be(HttpStatusCode.OK);
        setABody.Data!.Students.Should().Contain(s => s.UserId == studentA && s.Total == 8.88m, "(TB BTVN 8,75 + KT 9) ÷ 2 = 8,875 → 8,88");
        var r = report.Data!;
        r.Sessions.Select(s => s.SessionDate).Should().Equal(first, first.AddDays(1));
        r.TeacherName.Should().Be("Giáo Viên Chủ Nhiệm");
        r.Students.Select(s => s.Rank).Should().Equal(1, 1, 3);
        r.Students.Take(2).Select(s => s.UserId).Should().BeEquivalentTo([studentA, studentC]);
        r.Students[0].Scores.Should().Equal(9.5m, 8m);
        r.Students[0].Grade.Should().Be("EXCELLENT");
        var weak = r.Students[2];
        weak.UserId.Should().Be(studentB);
        weak.Scores.Should().Equal(6m, null);
        weak.SubmittedCount.Should().Be(1);
        weak.HomeworkAverage.Should().Be(3m, "buổi không nộp tính 0: 6 ÷ 2 buổi");
        weak.Total.Should().Be(5m);
        weak.Grade.Should().Be("PASS");

        // Xóa KT tháng → chờ KT; điểm sai → 400; học sinh ngoài lớp / lớp ngoài phạm vi → 404
        var (_, clearB) = await teacher.SendJsonAsync<HomeworkReportView>(HttpMethod.Put, $"{scoreUrl}/{studentB}", new { finalScore = (decimal?)null });
        var clearedB = clearB.Data!.Students.Single(s => s.UserId == studentB);
        clearedB.FinalScore.Should().BeNull();
        clearedB.Total.Should().BeNull();
        clearedB.Grade.Should().Be("PENDING");
        var (bad, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"{scoreUrl}/{studentB}", new { finalScore = 10.5m });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var (notMember, _) = await teacher.SendJsonAsync<object>(HttpMethod.Put, $"{scoreUrl}/{outsider}", new { finalScore = 5m });
        notMember.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var (otherReport, _) = await teacher.GetJsonAsync<object>($"/api/attendance/classes/{otherClass}/homework-report");
        otherReport.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var export = await teacher.GetAsync($"{url}/export?month={month}");
        export.StatusCode.Should().Be(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    private async Task<(HttpClient Client, Guid UserId)> CreateTeacherAsync(AttemptTestKit kit)
    {
        var userName = ApiClientExtensions.UniqueName("gv");
        const string password = "GiaoVien@2026";
        var (_, created) = await kit.Admin.PostJsonAsync<UserWithPassword>(
            "/api/users", new { userName, email = $"{userName}@test.vn", fullName = "Giáo Viên Chủ Nhiệm", password });
        var (_, roles) = await kit.Admin.GetJsonAsync<List<RoleItem>>("/api/roles");
        var teacherRoleId = roles.Data!.Single(r => r.Code == Role.TeacherCode).Id;
        var (setRoles, _) = await kit.Admin.SendJsonAsync<object>(
            HttpMethod.Put, $"/api/users/{created.Data!.User.Id}/roles", new { roleIds = new[] { teacherRoleId } });
        setRoles.StatusCode.Should().Be(HttpStatusCode.OK);

        var client = factory.CreateHttpsClient();
        await client.LoginAsync(userName, password);
        return (client, created.Data.User.Id);
    }

    private static async Task<Guid> CreateClassAsync(AttemptTestKit kit, Guid? homeroomTeacherId, params Guid[] studentIds)
    {
        var (response, body) = await kit.Admin.PostJsonAsync<ClassItem>("/api/classes", new
        {
            code = ApiClientExtensions.UniqueName("DD-"),
            name = "Lớp điểm danh",
            homeroomTeacherId,
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created, string.Join(",", body.Errors.Select(e => e.Code)));
        await kit.Admin.PostJsonAsync<ClassItem>($"/api/classes/{body.Data!.Id}/students", new { userIds = studentIds });
        return body.Data.Id;
    }
}
