using ELearning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace ELearning.TestSupport;

/// <summary>
/// Database PostgreSQL thật cho integration / API test (docs/08-kiem-thu.md mục 1).
/// - Nếu có biến môi trường ELEARNING_TEST_POSTGRES (connection string tới PostgreSQL server):
///   tạo database tạm tên ngẫu nhiên trên server đó.
/// - Nếu không: khởi động PostgreSQL bằng Testcontainers (cần Docker, ví dụ trên CI).
/// Database được áp migration thật và bị xóa khi test kết thúc.
/// </summary>
public sealed class SqlServerTestDatabase : IAsyncLifetime
{
    public const string ServerConnectionVariable = "ELEARNING_TEST_POSTGRES";

    private PostgreSqlContainer? _container;
    private string? _serverConnection;
    private string? _databaseName;
    private string? _appUser;

    public string ConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _serverConnection = Environment.GetEnvironmentVariable(ServerConnectionVariable);
        if (string.IsNullOrWhiteSpace(_serverConnection))
        {
            _container = new PostgreSqlBuilder("postgres:17-alpine")
                .WithDatabase("postgres")
                .WithUsername("postgres")
                .WithPassword("postgres")
                .Build();
            await _container.StartAsync();
            _serverConnection = _container.GetConnectionString();
        }

        _databaseName = $"elearning_test_{Guid.NewGuid():N}";

        await using (var adminConn = new NpgsqlConnection(_serverConnection))
        {
            await adminConn.OpenAsync();
            await using var cmd = adminConn.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE \"{_databaseName}\";";
            await cmd.ExecuteNonQueryAsync();
        }

        var builder = new NpgsqlConnectionStringBuilder(_serverConnection)
        {
            Database = _databaseName,
        };
        ConnectionString = builder.ConnectionString;

        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    /// <summary>
    /// Tạo tài khoản chỉ có quyền như API ở production (service db-role trong docker-compose.yml, giữ đồng bộ phần GRANT)
    /// và trả về connection string của nó: API cần thêm quyền nào thì test lỗi ngay, không đợi tới lúc deploy.
    /// </summary>
    public async Task<string> CreateAppUserAsync()
    {
        _appUser = $"app_{Guid.NewGuid():N}";
        var password = Guid.NewGuid().ToString("N");
        await ExecuteAsync($"CREATE ROLE {_appUser} LOGIN PASSWORD '{password}';");
        await GrantAppUserAsync();
        return new NpgsqlConnectionStringBuilder(ConnectionString) { Username = _appUser, Password = password }.ConnectionString;
    }

    /// <summary>Áp migration như lúc deploy: chạy bằng tài khoản quản trị, rồi cấp lại quyền cho tài khoản của API.</summary>
    /// <param name="target">Migration đích; null là mới nhất.</param>
    public async Task MigrateAsync(string? target)
    {
        await using (var context = CreateContext())
        {
            await MigrateAsync(context, target);
        }

        await GrantAppUserAsync();
    }

    /// <summary>
    /// Đưa database về một migration mà code hiện tại vẫn lưu và đọc được câu hỏi: ở schema trước D-104, D-105, model đã có bảng và
    /// cột mà database chưa có, nên dựng tạm chúng và bỏ đi ngay trước khi migration thật tạo. Chỉ có trong test, vì khi deploy
    /// migration luôn chạy trước API mới. Bảng tạm không có khóa ngoại để việc bỏ bảng không khóa "Questions".
    /// </summary>
    public static async Task MigrateAsync(ELearningDbContext context, string? target)
    {
        var all = context.Database.GetMigrations().ToList();
        var firstNew = all.FindIndex(m => m.EndsWith(FingerprintsMigration, StringComparison.Ordinal));
        var goesToNewSchema = target is null || all.IndexOf(target) >= firstNew;
        if (goesToNewSchema && !await HasMigrationAsync(context, PairsMigration))
        {
            if (!await HasMigrationAsync(context, FingerprintsMigration))
            {
                // Các migration cũ chạy khi phần dựng tạm còn đó, vì có test vừa chạy migration vừa dùng model hiện tại
                await context.Database.MigrateAsync(all[firstNew - 1]);
                await context.Database.ExecuteSqlRawAsync("""DROP TABLE IF EXISTS "QuestionFingerprints";""");
            }

            await context.Database.ExecuteSqlRawAsync("""
                ALTER TABLE "Questions" DROP COLUMN IF EXISTS "VariantGroupId";
                ALTER TABLE "ExamQuestions" DROP COLUMN IF EXISTS "VariantGroupId";
                """);
        }

        await context.Database.MigrateAsync(target);
        if (!await HasMigrationAsync(context, FingerprintsMigration))
        {
            await context.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "QuestionFingerprints" (
                    "QuestionId" uuid PRIMARY KEY, "RuleVersion" integer NOT NULL, "StemHash" uuid NOT NULL, "FormHash" uuid NOT NULL,
                    "OutlineHash" uuid NULL, "TextHash" uuid NOT NULL, "FoldedTextHash" uuid NOT NULL, "ContentHash" uuid NOT NULL,
                    "AnswerHash" uuid NOT NULL, "ImageHash" uuid NULL, "ImageCount" integer NOT NULL, "StampHash" uuid NOT NULL,
                    "CompareText" text NOT NULL, "PairsScannedAt" timestamptz NULL);
                ALTER TABLE "Questions" ADD COLUMN IF NOT EXISTS "VariantGroupId" uuid NULL;
                ALTER TABLE "ExamQuestions" ADD COLUMN IF NOT EXISTS "VariantGroupId" uuid NULL;
                """);
        }
    }

    private const string FingerprintsMigration = "_QuestionFingerprints";
    private const string PairsMigration = "_QuestionPairs";

    private static async Task<bool> HasMigrationAsync(ELearningDbContext context, string suffix) =>
        (await context.Database.GetAppliedMigrationsAsync()).Any(m => m.EndsWith(suffix, StringComparison.Ordinal));

    private Task GrantAppUserAsync() =>
        ExecuteAsync($"""
            GRANT USAGE ON SCHEMA public TO {_appUser};
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {_appUser};
            GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO {_appUser};
            REVOKE INSERT, UPDATE, DELETE ON "__EFMigrationsHistory" FROM {_appUser};
            """);

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();

        if (!string.IsNullOrWhiteSpace(_serverConnection) && !string.IsNullOrWhiteSpace(_databaseName))
        {
            try
            {
                await using var adminConn = new NpgsqlConnection(_serverConnection);
                await adminConn.OpenAsync();
                await using var cmd = adminConn.CreateCommand();
                cmd.CommandText = $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE);";
                await cmd.ExecuteNonQueryAsync();
                if (_appUser is not null)
                {
                    cmd.CommandText = $"DROP ROLE IF EXISTS {_appUser};";
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch
            {
                // Bỏ qua lỗi xóa db khi kết thúc test
            }
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    public ELearningDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ELearningDbContext>().UseNpgsql(ConnectionString).Options);
}
