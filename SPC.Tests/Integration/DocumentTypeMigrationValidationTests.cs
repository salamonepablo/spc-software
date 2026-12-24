using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SPC.API.Data;
using SPC.API.Services.CurrentAccount;
using Microsoft.Extensions.Logging.Abstractions;

namespace SPC.Tests.Integration;

/// <summary>
/// Runs in the serial SQL Server collection (no other test class competes for LocalDB). Failure seen in isolated runs
/// (polish S4): <c>SqlException: Cannot release the application lock (... '__EFMigrationsLock') because it is not
/// currently held</c>: the pooled connection that holds EF's session-scoped migration lock was dropped and SqlClient's
/// idle connection resiliency reopened it, which loses the lock. It is a LocalDB connection hiccup, not a migration
/// defect, so each scenario runs on a fresh database and is repeated (bounded) only for that infrastructure error;
/// every assertion failure still fails the test on the first attempt.
/// </summary>
[Collection(DeliveryNoteSqlServerCollection.Name)]
public class DocumentTypeMigrationValidationTests
{
    private const int MaxAttempts = 3;

    [Fact]
    public Task DocumentTypeMasterCatalogUpgrade_MigratesLegacyRows_AndRemainsConsistent() =>
        RunOnFreshDatabaseAsync("SPC_DocTypeMigration", MasterCatalogUpgradeScenarioAsync);

