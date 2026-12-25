using System.Data.Common;
using ELearning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ELearning.ApiTests.Infrastructure;

/// <summary>API có gắn đầu dò ở tầng database: ép lỗi lúc commit và đếm số dòng mỗi truy vấn trả về.</summary>
public sealed class ProbedApiFactory : ApiFactory
{
    public CommitFailure Commits { get; } = new();

    public RowCounter Rows { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ELearningDbContext>(options => options.AddInterceptors(Commits, Rows)));
    }
}

/// <summary>
/// Làm hỏng đúng một lần commit bằng lỗi tạm thời 40001 của PostgreSQL: dữ liệu bị rollback và EF chạy lại cả khối.
/// </summary>
public sealed class CommitFailure : DbTransactionInterceptor
{
    private int _countdown = -1;

    /// <summary>Đã ném lỗi hay chưa kể từ lần gọi <see cref="FailOnce"/> gần nhất.</summary>
    public bool Fired { get; private set; }

    /// <param name="skip">Số lần commit cho qua trước khi ném lỗi.</param>
    public void FailOnce(int skip = 0)
    {
        Fired = false;
        _countdown = skip;
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (_countdown >= 0 && _countdown-- == 0)
        {
            Fired = true;
            throw new PostgresException("could not serialize access", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure);
        }

        return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
    }
}

/// <summary>
/// Số dòng lớn nhất mà một truy vấn đọc về: phát hiện truy vấn nối nhiều danh sách làm số dòng nhân lên. Tự đếm khi đọc,
/// vì <c>ReadCount</c> của EF bằng 0 với các truy vấn con của <c>AsSplitQuery</c>.
/// </summary>
public sealed class RowCounter : DbCommandInterceptor
{
    private int _max;

    public int Max => _max;

    public void Reset() => _max = 0;

    /// <summary>Chỉ bọc truy vấn đọc: lệnh ghi của SaveChanges cần đúng kiểu reader của Npgsql.</summary>
    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default) =>
        new(command.CommandText.StartsWith("SELECT", StringComparison.Ordinal)
            ? new CountingReader(result, rows => _max = Math.Max(_max, rows))
            : result);

    private sealed class CountingReader(DbDataReader inner, Action<int> onRow) : DbDataReader
    {
        private int _rows;

        public override int Depth => inner.Depth;

        public override int FieldCount => inner.FieldCount;

        public override bool HasRows => inner.HasRows;

        public override bool IsClosed => inner.IsClosed;

        public override int RecordsAffected => inner.RecordsAffected;

        public override object this[int ordinal] => inner[ordinal];

        public override object this[string name] => inner[name];

        public override bool Read() => Count(inner.Read());

        public override async Task<bool> ReadAsync(CancellationToken cancellationToken) => Count(await inner.ReadAsync(cancellationToken));

        public override bool NextResult() => inner.NextResult();

        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => inner.NextResultAsync(cancellationToken);

        public override T GetFieldValue<T>(int ordinal) => inner.GetFieldValue<T>(ordinal);

        public override Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken) =>
            inner.GetFieldValueAsync<T>(ordinal, cancellationToken);

        public override bool IsDBNull(int ordinal) => inner.IsDBNull(ordinal);

        public override Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken) => inner.IsDBNullAsync(ordinal, cancellationToken);

        public override bool GetBoolean(int ordinal) => inner.GetBoolean(ordinal);

        public override byte GetByte(int ordinal) => inner.GetByte(ordinal);

        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) =>
            inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);

        public override char GetChar(int ordinal) => inner.GetChar(ordinal);

        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) =>
            inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);

        public override string GetDataTypeName(int ordinal) => inner.GetDataTypeName(ordinal);

        public override DateTime GetDateTime(int ordinal) => inner.GetDateTime(ordinal);

        public override decimal GetDecimal(int ordinal) => inner.GetDecimal(ordinal);

        public override double GetDouble(int ordinal) => inner.GetDouble(ordinal);

        public override System.Collections.IEnumerator GetEnumerator() => inner.GetEnumerator();

        public override Type GetFieldType(int ordinal) => inner.GetFieldType(ordinal);

        public override float GetFloat(int ordinal) => inner.GetFloat(ordinal);

        public override Guid GetGuid(int ordinal) => inner.GetGuid(ordinal);

        public override short GetInt16(int ordinal) => inner.GetInt16(ordinal);

        public override int GetInt32(int ordinal) => inner.GetInt32(ordinal);

        public override long GetInt64(int ordinal) => inner.GetInt64(ordinal);

        public override string GetName(int ordinal) => inner.GetName(ordinal);

        public override int GetOrdinal(string name) => inner.GetOrdinal(name);

        public override string GetString(int ordinal) => inner.GetString(ordinal);

        public override object GetValue(int ordinal) => inner.GetValue(ordinal);

        public override int GetValues(object[] values) => inner.GetValues(values);

        public override void Close() => inner.Close();

        public override Task CloseAsync() => inner.CloseAsync();

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            await base.DisposeAsync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private bool Count(bool hasRow)
        {
            if (hasRow)
            {
                onRow(++_rows);
            }

            return hasRow;
        }
    }
}
