using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Exams;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Identity;
using ELearning.Domain.Questions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ELearning.Infrastructure.Persistence.Seed;

/// <summary>Section "Seed". Mật khẩu lấy từ cấu hình / secret store, không hard-code trong code.</summary>
public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public string AdminUserName { get; init; } = "admin";

    public string AdminEmail { get; init; } = "admin@elearning.local";

    /// <summary>Chỉ dùng khi chưa có tài khoản ADMIN nào. Production: bắt buộc đổi ở lần đăng nhập đầu.</summary>
    public string? AdminPassword { get; init; }

    /// <summary>Mật khẩu cho tài khoản demo (chỉ Development).</summary>
    public string? DevPassword { get; init; }
}

/// <summary>
/// Seed idempotent (docs/09-van-hanh.md mục 3):
/// - Core (mọi môi trường): permission, vai trò hệ thống, ADMIN có mọi quyền, tài khoản admin khởi tạo.
/// - Development: tài khoản demo và nhóm DEMO.
/// </summary>
public sealed class DatabaseSeeder(
    ELearningDbContext db,
    IPasswordHasher passwordHasher,
    TimeProvider time,
    IOptions<SeedOptions> options,
    ILogger<DatabaseSeeder> logger)
{
    public const string DemoGroupCode = "DEMO";
    public const string DemoExamCode = "CS-BASIC";

    private readonly SeedOptions _options = options.Value;

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task SeedAsync(bool includeDevelopmentData, CancellationToken ct = default)
    {
        await SeedPermissionsAndRolesAsync(ct);
        var admin = await SeedAdminAsync(mustChangePassword: !includeDevelopmentData, ct);
        if (includeDevelopmentData && admin is not null)
        {
            await SeedDevelopmentAsync(admin.Id, ct);
        }

        await FillExamSlugsAsync(ct);
    }

    /// <summary>
    /// Đặt địa chỉ theo tên cho đề phát hành trước D-91; đề tạo trước giữ slug gốc. Chạy ở đây thay vì trong migration để dùng
    /// đúng quy tắc đổi tên của ứng dụng. Đề đã có slug không bị đụng tới nên chạy lại không đổi gì.
    /// </summary>
    private async Task FillExamSlugsAsync(CancellationToken ct)
    {
        var filled = await db.InTransactionAsync(async () =>
        {
            db.ChangeTracker.Clear();
            var exams = await db.Exams
                .Where(e => e.Status != ExamStatus.Draft && e.OwnerUserId == null && e.Slug == null)
                .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
                .ToListAsync(ct);
            foreach (var exam in exams)
            {
                // Lưu từng đề để đề cùng tên phía sau thấy slug vừa đặt
                await db.AssignSlugAsync(exam, ct);
                await db.SaveChangesAsync(ct);
            }

            return exams.Count;
        }, ct);
        if (filled > 0)
        {
            logger.LogInformation("Đã đặt địa chỉ theo tên cho {Count} đề", filled);
        }
    }

    private async Task SeedPermissionsAndRolesAsync(CancellationToken ct)
    {
        var existing = await db.Permissions.ToDictionaryAsync(p => p.Code, StringComparer.Ordinal, ct);
        var created = new List<Permission>();
        foreach (var (code, name) in Permissions.All.Where(kv => !existing.ContainsKey(kv.Key)))
        {
            var permission = new Permission(code, name);
            db.Permissions.Add(permission);
            created.Add(permission);
        }

        await EnsureRoleAsync(Role.AdminCode, "Quản trị viên", ct);
        await EnsureRoleAsync(Role.StudentCode, "Học viên", ct);
        await EnsureRoleAsync(Role.TeacherCode, "Giáo viên", ct);
        await EnsureRoleAsync(Role.TeachingAssistantCode, "Trợ giảng", ct);
        await db.SaveChangesAsync(ct);

        // TEACHER nhận quyền mặc định khi permission vừa được tạo (D-31); admin bỏ đi thì lần seed sau không cấp lại
        var teacherDefaults = created.Where(p => Permissions.TeacherDefaults.Contains(p.Code)).Select(p => p.Id).ToList();
        if (teacherDefaults.Count > 0)
        {
            var teacherRole = await db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Code == Role.TeacherCode, ct);
            teacherRole.SetPermissions(teacherRole.Permissions.Select(p => p.PermissionId).Concat(teacherDefaults));
            await db.SaveChangesAsync(ct);
        }

        // ADMIN luôn có mọi permission (kể cả permission mới thêm)
        var adminRole = await db.Roles.Include(r => r.Permissions).SingleAsync(r => r.Code == Role.AdminCode, ct);
        var allIds = await db.Permissions.Select(p => p.Id).ToListAsync(ct);
        if (adminRole.Permissions.Count != allIds.Count)
        {
            adminRole.SetPermissions(allIds);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task EnsureRoleAsync(string code, string name, CancellationToken ct)
    {
        if (!await db.Roles.AnyAsync(r => r.Code == code, ct))
        {
            db.Roles.Add(new Role(code, name, isSystem: true));
        }
    }

    private async Task<User?> SeedAdminAsync(bool mustChangePassword, CancellationToken ct)
    {
        var existingAdmin = await db.Users
            .Where(u => u.Roles.Any(r => r.Role.Code == Role.AdminCode))
            .OrderBy(u => u.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (existingAdmin is not null)
        {
            if (existingAdmin.IsLockedOut(Now))
            {
                existingAdmin.Unlock();
                await db.SaveChangesAsync(ct);
            }
            return existingAdmin;
        }

        if (string.IsNullOrWhiteSpace(_options.AdminPassword))
        {
            logger.LogWarning("Chưa có tài khoản ADMIN và thiếu Seed:AdminPassword; bỏ qua tạo admin khởi tạo.");
            return null;
        }

        var adminRoleId = await db.Roles.Where(r => r.Code == Role.AdminCode).Select(r => r.Id).SingleAsync(ct);
        var admin = new User(_options.AdminUserName, _options.AdminEmail, "Quản trị viên", Now);
        admin.SetPassword(passwordHasher.Hash(admin, _options.AdminPassword), mustChangePassword, Now);
        admin.SetRoles([adminRoleId], Now);
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Đã tạo tài khoản admin khởi tạo {UserName}", admin.UserName);
        return admin;
    }

    private async Task SeedDevelopmentAsync(Guid adminId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.DevPassword))
        {
            logger.LogWarning("Thiếu Seed:DevPassword; bỏ qua tài khoản demo.");
            return;
        }

        var studentRoleId = await db.Roles.Where(r => r.Code == Role.StudentCode).Select(r => r.Id).SingleAsync(ct);
        var teacherRoleId = await db.Roles.Where(r => r.Code == Role.TeacherCode).Select(r => r.Id).SingleAsync(ct);

        var teacherKey = User.NormalizeKey("teacher01");
        var teacher = await db.Users.SingleOrDefaultAsync(u => u.NormalizedUserName == teacherKey, ct);
        if (teacher is null)
        {
            teacher = new User("teacher01", "teacher01@elearning.local", "Thầy Nguyễn Văn Giáo", Now);
            teacher.SetPassword(passwordHasher.Hash(teacher, "Teacher@123456"), mustChangePassword: false, Now);
            teacher.SetRoles([teacherRoleId], Now);
            db.Users.Add(teacher);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            teacher.Unlock();
            teacher.SetPassword(passwordHasher.Hash(teacher, "Teacher@123456"), mustChangePassword: false, Now);
            await db.SaveChangesAsync(ct);
        }

        var students = new List<User>();
        foreach (var (userName, fullName) in new[] { ("student01", "Nguyễn Văn An"), ("student02", "Trần Thị Bình") })
        {
            var key = User.NormalizeKey(userName);
            var user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedUserName == key, ct);
            if (user is null)
            {
                user = new User(userName, $"{userName}@elearning.local", fullName, Now);
                user.SetPassword(passwordHasher.Hash(user, _options.DevPassword), mustChangePassword: false, Now);
                user.SetRoles([studentRoleId], Now);
                db.Users.Add(user);
            }
            else if (user.IsLockedOut(Now))
            {
                user.Unlock();
                user.SetPassword(passwordHasher.Hash(user, _options.DevPassword), mustChangePassword: false, Now);
            }

            students.Add(user);
        }

        var group = await db.UserGroups.Include(g => g.Members).SingleOrDefaultAsync(g => g.Code == DemoGroupCode, ct);
        if (group is null)
        {
            group = new UserGroup(DemoGroupCode, "Nhóm demo", "Nhóm học viên mẫu cho môi trường phát triển", adminId, Now);
            db.UserGroups.Add(group);
        }

        group.AddMembers(students.Select(s => s.Id), Now);
        await db.SaveChangesAsync(ct);

        await SeedDemoQuestionsAsync(adminId, ct);
    }

    private async Task SeedDemoQuestionsAsync(Guid adminId, CancellationToken ct)
    {
        foreach (var (code, name) in DemoQuestions.Categories)
        {
            if (!await db.QuestionCategories.AnyAsync(c => c.Code == code, ct))
            {
                db.QuestionCategories.Add(new QuestionCategory(code, name, adminId, Now));
            }
        }

        await db.SaveChangesAsync(ct);

        var csharpId = await db.QuestionCategories
            .Where(c => c.Code == DemoQuestions.CSharpCategoryCode).Select(c => c.Id).SingleAsync(ct);
        var existing = await db.Questions.Select(q => q.Code).ToListAsync(ct);
        foreach (var (code, data) in DemoQuestions.CSharpBasic(csharpId).Where(q => !existing.Contains(q.Code)))
        {
            db.Questions.Add(Question.Create(code, data, adminId, Now));
        }

        await db.SaveChangesAsync(ct);
        await SeedDemoExamAsync(adminId, ct);
    }

    /// <summary>Đề "C# Basic": 10 câu, 60 phút, đạt 50%, 3 lượt, gán nhóm DEMO, đã publish.</summary>
    private async Task SeedDemoExamAsync(Guid adminId, CancellationToken ct)
    {
        if (await db.Exams.AnyAsync(e => e.Code == DemoExamCode, ct))
        {
            return;
        }

        var details = new ExamDetails(
            "C# Basic",
            "Đề demo kiến thức C# cơ bản.",
            "Bài thi gồm 10 câu, thời gian 60 phút. Đáp án được tự động lưu.",
            null,
            null,
            3,
            AccessMode.Assigned,
            RetakeScoringPolicy.Highest);
        var settings = new VersionSettings(60, 50m, ScoreVisibility.Immediate, ReviewPolicy.AfterLastAttempt);
        var exam = Exam.Create(DemoExamCode, details, settings, adminId, Now);
        var version = exam.Versions.Single();

        var questions = await db.Questions.Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .Where(q => q.Code.StartsWith("CS-"))
            .OrderBy(q => q.Code)
            .ToListAsync(ct);
        questions.ForEach(q => version.AddQuestion(q, 1m, Now));

        var demoGroupId = await db.UserGroups.Where(g => g.Code == DemoGroupCode).Select(g => g.Id).SingleAsync(ct);
        exam.SetAssignments([demoGroupId], [], adminId, Now);
        db.Exams.Add(exam);

        var issues = version.ValidateForPublish(exam, hasAssignments: true, Now);
        if (issues.Count > 0)
        {
            throw new InvalidOperationException($"Đề demo không hợp lệ: {string.Join("; ", issues.Select(i => i.Message))}");
        }

        version.Publish(adminId, Now);
        exam.MarkPublished(adminId, Now);
        await db.SaveChangesAsync(ct);
    }
}
