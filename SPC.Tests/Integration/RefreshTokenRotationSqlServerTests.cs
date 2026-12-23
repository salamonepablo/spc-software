using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;

namespace SPC.Tests.Integration;

/// <summary>
/// S5 refresh-token rotation under real SQL Server row locks (T11). The SQLite twin
/// (<see cref="RefreshTokenRotationConcurrencyTests"/>) serializes writers and cannot prove the conditional claim.
/// Opt-in like <see cref="DeliveryNoteSqlServerTests"/>: skipped when SPC_REMITO_TEST_CONNECTION is absent, and
/// refused unless it targets the loopback SQL Server on port 1433.
/// Isolation: the test never touches the database named in the variable. It creates a dedicated, uniquely named
/// database on the same server, applies the Identity migrations there, and drops it on dispose, so no rows are left
/// in shared tables.
/// </summary>
[Collection(DeliveryNoteSqlServerCollection.Name)]
public sealed class RefreshTokenRotationSqlServerTests : IAsyncLifetime
{
    private const string ConnectionVariable = "SPC_REMITO_TEST_CONNECTION";
    private const int Iterations = 20;

    private string? _masterConnectionString;
    private string? _databaseName;
    private string? _connectionString;

    public async Task InitializeAsync()
    {
        var source = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(source))
        {
            return; // tests are skipped; nothing to create
        }

        var builder = new SqlConnectionStringBuilder(source);
        if (!IsLoopback(builder.DataSource))
        {
            throw new InvalidOperationException($"Refusing SQL integration test: {ConnectionVariable} DataSource must be localhost or 127.0.0.1 on port 1433.");
        }

        _databaseName = $"spc_refresh_race_{Guid.NewGuid():N}";
        builder.InitialCatalog = "master";
        _masterConnectionString = builder.ConnectionString;
        builder.InitialCatalog = _databaseName;
        _connectionString = builder.ConnectionString;

        await ExecuteMasterAsync($"CREATE DATABASE [{_databaseName}]");
        try
        {
            await using var db = CreateContext();
            await db.Database.MigrateAsync();
        }
        catch
        {
            // xUnit does not call DisposeAsync when InitializeAsync throws: do not leak the scratch database.
            try { await DisposeAsync(); } catch { /* keep the original failure */ }
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (_databaseName is null)
        {
            return;
        }

        SqlConnection.ClearAllPools();
        await ExecuteMasterAsync(
            $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]; END");
    }

    [RefreshSqlServerFact]
    public async Task ConcurrentRotateWithSameToken_OnSqlServer_ExactlyOneRotatesEveryIteration()
    {
        for (var i = 0; i < Iterations; i++)
        {
            var (userId, rawToken) = await IssueTokenAsync();
            var bothRead = new AsyncCountdown(2);

            await using var first = CreateContext(new ReadBarrierInterceptor(bothRead));
            await using var second = CreateContext(new ReadBarrierInterceptor(bothRead));

            var results = await Task.WhenAll(
                Task.Run(() => CreateStore(first).RotateAsync(rawToken, null)),
                Task.Run(() => CreateStore(second).RotateAsync(rawToken, null)));

            bothRead.Reached.Should().BeTrue($"iteration {i}: both calls must read the token before either claims it");
            results.Count(r => r.Status == RefreshTokenStatus.Rotated).Should().Be(1, $"iteration {i}");
            results.Count(r => r.Status is RefreshTokenStatus.ReuseDetected or RefreshTokenStatus.Invalid).Should().Be(1, $"iteration {i}");

            await using var verify = CreateContext();
            var family = await verify.RefreshTokens.AsNoTracking().Where(t => t.UserId == userId).ToListAsync();
            family.Select(t => t.FamilyId).Distinct().Should().ContainSingle($"iteration {i}: rotation never forks a family");
            family.Count(t => t.RevokedAtUtc == null).Should().BeLessThanOrEqualTo(1, $"iteration {i}");
        }
    }

    private SPCIdentityDbContext CreateContext(IInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<SPCIdentityDbContext>().UseSqlServer(_connectionString!);
        if (interceptor is not null)
        {
            builder.AddInterceptors(interceptor);
        }
        return new SPCIdentityDbContext(builder.Options);
    }

    private static RefreshTokenStore CreateStore(SPCIdentityDbContext db) =>
        new(db, Options.Create(new JwtOptions()), TimeProvider.System);

    private async Task<(string UserId, string RawToken)> IssueTokenAsync()
    {
        await using var db = CreateContext();
        var user = new ApplicationUser
        {
            UserName = $"race.{Guid.NewGuid():N}",
            NormalizedUserName = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            DisplayName = "Race",
            SecurityStamp = Guid.NewGuid().ToString()
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var raw = await CreateStore(db).IssueAsync(user.Id, null);
        return (user.Id, raw);
    }

    private async Task ExecuteMasterAsync(string sql)
    {
        await using var connection = new SqlConnection(_masterConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static bool IsLoopback(string dataSource)
    {
        var source = dataSource.Trim();
        return source.Equals("localhost,1433", StringComparison.OrdinalIgnoreCase)
            || source.Equals("127.0.0.1,1433", StringComparison.OrdinalIgnoreCase)
            || source.Equals("tcp:localhost,1433", StringComparison.OrdinalIgnoreCase)
            || source.Equals("tcp:127.0.0.1,1433", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class RefreshSqlServerFactAttribute : FactAttribute
    {
        public RefreshSqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            {
                Skip = $"No SQL executed: {ConnectionVariable} is absent. Opt in only with the dedicated local SQL Server connection.";
            }
        }
    }

    private sealed class AsyncCountdown(int participants)
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining = participants;

        public bool Reached => _all.Task.IsCompletedSuccessfully;

        public async Task SignalAndWaitAsync()
        {
            if (Interlocked.Decrement(ref _remaining) == 0)
            {
                _all.TrySetResult();
            }
            await Task.WhenAny(_all.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        }
    }

    /// <summary>Holds the first refresh-token read of its context until every participant has read.</summary>
    private sealed class ReadBarrierInterceptor(AsyncCountdown countdown) : DbCommandInterceptor
    {
        private int _fired;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("RefreshTokens", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _fired, 1) == 0)
            {
                await countdown.SignalAndWaitAsync();
            }
            return result;
        }
    }
}