    private static async Task MasterCatalogUpgradeScenarioAsync(string connectionString)
    {
        await using var arrangeContext = CreateSqlServerContext(connectionString);
        await arrangeContext.Database.EnsureDeletedAsync();

        var migrator = arrangeContext.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("20260320000032_SplitServicesCQRSLite");

        await arrangeContext.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID('dbo.DocumentTypes', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.DocumentTypes
                (
                    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    Code NVARCHAR(10) NOT NULL,
                    Description NVARCHAR(100) NOT NULL,
                    BalanceImpact INT NOT NULL,
                    IsBillingLine BIT NOT NULL,
                    IsActive BIT NOT NULL
                );
            END

            IF NOT EXISTS (SELECT 1 FROM DocumentTypes WHERE Code = 'NC')
                INSERT INTO DocumentTypes (Code, Description, BalanceImpact, IsBillingLine, IsActive)
                VALUES ('NC', 'Nota de Crédito', -1, 1, 1);

            IF NOT EXISTS (SELECT 1 FROM DocumentTypes WHERE Code = 'ND')
                INSERT INTO DocumentTypes (Code, Description, BalanceImpact, IsBillingLine, IsActive)
                VALUES ('ND', 'Nota de Débito', 1, 1, 1);

            IF NOT EXISTS (SELECT 1 FROM DocumentTypes WHERE Code = 'RE')
                INSERT INTO DocumentTypes (Code, Description, BalanceImpact, IsBillingLine, IsActive)
                VALUES ('RE', 'Recibo', -1, 1, 1);

            IF NOT EXISTS (SELECT 1 FROM DocumentTypes WHERE Code = 'NDI')
                INSERT INTO DocumentTypes (Code, Description, BalanceImpact, IsBillingLine, IsActive)
                VALUES ('NDI', 'Nota de Débito Interna', 1, 0, 1);

            IF NOT EXISTS (SELECT 1 FROM DocumentTypes WHERE Code = 'XX')
                INSERT INTO DocumentTypes (Code, Description, BalanceImpact, IsBillingLine, IsActive)
                VALUES ('XX', 'Legacy Unknown', 1, 1, 1);
            """);

        await migrator.MigrateAsync("20260329235000_DocumentTypeMasterCatalogUpgrade");
        await migrator.MigrateAsync("20260329235000_DocumentTypeMasterCatalogUpgrade");

        await using var assertContext = CreateSqlServerContext(connectionString);
        var requiredCodes = new[] { "FA", "FB", "NCA", "NCB", "NDA", "NDB", "PR", "PG", "SI", "OT" };

        var catalog = await assertContext.DocumentTypes.AsNoTracking().ToListAsync();

        catalog.Select(x => x.ShortCode).Should().Contain(requiredCodes);
        catalog.Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.LabelEs));
        catalog.Should().OnlyContain(x => !string.IsNullOrWhiteSpace(x.LabelEn));
        catalog.Select(x => x.ShortCode).Should().OnlyHaveUniqueItems();

        catalog.Should().Contain(x => x.Code == "NCA" && x.ShortCode == "NCA");
        catalog.Should().Contain(x => x.Code == "NDA" && x.ShortCode == "NDA");
        catalog.Should().Contain(x => x.Code == "PG" && x.ShortCode == "PG");
        catalog.Should().Contain(x => x.Code == "NDB" && x.ShortCode == "NDB");
        catalog.Should().Contain(x => x.Code == "OT" && x.ShortCode == "OT");
    }

    [Fact]
    public Task DocumentTypeCatalogVerifier_PassesAfterMigration_AndFailsWhenRequiredCodeInactive() =>
        RunOnFreshDatabaseAsync("SPC_DocTypeVerifier", VerifierScenarioAsync);

    private static async Task VerifierScenarioAsync(string connectionString)
    {
        await using var arrangeContext = CreateSqlServerContext(connectionString);
        await arrangeContext.Database.EnsureDeletedAsync();
        await arrangeContext.Database.MigrateAsync();

        var verifier = new DocumentTypeCatalogVerifier(arrangeContext, NullLogger<DocumentTypeCatalogVerifier>.Instance);
        await verifier.Awaiting(v => v.ValidateRequiredShortCodesAsync())
            .Should().NotThrowAsync();

        var ot = await arrangeContext.DocumentTypes.SingleAsync(x => x.ShortCode == "OT");
        ot.IsActive = false;
        await arrangeContext.SaveChangesAsync();

        await verifier.Awaiting(v => v.ValidateRequiredShortCodesAsync())
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*OT*");
    }

    /// <summary>
    /// Creates a unique database name per attempt, runs the scenario and always drops the database. Only the lost
    /// migration lock (and connection timeouts while LocalDB starts) is repeated, up to <see cref="MaxAttempts"/>.
    /// </summary>
    private static async Task RunOnFreshDatabaseAsync(string prefix, Func<string, Task> scenario)
    {
        for (var attempt = 1; ; attempt++)
        {
            var connectionString = GetTestConnectionString($"{prefix}_{Guid.NewGuid():N}");
            try
            {
                await scenario(connectionString);
                return;
            }
            catch (Exception exception) when (attempt < MaxAttempts && IsTransientLocalDbFailure(exception))
            {
                // A fresh database name and a new attempt; the failed one is dropped in finally.
            }
            finally
            {
                await DropDatabaseAsync(connectionString);
            }
        }
    }

    private static bool IsTransientLocalDbFailure(Exception exception) =>
        exception is SqlException sql
        && (sql.Message.Contains("__EFMigrationsLock", StringComparison.Ordinal) || sql.Number is -2 or 53 or 4060 or 40 or 233);

    private static async Task DropDatabaseAsync(string connectionString)
    {
        await using var cleanupContext = CreateSqlServerContext(connectionString);
        await cleanupContext.Database.EnsureDeletedAsync();
    }

    private static string GetTestConnectionString(string databaseName)
    {
        var saPassword = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        return string.IsNullOrEmpty(saPassword)
            ? $"Server=(localdb)\\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=60;"
            : $"Server=localhost,1433;Database={databaseName};User Id=sa;Password={saPassword};TrustServerCertificate=True;";
    }

    private static SPCDbContext CreateSqlServerContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<SPCDbContext>()
            .UseSqlServer(connectionString)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning))
            .Options;

        return new SPCDbContext(options);
    }
}
