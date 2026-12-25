using System.Data.Common;
using ELearning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ELearning.ApiTests.Infrastructure;

/// <summary>CS-115: API chạy bằng tài khoản PostgreSQL chỉ đọc và ghi dữ liệu.</summary>
public sealed class DatabaseAccountTests(CommandLogApiFactory factory) : IClassFixture<CommandLogApiFactory>
{
    [Theory]
    [InlineData("CREATE TABLE should_fail (x int)")]
    [InlineData("ALTER TABLE \"Users\" ADD COLUMN should_fail int")]
    [InlineData("TRUNCATE \"AuditLogs\"")]
    [InlineData("DELETE FROM \"__EFMigrationsHistory\"")]
    [InlineData("SELECT pg_read_file('PG_VERSION')")]
    public async Task Api_account_cannot_change_schema_or_read_server_files(string sql)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ELearningDbContext>();

        var act = () => db.Database.ExecuteSqlRawAsync(sql);

        (await act.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task Changing_the_registration_setting_sends_no_ddl()
    {
        var client = factory.CreateHttpsClient();
        await client.LoginAsync(ApiFactory.AdminUserName, ApiFactory.AdminPassword);
        var (_, before) = await client.GetJsonAsync<RegistrationSetting>("/api/users/registration-setting");
        factory.Commands.Clear();

        try
        {
            var (_, changed) = await client.SendJsonAsync<RegistrationSetting>(
                HttpMethod.Patch, "/api/users/registration-setting", new { allowSelfRegistration = !before.Data!.AllowSelfRegistration });

            changed.Data!.AllowSelfRegistration.Should().Be(!before.Data.AllowSelfRegistration);
            factory.Commands.Should().Contain(sql => sql.Contains("SystemSettings"))
                .And.NotContain(sql => sql.Contains("CREATE TABLE"));
        }
        finally
        {
            // Giá trị được nhớ trong biến static, dùng chung với các factory khác
            await client.SendJsonAsync<RegistrationSetting>(
                HttpMethod.Patch, "/api/users/registration-setting", new { allowSelfRegistration = before.Data!.AllowSelfRegistration });
        }
    }

    private sealed record RegistrationSetting(bool AllowSelfRegistration);
}

/// <summary>API có ghi lại mọi câu lệnh SQL đã gửi.</summary>
public sealed class CommandLogApiFactory : ApiFactory
{
    public System.Collections.Concurrent.ConcurrentQueue<string> Commands { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ELearningDbContext>(options => options.AddInterceptors(new CommandLog(Commands))));
    }

    private sealed class CommandLog(System.Collections.Concurrent.ConcurrentQueue<string> commands) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            commands.Enqueue(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            commands.Enqueue(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
