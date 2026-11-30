using HostGrid.Api.Data;
using HostGrid.Api.Entities.Finance;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed partial class MigrationReplayTests
{
    [Fact]
    public async Task FinancialOperationMigrationUpgradesThirteenthMigrationAndReapplies()
    {
        await using var catalog = new SqlServerFixture(BaselineMigrationId);
        await catalog.InitializeAsync();
        await using var db = catalog.CreateContext(LegacyOrganizationId);
        await InsertLegacyFinancialFixturesAsync(db);
        await db.Database.MigrateAsync(PreviousMigrationId, Token);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE [booking].[ReservationPayment] SET [IdempotencyKey] = N'preserved-payment-key' WHERE [Id] = {LegacyPayment2Id};
            UPDATE [booking].[ReservationRefund] SET [IdempotencyKey] = N'preserved-refund-key' WHERE [Id] = {LegacyRefundId};
            INSERT INTO [system].[AuditLog] ([OrganizationId], [ActorId], [Action], [ResourceType], [ResourceId], [CorrelationId], [OccurredAt])
            VALUES ({LegacyOrganizationId}, {LegacyManagerUserId}, N'synthetic_audit', N'Reservation', {LegacyReservation2Id},
                N'R1-migration', SYSUTCDATETIME());
            """, Token);
        var before = await SnapshotFinancialRowsAsync(db);
        Assert.Contains("preserved-payment-key", before);
        Assert.Contains("preserved-refund-key", before);
        Assert.Contains("R1-migration", before);

        await db.Database.MigrateAsync(Token);
        await AssertRegistrySchemaAsync(db);
        Assert.Equal(before, await SnapshotFinancialRowsAsync(db));

        await db.Database.MigrateAsync(PreviousMigrationId, Token);
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*) AS [Value] FROM sys.tables WHERE object_id = OBJECT_ID(N'finance.FinancialOperation')
            """).SingleAsync(Token));
        Assert.Equal(before, await SnapshotFinancialRowsAsync(db));

        await db.Database.MigrateAsync(Token);
        await AssertRegistrySchemaAsync(db);
        Assert.Equal(before, await SnapshotFinancialRowsAsync(db));
    }

    private static Task<string> SnapshotFinancialRowsAsync(HostGridDbContext db) =>
        db.Database.SqlQueryRaw<string>("""
            SELECT (SELECT
                JSON_QUERY((SELECT * FROM [booking].[Reservation] ORDER BY [Id] FOR JSON PATH, INCLUDE_NULL_VALUES)) AS reservations,
                JSON_QUERY((SELECT * FROM [booking].[ReservationPayment] ORDER BY [Id] FOR JSON PATH, INCLUDE_NULL_VALUES)) AS payments,
                JSON_QUERY((SELECT * FROM [booking].[ReservationRefund] ORDER BY [Id] FOR JSON PATH, INCLUDE_NULL_VALUES)) AS refunds,
                JSON_QUERY((SELECT * FROM [booking].[ReservationCancellation] ORDER BY [Id] FOR JSON PATH, INCLUDE_NULL_VALUES)) AS cancellations,
                JSON_QUERY((SELECT * FROM [booking].[ReservationNight] ORDER BY [Id] FOR JSON PATH, INCLUDE_NULL_VALUES)) AS nights,
                JSON_QUERY((SELECT * FROM [system].[AuditLog] ORDER BY [Id] FOR JSON PATH, INCLUDE_NULL_VALUES)) AS audits
                FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) AS [Value]
            """).SingleAsync(Token);

    private static async Task AssertRegistrySchemaAsync(HostGridDbContext db)
    {
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Set<FinancialOperation>().ToListAsync(Token));
        Assert.Equal(7, await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*) AS [Value] FROM sys.foreign_keys
            WHERE parent_object_id = OBJECT_ID(N'finance.FinancialOperation')
              AND is_not_trusted = 0 AND is_disabled = 0 AND delete_referential_action = 0
            """).SingleAsync(Token));
        Assert.Equal(5, await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*) AS [Value] FROM sys.check_constraints
            WHERE parent_object_id = OBJECT_ID(N'finance.FinancialOperation') AND is_not_trusted = 0 AND is_disabled = 0
            """).SingleAsync(Token));
        var activeFilter = await db.Database.SqlQueryRaw<string>("""
            SELECT filter_definition AS [Value] FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'finance.FinancialOperation')
                AND name = N'UX_FinancialOperation_PreparedReservation' AND is_unique = 1
            """).SingleAsync(Token);
        Assert.Equal("[State]=1", activeFilter.Replace("(", "").Replace(")", "").Replace(" ", ""));
    }
}
