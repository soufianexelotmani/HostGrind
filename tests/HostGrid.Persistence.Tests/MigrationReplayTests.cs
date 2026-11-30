using HostGrid.Api.Data;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Entities.Identity;
using HostGrid.Api.Entities.Organization;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Enums;
using HostGrid.Api.Security;
using HostGrid.Api.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed partial class MigrationReplayTests
{
    private const string BaselineMigrationId = "20261127175516_ReservationLifecycleHistory";
    private const string PreviousMigrationId = "20261128131537_FinancialIdempotencyIndex";
    private const string LatestMigrationId = "20261130133547_DurableFinancialOperationRegistry";
    private const int ExpectedAppliedMigrationCount = 14;

    private static readonly string[] AppliedMigrations =
    [
        "20261125223356_InitialHostGrid",
        "20261125225143_AuthenticationSecurity",
        "20261125234521_PropertyPortfolio",
        "20261126165727_ManagementContractArchive",
        "20261126200005_PropertyInventoryNotes",
        "20261127133709_BookingAvailabilityFoundation",
        "20261127142833_GuestReservationManagement",
        "20261127161858_CalendarBlockLifecycle",
        "20261127175516_ReservationLifecycleHistory",
        "20261127225126_ReservationFinancialManagement",
        "20261128023816_ReservationCancellationReleaseConstraint",
        "20261128122046_FinancialIdempotencyKey",
        PreviousMigrationId,
        LatestMigrationId
    ];

    private static readonly Guid LegacyOrganizationId = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid LegacyManagerUserId = Guid.Parse("a0000000-0000-0000-0000-000000000002");
    private static readonly Guid LegacyOwnerUserId = Guid.Parse("a0000000-0000-0000-0000-000000000003");
    private static readonly Guid LegacyManagerMemberId = Guid.Parse("a0000000-0000-0000-0000-000000000004");
    private static readonly Guid LegacyOwnerMemberId = Guid.Parse("a0000000-0000-0000-0000-000000000005");
    private static readonly Guid LegacyOwnerId = Guid.Parse("a0000000-0000-0000-0000-000000000006");
    private static readonly Guid LegacyPropertyId = Guid.Parse("a0000000-0000-0000-0000-000000000007");
    private static readonly Guid LegacyGuestId = Guid.Parse("a0000000-0000-0000-0000-000000000008");
    private static readonly Guid LegacyReservation1Id = Guid.Parse("a0000000-0000-0000-0000-000000000009");
    private static readonly Guid LegacyReservation2Id = Guid.Parse("a0000000-0000-0000-0000-00000000000a");
    private static readonly Guid LegacyPayment1Id = Guid.Parse("a0000000-0000-0000-0000-00000000000b");
    private static readonly Guid LegacyPayment2Id = Guid.Parse("a0000000-0000-0000-0000-00000000000c");
    private static readonly Guid LegacyRefundId = Guid.Parse("a0000000-0000-0000-0000-00000000000d");
    private static readonly Guid LegacyCancellationId = Guid.Parse("a0000000-0000-0000-0000-00000000000e");
    private static readonly Guid LegacyRevisionId = Guid.Parse("a0000000-0000-0000-0000-00000000000f");
    private static readonly Guid LegacyNightPrice1Id = Guid.Parse("a0000000-0000-0000-0000-000000000010");
    private static readonly Guid LegacyNightPrice2Id = Guid.Parse("a0000000-0000-0000-0000-000000000011");
    private static readonly Guid LegacyNightPrice3Id = Guid.Parse("a0000000-0000-0000-0000-000000000012");
    private static readonly Guid LegacyNightPrice4Id = Guid.Parse("a0000000-0000-0000-0000-000000000013");
    private static readonly Guid LegacyReservationNight1Id = Guid.Parse("a0000000-0000-0000-0000-000000000014");
    private static readonly Guid LegacyReservationNight2Id = Guid.Parse("a0000000-0000-0000-0000-000000000015");
    private static readonly Guid LegacyReservationNight3Id = Guid.Parse("a0000000-0000-0000-0000-000000000016");
    private static readonly Guid LegacyReservationNight4Id = Guid.Parse("a0000000-0000-0000-0000-000000000017");
    private static readonly Guid LegacyClosureId = Guid.Parse("a0000000-0000-0000-0000-000000000018");
    private static readonly Guid LegacyHistory1Id = Guid.Parse("a0000000-0000-0000-0000-000000000019");
    private static readonly Guid LegacyHistory2Id = Guid.Parse("a0000000-0000-0000-0000-00000000001a");
    private static readonly Guid LegacyHistory3Id = Guid.Parse("a0000000-0000-0000-0000-00000000001b");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FinancialMigrationsFreshReplay()
    {
        var fresh = new SqlServerFixture();
        try
        {
            await fresh.InitializeAsync();
            await using var context = fresh.CreateContext(Guid.NewGuid());
            await AssertRegistrySchemaAsync(context);

            var applied = (await context.Database.GetAppliedMigrationsAsync(Token)).ToArray();
            Assert.Equal(ExpectedAppliedMigrationCount, applied.Length);
            for (var index = 0; index < AppliedMigrations.Length; index++)
            {
                Assert.Equal(AppliedMigrations[index], applied[index]);
            }

            Assert.Equal(LatestMigrationId, applied[AppliedMigrations.Length - 1]);
            Assert.Empty(await context.Database.GetPendingMigrationsAsync(Token));

            var schemas = await context.Database.SqlQueryRaw<string>("""
                SELECT DISTINCT s.name AS [Value]
                FROM sys.tables t JOIN sys.schemas s ON t.schema_id = s.schema_id
                WHERE t.name <> '__EFMigrationsHistory'
                """).ToListAsync(Token);
            Assert.Equal(
                new[]
                {
                    "booking", "communication", "document", "expense", "finance", "identity", "operation",
                    "organization", "property", "reporting", "system"
                }.Order(),
                schemas.Order());

            var tables = await context.Database.SqlQueryRaw<string>("""
                SELECT CONCAT(s.name, '.', t.name) AS [Value]
                FROM sys.tables t JOIN sys.schemas s ON t.schema_id = s.schema_id
                WHERE t.name IN ('Reservation','ReservationPayment','ReservationCancellation','ReservationRefund','ReservationNight','ReservationPriceRevision','ReservationNightPrice','MonthlyClosure','ReservationStatusHistory','StoredFile')
                """).ToListAsync(Token);
            foreach (var expected in new[]
            {
                "booking.Reservation", "booking.ReservationPayment", "booking.ReservationCancellation", "booking.ReservationRefund",
                "booking.ReservationNight", "booking.ReservationPriceRevision", "booking.ReservationNightPrice", "finance.MonthlyClosure",
                "booking.ReservationStatusHistory", "document.StoredFile"
            })
            {
                Assert.Contains(expected, tables);
            }

            var columns = await context.Database.SqlQueryRaw<string>("""
                SELECT CONCAT(s.name, '.', t.name, '.', c.name, ':', CASE WHEN c.is_nullable = 1 THEN 'nullable' ELSE 'required' END) AS [Value]
                FROM sys.columns c
                JOIN sys.tables t ON t.object_id = c.object_id
                JOIN sys.schemas s ON s.schema_id = t.schema_id
                WHERE t.name IN ('ReservationPayment','ReservationRefund','ReservationCancellation')
                """).ToListAsync(Token);
            foreach (var expected in new[]
            {
                "booking.ReservationPayment.Currency:required",
                "booking.ReservationPayment.EvidenceFileId:nullable",
                "booking.ReservationPayment.IsReversed:required",
                "booking.ReservationPayment.Notes:nullable",
                "booking.ReservationPayment.RecordedAt:required",
                "booking.ReservationPayment.RecordedBy:required",
                "booking.ReservationPayment.ReplacedByPaymentId:nullable",
                "booking.ReservationPayment.ReversesPaymentId:nullable",
                "booking.ReservationPayment.IdempotencyKey:nullable",
                "booking.ReservationPayment.RowVersion:required",
                "booking.ReservationRefund.Currency:required",
                "booking.ReservationRefund.EvidenceFileId:nullable",
                "booking.ReservationRefund.IsReversed:required",
                "booking.ReservationRefund.Method:required",
                "booking.ReservationRefund.Reason:required",
                "booking.ReservationRefund.RefundedOn:required",
                "booking.ReservationRefund.RecordedAt:required",
                "booking.ReservationRefund.RecordedBy:required",
                "booking.ReservationRefund.ReversedByRefundId:nullable",
                "booking.ReservationRefund.IdempotencyKey:nullable",
                "booking.ReservationRefund.RowVersion:required",
                "booking.ReservationCancellation.ActualPlatformFees:nullable",
                "booking.ReservationCancellation.AvailabilityReleasedFrom:nullable",
                "booking.ReservationCancellation.CancellationCommission:nullable",
                "booking.ReservationCancellation.Initiator:required",
                "booking.ReservationCancellation.NetCancellationRevenue:nullable",
                "booking.ReservationCancellation.OutstandingBalance:nullable",
                "booking.ReservationCancellation.RefundPayable:nullable",
                "booking.ReservationCancellation.RecordedAt:required",
                "booking.ReservationCancellation.RecordedBy:required",
                "booking.ReservationCancellation.RowVersion:required"
            })
            {
                Assert.Contains(expected, columns);
            }

            var foreignKeys = await context.Database.SqlQueryRaw<string>("""
                SELECT fk.name AS [Value]
                FROM sys.foreign_keys fk
                """).ToListAsync(Token);
            foreach (var expected in new[]
            {
                "FK_ReservationPayment_Reservation_OrganizationId_ReservationId",
                "FK_ReservationRefund_Reservation_OrganizationId_ReservationId",
                "FK_ReservationRefund_ReservationPayment_OrganizationId_PaymentId_ReservationId",
                "FK_ReservationCancellation_Reservation_OrganizationId_ReservationId",
                "FK_Reservation_StoredFile_OrganizationId_HistoricalEvidenceId"
            })
            {
                Assert.Contains(expected, foreignKeys);
            }

            var checkConstraints = await context.Database.SqlQueryRaw<string>("""
                SELECT cc.name AS [Value]
                FROM sys.check_constraints cc
                """).ToListAsync(Token);
            foreach (var expected in new[]
            {
                "CK_ReservationPayment_Amount",
                "CK_ReservationPayment_Receiver",
                "CK_ReservationPayment_Method",
                "CK_ReservationCancellation_RetainedFee",
                "CK_ReservationRefund_Amount",
                "CK_ReservationRefund_Payer",
                "CK_Reservation_AvailabilityRelease",
                "CK_Reservation_RevenueInput",
                "CK_Reservation_Status",
                "CK_MonthlyClosure_Profit"
            })
            {
                Assert.Contains(expected, checkConstraints);
            }

            var filteredIndexes = await context.Database.SqlQueryRaw<string>("""
                SELECT i.name AS [Value]
                FROM sys.indexes i
                WHERE i.filter_definition IS NOT NULL AND i.name LIKE N'IX_Reservation%Idempotency%'
                """).ToListAsync(Token);
            Assert.Contains("IX_ReservationPayment_OrganizationId_ReservationId_IdempotencyKey", filteredIndexes);
            Assert.Contains("IX_ReservationRefund_OrganizationId_ReservationId_IdempotencyKey", filteredIndexes);

            var triggers = await context.Database.SqlQueryRaw<string>("""
                SELECT CONCAT(OBJECT_SCHEMA_NAME(t.parent_id), '.', t.name) AS [Value]
                FROM sys.triggers t
                WHERE t.name IN ('ProtectClosedMonthlyClosure', 'ProtectClosedMonthlyClosureLines')
                """).ToListAsync(Token);
            Assert.Contains("finance.ProtectClosedMonthlyClosure", triggers);
            Assert.Contains("finance.ProtectClosedMonthlyClosureLines", triggers);

            var tenantId = Guid.NewGuid();
            await using var tenantContext = fresh.CreateContext(tenantId);
            var managerUserId = Guid.NewGuid();
            var ownerId = Guid.NewGuid();
            tenantContext.AddRange(
                new Organization { Id = tenantId, Reference = "FRESH-MIGRATION-ORG", Name = "Fresh migration replay organization", IsActive = true },
                new ApplicationUser
                {
                    Id = managerUserId, UserName = "fresh.manager@hostgrid.test", NormalizedUserName = "FRESH.MANAGER@HOSTGRID.TEST",
                    Email = "fresh.manager@hostgrid.test", NormalizedEmail = "FRESH.MANAGER@HOSTGRID.TEST", IsActive = true,
                    EmailConfirmed = true, PhoneNumberConfirmed = false, TwoFactorEnabled = false, LockoutEnabled = true, AccessFailedCount = 0
                },
                new OrganizationMember { OrganizationId = tenantId, UserId = managerUserId, Role = OrganizationRole.Manager, IsActive = true },
                new Owner { Id = ownerId, OrganizationId = tenantId, UserId = managerUserId, IsArchived = false, Reference = "FRESH-MIGRATION-OWNER", Name = "Fresh migration replay owner", IsActive = true });
            await tenantContext.SaveChangesAsync(Token);
            var propertyTypeId = await tenantContext.Set<PropertyType>().Where(type => type.Code == "Studio").Select(type => type.Id).SingleAsync(Token);
            var property = new Property
            {
                OrganizationId = tenantId, OwnerId = ownerId, TypeId = propertyTypeId, Reference = "FRESH-MIGRATION-PROPERTY",
                Name = "Fresh migration replay property", Address = "Fresh avenue 1", City = "Fresh city", MaxGuests = 2, Bedrooms = 1,
                Bathrooms = 1, BaseNightlyRate = 850m, CheckInTime = new TimeOnly(15, 0), CheckOutTime = new TimeOnly(11, 0),
                Status = PropertyStatus.Active, OperationalStatus = OperationalStatus.Ready, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
            };
            tenantContext.Add(property);
            await tenantContext.SaveChangesAsync(Token);
            var guest = new Guest { OrganizationId = tenantId, Name = "Fresh migration replay guest" };
            tenantContext.Add(guest);
            await tenantContext.SaveChangesAsync(Token);
            var reservation = new Reservation
            {
                OrganizationId = tenantId, PropertyId = property.Id, GuestId = guest.Id, Reference = "FRESH-MIGRATION-RESERVATION-1",
                Source = BookingSource.Direct, CheckInDate = new DateOnly(2032, 2, 27), CheckOutDate = new DateOnly(2032, 2, 29),
                Adults = 2, Children = 0, RevenueInputMode = RevenueInputMode.NetDirect, NetPlatformRevenue = 2400m,
                CommissionRateSnapshot = 20m, CommissionAmount = 480m, Status = ReservationStatus.Confirmed, PaymentStatus = PaymentStatus.Unpaid
            };
            tenantContext.Add(reservation);
            await tenantContext.SaveChangesAsync(Token);
            var payment = new ReservationPayment
            {
                OrganizationId = tenantId, ReservationId = reservation.Id, Amount = 600m, Currency = "MAD", PaidOn = new DateOnly(2032, 2, 28),
                RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Receiver = SettlementParty.Guest, Method = PaymentMethod.Card,
                Reference = "FRESH-MIGRATION-PAYMENT-1", IdempotencyKey = "FRESH-MIGRATION-PAYMENT-KEY-1"
            };
            tenantContext.Add(payment);
            await tenantContext.SaveChangesAsync(Token);
            var refund = new ReservationRefund
            {
                OrganizationId = tenantId, ReservationId = reservation.Id, PaymentId = payment.Id, Amount = 150m, Currency = "MAD",
                RefundedOn = new DateOnly(2032, 3, 1), RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Payer = SettlementParty.Guest,
                Method = PaymentMethod.Card, Reason = "Fresh migration replay refund", Reference = "FRESH-MIGRATION-REFUND-1",
                IdempotencyKey = "FRESH-MIGRATION-REFUND-KEY-1"
            };
            tenantContext.Add(refund);
            await tenantContext.SaveChangesAsync(Token);

            var storedPayment = await tenantContext.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == payment.Id, Token);
            Assert.Equal("MAD", storedPayment.Currency);
            Assert.Equal("FRESH-MIGRATION-PAYMENT-1", storedPayment.Reference);
            Assert.Equal("FRESH-MIGRATION-PAYMENT-KEY-1", storedPayment.IdempotencyKey);
            Assert.Null(storedPayment.EvidenceFileId);

            tenantContext.ChangeTracker.Clear();
            var duplicate = new ReservationPayment
            {
                OrganizationId = tenantId, ReservationId = reservation.Id, Amount = 600m, Currency = "MAD", PaidOn = new DateOnly(2032, 2, 28),
                RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Receiver = SettlementParty.Guest, Method = PaymentMethod.Card,
                Reference = "FRESH-MIGRATION-PAYMENT-1-DUPLICATE", IdempotencyKey = "FRESH-MIGRATION-PAYMENT-KEY-1"
            };
            tenantContext.Add(duplicate);
            await SaveExpectingSqlErrorAsync(tenantContext, 2601, 2627);

            tenantContext.ChangeTracker.Clear();
            tenantContext.Add(new ReservationRefund
            {
                OrganizationId = tenantId, ReservationId = reservation.Id, PaymentId = payment.Id, Amount = 150m, Currency = "MAD",
                RefundedOn = refund.RefundedOn, RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Payer = refund.Payer,
                Method = refund.Method, Reason = "Synthetic duplicate", IdempotencyKey = refund.IdempotencyKey
            });
            var conflict = await Assert.ThrowsAsync<SecurityRequestException>(() => FinancialIdempotency.SaveNewAsync(tenantContext,
                "IX_ReservationRefund_OrganizationId_ReservationId_IdempotencyKey", Token));
            Assert.Equal("idempotency_conflict", conflict.Code);

            tenantContext.ChangeTracker.Clear();
            var sameTenantOtherReservation = new Reservation
            {
                OrganizationId = tenantId, PropertyId = property.Id, GuestId = guest.Id, Reference = "FRESH-MIGRATION-RESERVATION-3",
                Source = BookingSource.Direct, CheckInDate = new(2032, 3, 5), CheckOutDate = new(2032, 3, 7),
                Adults = 1, RevenueInputMode = RevenueInputMode.NetDirect, NetPlatformRevenue = 2400m,
                Status = ReservationStatus.Pending, PaymentStatus = PaymentStatus.Unpaid
            };
            tenantContext.Add(sameTenantOtherReservation);
            await tenantContext.SaveChangesAsync(Token);
            tenantContext.AddRange(
                new ReservationPayment
                {
                    OrganizationId = tenantId, ReservationId = sameTenantOtherReservation.Id, Amount = 600m, Currency = "MAD",
                    PaidOn = payment.PaidOn, RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId,
                    Receiver = payment.Receiver, Method = payment.Method, IdempotencyKey = payment.IdempotencyKey
                },
                new ReservationRefund
                {
                    OrganizationId = tenantId, ReservationId = sameTenantOtherReservation.Id, Amount = 150m, Currency = "MAD",
                    RefundedOn = refund.RefundedOn, RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId,
                    Payer = refund.Payer, Method = refund.Method, Reason = "Synthetic reuse", IdempotencyKey = refund.IdempotencyKey
                });
            await tenantContext.SaveChangesAsync(Token);

            tenantContext.ChangeTracker.Clear();
            var otherOrganizationId = Guid.NewGuid();
            var otherReservationId = Guid.NewGuid();
            var otherManagerUserId = Guid.NewGuid();
            var otherOwnerId = Guid.NewGuid();
            await using var otherContext = fresh.CreateContext(otherOrganizationId);
            otherContext.AddRange(
                new Organization { Id = otherOrganizationId, Reference = "FRESH-MIGRATION-ORG-2", Name = "Fresh migration replay second organization", IsActive = true },
                new ApplicationUser { Id = otherManagerUserId, UserName = "fresh.manager2@hostgrid.test", NormalizedUserName = "FRESH.MANAGER2@HOSTGRID.TEST", Email = "fresh.manager2@hostgrid.test", NormalizedEmail = "FRESH.MANAGER2@HOSTGRID.TEST", IsActive = true, EmailConfirmed = true, PhoneNumberConfirmed = false, TwoFactorEnabled = false, LockoutEnabled = true, AccessFailedCount = 0 },
                new OrganizationMember { OrganizationId = otherOrganizationId, UserId = otherManagerUserId, Role = OrganizationRole.Manager, IsActive = true },
                new Owner { Id = otherOwnerId, OrganizationId = otherOrganizationId, UserId = otherManagerUserId, IsArchived = false, Reference = "FRESH-MIGRATION-OWNER-2", Name = "Fresh migration replay owner 2", IsActive = true });
            await otherContext.SaveChangesAsync(Token);
            var otherPropertyTypeId = await otherContext.Set<PropertyType>().Where(type => type.Code == "Studio").Select(type => type.Id).SingleAsync(Token);
            var otherProperty = new Property { OrganizationId = otherOrganizationId, OwnerId = otherOwnerId, TypeId = otherPropertyTypeId, Reference = "FRESH-MIGRATION-PROPERTY-2", Name = "Fresh migration replay property 2", Address = "Fresh avenue 2", City = "Fresh city", MaxGuests = 2, Bedrooms = 1, Bathrooms = 1, BaseNightlyRate = 850m, CheckInTime = new TimeOnly(15, 0), CheckOutTime = new TimeOnly(11, 0), Status = PropertyStatus.Active, OperationalStatus = OperationalStatus.Ready, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            otherContext.Add(otherProperty);
            await otherContext.SaveChangesAsync(Token);
            var otherGuest = new Guest { OrganizationId = otherOrganizationId, Name = "Fresh migration replay guest 2" };
            otherContext.Add(otherGuest);
            await otherContext.SaveChangesAsync(Token);
            var otherReservation = new Reservation { OrganizationId = otherOrganizationId, PropertyId = otherProperty.Id, GuestId = otherGuest.Id, Reference = "FRESH-MIGRATION-RESERVATION-2", Source = BookingSource.Direct, CheckInDate = new DateOnly(2032, 3, 1), CheckOutDate = new DateOnly(2032, 3, 3), Adults = 1, Children = 0, RevenueInputMode = RevenueInputMode.NetDirect, NetPlatformRevenue = 1000m, CommissionRateSnapshot = 20m, CommissionAmount = 200m, Status = ReservationStatus.Pending, PaymentStatus = PaymentStatus.Unpaid };
            otherContext.Add(otherReservation);
            await otherContext.SaveChangesAsync(Token);
            await otherContext.DisposeAsync();
            tenantContext.ChangeTracker.Clear();
            tenantContext.Add(new ReservationPayment { OrganizationId = tenantId, ReservationId = otherReservation.Id, Amount = 70m, Currency = "MAD", PaidOn = new DateOnly(2032, 2, 29), RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Receiver = SettlementParty.Guest, Method = PaymentMethod.Cash, Reference = "FRESH-MIGRATION-PAYMENT-FOREIGN", IdempotencyKey = "FRESH-MIGRATION-PAYMENT-KEY-FOREIGN" });
            await SaveExpectingSqlErrorAsync(tenantContext, 547);

            tenantContext.ChangeTracker.Clear();
            tenantContext.Add(new ReservationPayment
            {
                OrganizationId = tenantId, ReservationId = reservation.Id, Amount = 0m, Currency = "MAD", PaidOn = new DateOnly(2032, 2, 29),
                RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Receiver = SettlementParty.Guest, Method = PaymentMethod.Cash,
                Reference = "FRESH-MIGRATION-PAYMENT-INVALID", IdempotencyKey = "FRESH-MIGRATION-PAYMENT-KEY-INVALID"
            });
            await SaveExpectingSqlErrorAsync(tenantContext, 547);

            tenantContext.ChangeTracker.Clear();
            tenantContext.Add(new ReservationRefund
            {
                OrganizationId = tenantId, ReservationId = reservation.Id, PaymentId = payment.Id, Amount = 0m, Currency = "MAD",
                RefundedOn = new DateOnly(2032, 3, 2), RecordedAt = DateTime.UtcNow, RecordedBy = managerUserId, Payer = SettlementParty.Guest,
                Method = PaymentMethod.Card, Reason = "Fresh migration replay invalid amount", Reference = "FRESH-MIGRATION-REFUND-INVALID",
                IdempotencyKey = "FRESH-MIGRATION-REFUND-KEY-INVALID"
            });
            await SaveExpectingSqlErrorAsync(tenantContext, 547);
        }
        finally
        {
            await fresh.DisposeAsync();
        }
    }

    [Fact]
    public async Task FinancialMigrationsLegacyUpgrade()
    {
        var legacy = new SqlServerFixture(BaselineMigrationId);
        try
        {
            await legacy.InitializeAsync();
            await using var context = legacy.CreateContext(LegacyOrganizationId);
            await InsertLegacyFinancialFixturesAsync(context);

            var preUpgradeReservation1NetPlatformRevenue = await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation1Id)
                .Select(row => row.NetPlatformRevenue)
                .SingleAsync(Token);
            var preUpgradeReservation1CommissionRateSnapshot = (await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation1Id)
                .Select(row => row.CommissionRateSnapshot)
                .SingleAsync(Token))!.Value;
            var preUpgradeReservation1CommissionAmount = (await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation1Id)
                .Select(row => row.CommissionAmount)
                .SingleAsync(Token))!.Value;
            var preUpgradeReservation1Status = await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation1Id)
                .Select(row => row.Status)
                .SingleAsync(Token);
            var preUpgradeReservation1PaymentStatus = await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation1Id)
                .Select(row => row.PaymentStatus)
                .SingleAsync(Token);
            var preUpgradeReservation2NetPlatformRevenue = await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation2Id)
                .Select(row => row.NetPlatformRevenue)
                .SingleAsync(Token);
            var preUpgradeReservation2CommissionAmount = (await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation2Id)
                .Select(row => row.CommissionAmount)
                .SingleAsync(Token))!.Value;
            var preUpgradeReservation2CommissionRateSnapshot = (await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation2Id)
                .Select(row => row.CommissionRateSnapshot)
                .SingleAsync(Token))!.Value;
            var preUpgradeReservation2Status = await context.Set<Reservation>().AsNoTracking()
                .Where(row => row.Id == LegacyReservation2Id)
                .Select(row => row.Status)
                .SingleAsync(Token);
            var preUpgradePayment1Amount = await context.Set<ReservationPayment>().AsNoTracking()
                .Where(row => row.Id == LegacyPayment1Id)
                .Select(row => row.Amount)
                .SingleAsync(Token);
            var preUpgradePayment2Amount = await context.Set<ReservationPayment>().AsNoTracking()
                .Where(row => row.Id == LegacyPayment2Id)
                .Select(row => row.Amount)
                .SingleAsync(Token);
            var preUpgradeRefundAmount = await context.Set<ReservationRefund>().AsNoTracking()
                .Where(row => row.Id == LegacyRefundId)
                .Select(row => row.Amount)
                .SingleAsync(Token);
            var preUpgradeCancellationRetainedFee = await context.Set<ReservationCancellation>().AsNoTracking()
                .Where(row => row.Id == LegacyCancellationId)
                .Select(row => row.RetainedFee)
                .SingleAsync(Token);

            await context.Database.MigrateAsync(Token);

            var applied = (await context.Database.GetAppliedMigrationsAsync(Token)).ToArray();
            Assert.Equal(ExpectedAppliedMigrationCount, applied.Length);
            Assert.Equal(AppliedMigrations[0], applied[0]);
            Assert.Equal(BaselineMigrationId, applied[8]);
            Assert.Equal(LatestMigrationId, applied[AppliedMigrations.Length - 1]);

            var upgradedReservation1 = await context.Set<Reservation>().AsNoTracking().SingleAsync(row => row.Id == LegacyReservation1Id, Token);
            Assert.Equal(LegacyOrganizationId, upgradedReservation1.OrganizationId);
            Assert.Equal(LegacyPropertyId, upgradedReservation1.PropertyId);
            Assert.Equal(new DateOnly(2026, 3, 1), upgradedReservation1.CheckInDate);
            Assert.Equal(new DateOnly(2026, 3, 5), upgradedReservation1.CheckOutDate);
            Assert.Equal(preUpgradeReservation1NetPlatformRevenue, upgradedReservation1.NetPlatformRevenue);
            Assert.Equal(preUpgradeReservation1CommissionRateSnapshot, upgradedReservation1.CommissionRateSnapshot!.Value);
            Assert.Equal(preUpgradeReservation1CommissionAmount, upgradedReservation1.CommissionAmount!.Value);
            Assert.Equal(preUpgradeReservation1Status, upgradedReservation1.Status);
            Assert.Equal(preUpgradeReservation1PaymentStatus, upgradedReservation1.PaymentStatus);

            var upgradedReservation2 = await context.Set<Reservation>().AsNoTracking().SingleAsync(row => row.Id == LegacyReservation2Id, Token);
            Assert.Equal(LegacyOrganizationId, upgradedReservation2.OrganizationId);
            Assert.Equal(LegacyPropertyId, upgradedReservation2.PropertyId);
            Assert.Equal(preUpgradeReservation2NetPlatformRevenue, upgradedReservation2.NetPlatformRevenue);
            Assert.Equal(preUpgradeReservation2CommissionAmount, upgradedReservation2.CommissionAmount!.Value);
            Assert.Equal(preUpgradeReservation2CommissionRateSnapshot, upgradedReservation2.CommissionRateSnapshot!.Value);
            Assert.Equal(preUpgradeReservation2Status, upgradedReservation2.Status);
            Assert.Equal(new DateOnly(2026, 4, 3), upgradedReservation2.AvailabilityReleasedFrom!.Value);
            Assert.NotNull(upgradedReservation2.AvailabilityReleasedAt);
            Assert.Equal(LegacyManagerUserId, upgradedReservation2.AvailabilityReleasedBy);
            Assert.Equal("LEGACY AVAILABILITY RELEASE", upgradedReservation2.AvailabilityReleaseReason);

            var upgradedPayment1 = await context.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == LegacyPayment1Id, Token);
            Assert.Equal(preUpgradePayment1Amount, upgradedPayment1.Amount);
            Assert.Equal(new DateOnly(2026, 3, 1), upgradedPayment1.PaidOn);
            Assert.Equal(SettlementParty.Guest, upgradedPayment1.Receiver);
            Assert.Equal(PaymentMethod.Card, upgradedPayment1.Method);
            Assert.Equal(string.Empty, upgradedPayment1.Currency);
            Assert.Null(upgradedPayment1.IdempotencyKey);
            Assert.Null(upgradedPayment1.EvidenceFileId);
            Assert.False(upgradedPayment1.IsReversed);
            Assert.Equal(Guid.Empty, upgradedPayment1.RecordedBy);
            Assert.Equal(new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), upgradedPayment1.RecordedAt);

            var upgradedPayment2 = await context.Set<ReservationPayment>().AsNoTracking().SingleAsync(row => row.Id == LegacyPayment2Id, Token);
            Assert.Equal(preUpgradePayment2Amount, upgradedPayment2.Amount);
            Assert.Equal(new DateOnly(2026, 4, 1), upgradedPayment2.PaidOn);
            Assert.Equal(PaymentMethod.BankTransfer, upgradedPayment2.Method);

            var upgradedRefund = await context.Set<ReservationRefund>().AsNoTracking().SingleAsync(row => row.Id == LegacyRefundId, Token);
            Assert.Equal(preUpgradeRefundAmount, upgradedRefund.Amount);
            Assert.Equal(new DateOnly(2026, 4, 12), upgradedRefund.RefundedOn);
            Assert.Null(upgradedRefund.IdempotencyKey);
            Assert.Null(upgradedRefund.EvidenceFileId);
            Assert.False(upgradedRefund.IsReversed);
            Assert.Equal(PaymentMethod.Cash, upgradedRefund.Method);
            Assert.Equal(string.Empty, upgradedRefund.Currency);

            var upgradedCancellation = await context.Set<ReservationCancellation>().AsNoTracking().SingleAsync(row => row.Id == LegacyCancellationId, Token);
            Assert.Equal(preUpgradeCancellationRetainedFee, upgradedCancellation.RetainedFee);
            Assert.Equal(new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), upgradedCancellation.RecordedAt);
            Assert.Equal(Guid.Empty, upgradedCancellation.RecordedBy);
            Assert.Equal(CancellationInitiator.Guest, upgradedCancellation.Initiator);
            Assert.Null(upgradedCancellation.ActualPlatformFees);
            Assert.Null(upgradedCancellation.NetCancellationRevenue);
            Assert.Null(upgradedCancellation.CancellationCommission);
            Assert.Null(upgradedCancellation.OutstandingBalance);
            Assert.Null(upgradedCancellation.RefundPayable);
            Assert.Null(upgradedCancellation.AvailabilityReleasedFrom);

            var upgradedRevision = await context.Set<ReservationPriceRevision>().AsNoTracking().SingleAsync(row => row.Id == LegacyRevisionId, Token);
            Assert.Equal(12000m, upgradedRevision.NetAmount);
            Assert.Equal(RevenueInputMode.NetDirect, upgradedRevision.Mode);

            var upgradedNights = await context.Set<ReservationNight>().AsNoTracking()
                .Where(row => row.ReservationId == LegacyReservation1Id && row.OrganizationId == LegacyOrganizationId)
                .ToListAsync(Token);
            Assert.Equal(4, upgradedNights.Count);
            Assert.Equal(12000m, upgradedNights.Sum(row => row.NetAmount));
            Assert.Equal(2400m, upgradedNights.Sum(row => row.CommissionAmount));

            var upgradedClosure = await context.Set<MonthlyClosure>().AsNoTracking().SingleAsync(row => row.Id == LegacyClosureId, Token);
            Assert.Equal(ClosureStatus.Closed, upgradedClosure.Status);
            Assert.Equal(12000m, upgradedClosure.NetPlatformRevenue);
            Assert.Equal(2400m, upgradedClosure.CommissionAmount);
            Assert.Equal(9300m, upgradedClosure.OwnerProfit);

            var upgradedHistory = await context.Set<ReservationStatusHistory>().AsNoTracking()
                .Where(row => row.ReservationId == LegacyReservation1Id && row.OrganizationId == LegacyOrganizationId)
                .OrderBy(row => row.ChangedAt)
                .ToListAsync(Token);
            Assert.Equal(3, upgradedHistory.Count);
        }
        finally
        {
            await legacy.DisposeAsync();
        }
    }

    private static async Task<SqlException> SaveExpectingSqlErrorAsync(HostGridDbContext context, params int[] errorNumbers)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(Token));
        var sqlError = Assert.IsType<SqlException>(error.InnerException);
        Assert.Contains(sqlError.Number, errorNumbers);
        return sqlError;
    }

    private static async Task InsertLegacyFinancialFixturesAsync(HostGridDbContext context)
    {
        var propertyTypeId = await context.Set<PropertyType>().Where(type => type.Code == "Studio").Select(type => type.Id).SingleAsync(Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [identity].[ApplicationUser] ([Id], [IsActive], [UserName], [NormalizedUserName], [Email], [NormalizedEmail], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
            VALUES ({LegacyManagerUserId}, CAST(1 AS bit), N'legacy.manager@hostgrid.test', N'LEGACY.MANAGER@HOSTGRID.TEST', N'legacy.manager@hostgrid.test', N'LEGACY.MANAGER@HOSTGRID.TEST', CAST(1 AS bit), CAST(0 AS bit), CAST(0 AS bit), CAST(1 AS bit), CAST(0 AS int));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [identity].[ApplicationUser] ([Id], [IsActive], [UserName], [NormalizedUserName], [Email], [NormalizedEmail], [EmailConfirmed], [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnabled], [AccessFailedCount])
            VALUES ({LegacyOwnerUserId}, CAST(1 AS bit), N'legacy.owner@hostgrid.test', N'LEGACY.OWNER@HOSTGRID.TEST', N'legacy.owner@hostgrid.test', N'LEGACY.OWNER@HOSTGRID.TEST', CAST(1 AS bit), CAST(0 AS bit), CAST(0 AS bit), CAST(1 AS bit), CAST(0 AS int));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [organization].[Organization] ([Id], [Reference], [Name], [IsActive])
            VALUES ({LegacyOrganizationId}, N'LEGACY-ORGANIZATION', N'Legacy organization', CAST(1 AS bit));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [organization].[OrganizationMember] ([Id], [OrganizationId], [UserId], [Role], [IsActive])
            VALUES ({LegacyManagerMemberId}, {LegacyOrganizationId}, {LegacyManagerUserId}, CAST(0 AS smallint), CAST(1 AS bit));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [organization].[OrganizationMember] ([Id], [OrganizationId], [UserId], [Role], [IsActive])
            VALUES ({LegacyOwnerMemberId}, {LegacyOrganizationId}, {LegacyOwnerUserId}, CAST(1 AS smallint), CAST(1 AS bit));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [organization].[Owner] ([Id], [OrganizationId], [UserId], [Reference], [Name], [IsActive])
            VALUES ({LegacyOwnerId}, {LegacyOrganizationId}, {LegacyOwnerUserId}, N'LEGACY-OWNER', N'Legacy owner', CAST(1 AS bit));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [property].[Property] ([Id], [OrganizationId], [OwnerId], [TypeId], [Reference], [Name], [Address], [City], [MaxGuests], [Bedrooms], [Bathrooms], [BaseNightlyRate], [CheckInTime], [CheckOutTime], [Status], [OperationalStatus])
            VALUES ({LegacyPropertyId}, {LegacyOrganizationId}, {LegacyOwnerId}, {propertyTypeId}, N'LEGACY-PROPERTY', N'Legacy property', N'Legacy street 1', N'Legacy city', CAST(4 AS smallint), CAST(2 AS smallint), CAST(1 AS smallint), CAST(850 AS decimal(18,2)), CAST('15:00:00' AS time), CAST('11:00:00' AS time), CAST(0 AS smallint), CAST(0 AS smallint));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[Guest] ([Id], [OrganizationId], [Name])
            VALUES ({LegacyGuestId}, {LegacyOrganizationId}, N'Legacy guest');
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[Reservation] ([Id], [OrganizationId], [PropertyId], [GuestId], [Reference], [Source], [CheckInDate], [CheckOutDate], [Adults], [Children], [GrossAmount], [PlatformFees], [PlatformFeeRate], [RevenueInputMode], [NetPlatformRevenue], [CommissionRateSnapshot], [CommissionAmount], [Status], [PaymentStatus], [ActualCheckInAt], [ActualCheckOutAt], [Notes])
            VALUES ({LegacyReservation1Id}, {LegacyOrganizationId}, {LegacyPropertyId}, {LegacyGuestId}, N'LEGACY-RESERVATION-1', CAST(2 AS smallint), CAST('2026-03-01' AS date), CAST('2026-03-05' AS date), CAST(2 AS smallint), CAST(0 AS smallint), NULL, NULL, NULL, CAST(2 AS smallint), CAST(12000 AS decimal(18,2)), CAST(20 AS decimal(5,2)), CAST(2400 AS decimal(18,2)), CAST(3 AS smallint), CAST(1 AS smallint), CAST('2026-03-01T15:00:00' AS datetime2), CAST('2026-03-05T11:00:00' AS datetime2), NULL);
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[Reservation] ([Id], [OrganizationId], [PropertyId], [GuestId], [Reference], [Source], [CheckInDate], [CheckOutDate], [Adults], [Children], [GrossAmount], [PlatformFees], [PlatformFeeRate], [RevenueInputMode], [NetPlatformRevenue], [CommissionRateSnapshot], [CommissionAmount], [Status], [PaymentStatus], [ActualCheckInAt], [ActualCheckOutAt], [AvailabilityReleasedFrom], [AvailabilityReleasedAt], [AvailabilityReleasedBy], [AvailabilityReleaseReason], [Notes])
            VALUES ({LegacyReservation2Id}, {LegacyOrganizationId}, {LegacyPropertyId}, {LegacyGuestId}, N'LEGACY-RESERVATION-2', CAST(2 AS smallint), CAST('2026-04-01' AS date), CAST('2026-04-05' AS date), CAST(2 AS smallint), CAST(0 AS smallint), CAST(5000 AS decimal(18,2)), CAST(500 AS decimal(18,2)), NULL, CAST(0 AS smallint), CAST(4500 AS decimal(18,2)), CAST(20 AS decimal(5,2)), CAST(900 AS decimal(18,2)), CAST(5 AS smallint), CAST(3 AS smallint), NULL, NULL, CAST('2026-04-03' AS date), CAST('2026-04-12T09:30:00' AS datetime2), {LegacyManagerUserId}, N'LEGACY AVAILABILITY RELEASE', NULL);
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationPayment] ([Id], [OrganizationId], [ReservationId], [Amount], [PaidOn], [Receiver], [Method], [Reference])
            VALUES ({LegacyPayment1Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, CAST(6000 AS decimal(18,2)), CAST('2026-03-01' AS date), CAST(2 AS smallint), CAST(2 AS smallint), N'LEGACY-PAYMENT-1');
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationPayment] ([Id], [OrganizationId], [ReservationId], [Amount], [PaidOn], [Receiver], [Method], [Reference])
            VALUES ({LegacyPayment2Id}, {LegacyOrganizationId}, {LegacyReservation2Id}, CAST(2000 AS decimal(18,2)), CAST('2026-04-01' AS date), CAST(2 AS smallint), CAST(1 AS smallint), N'LEGACY-PAYMENT-2');
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationCancellation] ([Id], [OrganizationId], [ReservationId], [Reason], [CancelledAt], [RetainedFee])
            VALUES ({LegacyCancellationId}, {LegacyOrganizationId}, {LegacyReservation2Id}, N'LEGACY CANCELLATION', CAST('2026-04-12T09:30:00' AS datetime2), CAST(500 AS decimal(18,2)));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationRefund] ([Id], [OrganizationId], [ReservationId], [PaymentId], [Amount], [RefundedOn], [Payer], [Reference])
            VALUES ({LegacyRefundId}, {LegacyOrganizationId}, {LegacyReservation2Id}, {LegacyPayment2Id}, CAST(1500 AS decimal(18,2)), CAST('2026-04-12' AS date), CAST(2 AS smallint), N'LEGACY-REFUND-1');
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationPriceRevision] ([Id], [OrganizationId], [ReservationId], [Number], [CheckInDate], [CheckOutDate], [Mode], [GrossAmount], [PlatformFees], [NetAmount], [CreatedAt], [ActorId])
            VALUES ({LegacyRevisionId}, {LegacyOrganizationId}, {LegacyReservation1Id}, CAST(1 AS int), CAST('2026-03-01' AS date), CAST('2026-03-05' AS date), CAST(2 AS smallint), NULL, NULL, CAST(12000 AS decimal(18,2)), CAST('2026-02-20T10:05:00' AS datetime2), {LegacyManagerUserId});
            """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNightPrice] ([Id], [OrganizationId], [RevisionId], [Night], [Amount], [Source], [RuleId], [ManualOverride])
                VALUES ({LegacyNightPrice1Id}, {LegacyOrganizationId}, {LegacyRevisionId}, CAST('2026-03-01' AS date), CAST(3000 AS decimal(18,2)), N'Base', NULL, CAST(0 AS bit));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNightPrice] ([Id], [OrganizationId], [RevisionId], [Night], [Amount], [Source], [RuleId], [ManualOverride])
                VALUES ({LegacyNightPrice2Id}, {LegacyOrganizationId}, {LegacyRevisionId}, CAST('2026-03-02' AS date), CAST(3000 AS decimal(18,2)), N'Base', NULL, CAST(0 AS bit));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNightPrice] ([Id], [OrganizationId], [RevisionId], [Night], [Amount], [Source], [RuleId], [ManualOverride])
                VALUES ({LegacyNightPrice3Id}, {LegacyOrganizationId}, {LegacyRevisionId}, CAST('2026-03-03' AS date), CAST(3000 AS decimal(18,2)), N'Base', NULL, CAST(0 AS bit));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNightPrice] ([Id], [OrganizationId], [RevisionId], [Night], [Amount], [Source], [RuleId], [ManualOverride])
                VALUES ({LegacyNightPrice4Id}, {LegacyOrganizationId}, {LegacyRevisionId}, CAST('2026-03-04' AS date), CAST(3000 AS decimal(18,2)), N'Base', NULL, CAST(0 AS bit));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNight] ([Id], [OrganizationId], [ReservationId], [PropertyId], [NightDate], [NetAmount], [CommissionAmount], [CommissionRateSnapshot])
                VALUES ({LegacyReservationNight1Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, {LegacyPropertyId}, CAST('2026-03-01' AS date), CAST(3000 AS decimal(18,2)), CAST(600 AS decimal(18,2)), CAST(20 AS decimal(5,2)));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNight] ([Id], [OrganizationId], [ReservationId], [PropertyId], [NightDate], [NetAmount], [CommissionAmount], [CommissionRateSnapshot])
                VALUES ({LegacyReservationNight2Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, {LegacyPropertyId}, CAST('2026-03-02' AS date), CAST(3000 AS decimal(18,2)), CAST(600 AS decimal(18,2)), CAST(20 AS decimal(5,2)));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNight] ([Id], [OrganizationId], [ReservationId], [PropertyId], [NightDate], [NetAmount], [CommissionAmount], [CommissionRateSnapshot])
                VALUES ({LegacyReservationNight3Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, {LegacyPropertyId}, CAST('2026-03-03' AS date), CAST(3000 AS decimal(18,2)), CAST(600 AS decimal(18,2)), CAST(20 AS decimal(5,2)));
                """, Token);

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [booking].[ReservationNight] ([Id], [OrganizationId], [ReservationId], [PropertyId], [NightDate], [NetAmount], [CommissionAmount], [CommissionRateSnapshot])
                VALUES ({LegacyReservationNight4Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, {LegacyPropertyId}, CAST('2026-03-04' AS date), CAST(3000 AS decimal(18,2)), CAST(600 AS decimal(18,2)), CAST(20 AS decimal(5,2)));
                """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [finance].[MonthlyClosure] ([Id], [OrganizationId], [PropertyId], [OwnerId], [Year], [Month], [GrossAmount], [PlatformFees], [NetPlatformRevenue], [CommissionAmount], [OwnerExpenses], [OwnerProfit], [Advances], [OwnerDirectPayments], [OpeningSettlementBalance], [PayoutDueAtClosing], [Status], [ClosedAt], [ClosedById])
            VALUES ({LegacyClosureId}, {LegacyOrganizationId}, {LegacyPropertyId}, {LegacyOwnerId}, CAST(2026 AS smallint), CAST(3 AS smallint), NULL, NULL, CAST(12000 AS decimal(18,2)), CAST(2400 AS decimal(18,2)), CAST(300 AS decimal(18,2)), CAST(9300 AS decimal(18,2)), CAST(0 AS decimal(18,2)), CAST(0 AS decimal(18,2)), CAST(0 AS decimal(18,2)), CAST(9300 AS decimal(18,2)), CAST(1 AS smallint), CAST('2026-04-01T08:00:00' AS datetime2), {LegacyManagerUserId});
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationStatusHistory] ([Id], [OrganizationId], [ReservationId], [OldStatus], [NewStatus], [ActorId], [ChangedAt])
            VALUES ({LegacyHistory1Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, CAST(0 AS smallint), CAST(1 AS smallint), {LegacyManagerUserId}, CAST('2026-02-20T10:00:00' AS datetime2));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationStatusHistory] ([Id], [OrganizationId], [ReservationId], [OldStatus], [NewStatus], [ActorId], [ChangedAt])
            VALUES ({LegacyHistory2Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, CAST(1 AS smallint), CAST(2 AS smallint), {LegacyManagerUserId}, CAST('2026-03-01T15:00:00' AS datetime2));
            """, Token);

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [booking].[ReservationStatusHistory] ([Id], [OrganizationId], [ReservationId], [OldStatus], [NewStatus], [ActorId], [ChangedAt])
            VALUES ({LegacyHistory3Id}, {LegacyOrganizationId}, {LegacyReservation1Id}, CAST(2 AS smallint), CAST(3 AS smallint), {LegacyManagerUserId}, CAST('2026-03-05T10:00:00' AS datetime2));
            """, Token);
    }
}
