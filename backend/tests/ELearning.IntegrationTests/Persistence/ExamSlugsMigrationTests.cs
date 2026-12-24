using ELearning.Domain.Identity;
using ELearning.Infrastructure.Persistence.Seed;
using ELearning.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ELearning.IntegrationTests.Persistence;

/// <summary>AC-21, AC-22 (D-91): đề có sẵn được đặt địa chỉ theo tên ở bước seed. Dùng database riêng vì đổi schema.</summary>
public sealed class ExamSlugsMigrationTests : IAsyncLifetime
{
    private const string Previous = "20261223132933_TeacherGradesEssays";
    private static readonly DateTime Start = new(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc);
    private readonly SqlServerTestDatabase _database = new();

    public Task InitializeAsync() => _database.InitializeAsync();

    public Task DisposeAsync() => _database.DisposeAsync();

    [Fact]
    public async Task Existing_exams_get_addresses_once_and_the_oldest_keeps_the_plain_one()
    {
        var owner = new User("slug_user", "slug@test.vn", "Người tạo", Start);
        await using (var context = _database.CreateContext())
        {
            context.Users.Add(owner);
            await context.SaveChangesAsync();
            await context.GetService<IMigrator>().MigrateAsync(Previous);
        }

        await InsertExamAsync("MOI", "Đề số 1", "PUBLISHED", 3);
        await InsertExamAsync("CU", "đề số 1", "CLOSED", 1);
        await InsertExamAsync("GIUA", "Đề Số 1", "PUBLISHED", 2);
        await InsertExamAsync("NHAP", "Đề số 1", "DRAFT", 0);
        await InsertExamAsync("CA_NHAN", "Đề số 1", "PUBLISHED", 0, owner.Id);
        await using (var context = _database.CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync();
        }

        await SeedAsync();
        var first = await ExamsAsync();
        await InsertExamAsync("THEM", "Đề số 1", "PUBLISHED", 4);
        await SeedAsync();
        var second = await ExamsAsync();

        first.Select(e => (e.Code, e.Slug)).Should().BeEquivalentTo(new (string, string?)[]
        {
            ("CU", "de-so-1"), ("GIUA", "De-So-1-2"), ("MOI", "De-so-1-3"), ("NHAP", null), ("CA_NHAN", null),
        });
        first.Should().OnlyContain(e => e.UpdatedAt == Start);
        second.Where(e => e.Code != "THEM").Should().BeEquivalentTo(first, "chạy seed lại không đổi đề đã có địa chỉ");
        second.Single(e => e.Code == "THEM").Slug.Should().Be("De-so-1-4");

        async Task InsertExamAsync(string code, string name, string status, int day, Guid? ownerUserId = null)
        {
            await using var context = _database.CreateContext();
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Exams" ("Id", "Code", "Name", "Status", "MaxAttempts", "AccessMode", "RetakeScoringPolicy", "Kind", "CreatedBy", "CreatedAt", "UpdatedAt", "OwnerUserId", "RowVersion")
                VALUES ({Guid.NewGuid()}, {code}, {name}, {status}, 1, 'PUBLIC', 'HIGHEST', 'GRADED', {owner.Id}, {Start.AddDays(day)}, {Start}, {ownerUserId}, {Guid.NewGuid().ToByteArray()})
                """);
        }
    }

    private async Task SeedAsync()
    {
        await using var context = _database.CreateContext();
        await new DatabaseSeeder(context, null!, TimeProvider.System, Options.Create(new SeedOptions()), NullLogger<DatabaseSeeder>.Instance)
            .SeedAsync(includeDevelopmentData: false);
    }

    private async Task<List<ExamRow>> ExamsAsync()
    {
        await using var context = _database.CreateContext();
        return await context.Exams.Select(e => new ExamRow(e.Code, e.Slug, e.NormalizedSlug, e.UpdatedAt)).ToListAsync();
    }

    private sealed record ExamRow(string Code, string? Slug, string? NormalizedSlug, DateTime? UpdatedAt);
}
