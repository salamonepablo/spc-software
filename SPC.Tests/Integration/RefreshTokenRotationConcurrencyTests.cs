using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using SPC.API.Data.Identity;
using SPC.API.Services.Security;

namespace SPC.Tests.Integration;

/// <summary>
/// S5 refresh-token rotation under concurrency (T8c): two RotateAsync calls with the same token on two separate
/// SPCIdentityDbContext instances against the same relational database. Uses a shared-cache SQLite in-memory
/// database (always runs, no external server) because the EF InMemory provider has no conditional updates or
/// row-level concurrency. Both calls are forced to read the token before either writes (TOCTOU window).
/// </summary>
public sealed class RefreshTokenRotationConcurrencyTests : IAsyncLifetime
{
    private readonly string _connectionString = $"Data Source=refresh-race-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private SqliteConnection _keepAlive = null!;

    public async Task InitializeAsync()
    {
        _keepAlive = new SqliteConnection(_connectionString);
        await _keepAlive.OpenAsync();
        await using var db = CreateContext();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync() => await _keepAlive.DisposeAsync();

    [Fact]
    public async Task ConcurrentRotateWithSameToken_ExactlyOneRotates_AndFamilyKeepsAtMostOneActiveToken()
    {
        var (userId, rawToken) = await IssueTokenAsync();
        var bothRead = new AsyncCountdown(2);

        await using var first = CreateContext(new ReadBarrierInterceptor(bothRead));
        await using var second = CreateContext(new ReadBarrierInterceptor(bothRead));

        var results = await Task.WhenAll(
            Task.Run(() => CreateStore(first).RotateAsync(rawToken, null)),
            Task.Run(() => CreateStore(second).RotateAsync(rawToken, null)));

        bothRead.Reached.Should().BeTrue("both calls must read the token before either writes to reproduce the race");
        results.Count(r => r.Status == RefreshTokenStatus.Rotated).Should().Be(1);
        results.Count(r => r.Status is RefreshTokenStatus.ReuseDetected or RefreshTokenStatus.Invalid).Should().Be(1);

        await using var verify = CreateContext();
        var family = await verify.RefreshTokens.AsNoTracking().Where(t => t.UserId == userId).ToListAsync();
        family.Select(t => t.FamilyId).Distinct().Should().ContainSingle("rotation never forks a new family");
        family.Count(t => t.RevokedAtUtc == null).Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task SequentialRotate_StillRotatesOnce_AndSecondUseIsReuse()
    {
        var (userId, rawToken) = await IssueTokenAsync();

        RefreshTokenRotation rotated;
        await using (var db = CreateContext())
        {
            rotated = await CreateStore(db).RotateAsync(rawToken, null);
        }
        RefreshTokenRotation reused;
        await using (var db = CreateContext())
        {
            reused = await CreateStore(db).RotateAsync(rawToken, null);
        }

        rotated.Status.Should().Be(RefreshTokenStatus.Rotated);
        rotated.NewToken.Should().NotBeNullOrWhiteSpace();
        reused.Status.Should().Be(RefreshTokenStatus.ReuseDetected);
        await using var verify = CreateContext();
        (await verify.RefreshTokens.CountAsync(t => t.UserId == userId)).Should().Be(2);
        (await verify.RefreshTokens.CountAsync(t => t.UserId == userId && t.RevokedAtUtc == null)).Should().Be(0);
    }

    private SPCIdentityDbContext CreateContext(IInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<SPCIdentityDbContext>().UseSqlite(_connectionString);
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

    /// <summary>Counts down once per participant and lets everyone continue when all arrived (or after a timeout).</summary>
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
            await Task.WhenAny(_all.Task, Task.Delay(TimeSpan.FromSeconds(5)));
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
