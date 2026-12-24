using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence.Seed;
using ELearning.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ELearning.IntegrationTests.Persistence;

/// <summary>AC-18 (D-90): vai trò Giáo viên được cấp Attempt.Grade một lần trên database đang có. Dùng database riêng vì đổi schema.</summary>
public sealed class TeacherGradesEssaysMigrationTests : IAsyncLifetime
{
    private const string Previous = "20261222183826_QuestionSetsAndExamScores";
    private readonly SqlServerTestDatabase _database = new();

    public Task InitializeAsync() => _database.InitializeAsync();

    public Task DisposeAsync() => _database.DisposeAsync();

    [Fact]
    public async Task Existing_database_gets_the_permission_once_and_keeps_the_others()
    {
        // Database mới dựng: seed cấp sẵn
        await SeedAsync();
        (await TeacherPermissionsAsync()).Should().BeEquivalentTo(Permissions.TeacherDefaults).And.Contain(Permissions.AttemptGrade);

        // Lùi về bản cũ (không giới hạn theo lớp) thì gỡ quyền; quản trị đã thêm một quyền khác
        await MigrateAsync(Previous);
        await SetTeacherPermissionsAsync(Permissions.AttendanceTake, Permissions.QuestionView);

        await MigrateAsync(null);
        (await TeacherPermissionsAsync()).Should().BeEquivalentTo([Permissions.AttendanceTake, Permissions.QuestionView, Permissions.AttemptGrade]);

        // Quản trị bỏ quyền rồi khởi động lại: migration và seed đều không cấp lại
        await SetTeacherPermissionsAsync(Permissions.AttendanceTake);
        await MigrateAsync(null);
        await SeedAsync();
        (await TeacherPermissionsAsync()).Should().BeEquivalentTo([Permissions.AttendanceTake]);
    }

    [Fact]
    public async Task Down_removes_only_the_grading_permission()
    {
        await SeedAsync();

        await MigrateAsync(Previous);

        (await TeacherPermissionsAsync()).Should().BeEquivalentTo([Permissions.AttendanceTake, Permissions.ZaloSend]);
    }

    private async Task MigrateAsync(string? target)
    {
        await using var context = _database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>Không có Seed:AdminPassword nên không tạo tài khoản, chỉ seed quyền và vai trò.</summary>
    private async Task SeedAsync()
    {
        await using var context = _database.CreateContext();
        await new DatabaseSeeder(context, null!, TimeProvider.System, Options.Create(new SeedOptions()), NullLogger<DatabaseSeeder>.Instance)
            .SeedAsync(includeDevelopmentData: false);
    }

    private async Task SetTeacherPermissionsAsync(params string[] codes)
    {
        await using var context = _database.CreateContext();
        var ids = await context.Permissions.Where(p => codes.Contains(p.Code)).Select(p => p.Id).ToListAsync();
        (await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Code == Role.TeacherCode)).SetPermissions(ids);
        await context.SaveChangesAsync();
    }

    private async Task<List<string>> TeacherPermissionsAsync()
    {
        await using var context = _database.CreateContext();
        return await context.Roles.Where(r => r.Code == Role.TeacherCode).SelectMany(r => r.Permissions).Select(p => p.Permission.Code).ToListAsync();
    }
}
