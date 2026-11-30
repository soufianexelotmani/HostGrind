using HostGrid.Api.Data;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Entities.Identity;
using HostGrid.Api.Entities.Organization;
using HostGrid.Api.Entities.Property;
using HostGrid.Api.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Persistence.Tests;

public sealed class FinancialOperationPersistenceTests(SqlServerFixture sql) : IClassFixture<SqlServerFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly DateTime CreatedAt = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime CompletedAt = CreatedAt.AddMinutes(1);
    private static readonly DateOnly Day = DateOnly.FromDateTime(CreatedAt);
    private static readonly byte[] Fingerprint = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
    private static readonly CancellationOperationBasis Basis = new(Day, Day.AddDays(3), Day);
    private const string ActiveIndex = "UX_FinancialOperation_PreparedReservation";
    private const string IdentityIndex = "UX_FinancialOperation_ClientIdentity";
    private const string Reason = "Raison synthétique — سبب تجريبي";

    [Fact]
    public async Task FinancialOperationTypedIntentsAndReceiptsRoundTrip()
    {
        var tenant = await SeedAsync();
        await using var db = sql.CreateContext(tenant.Id);
        var evidenceId = Guid.NewGuid();
        var cases = new (FinancialOperationKind Kind, FinancialOperationIntent Intent, FinancialOperationResult Result, string Code)[]
        {
            (FinancialOperationKind.RecordPayment, new PaymentOperationIntent(1234567890123456.78m, "MAD", Day,
                PaymentMethod.Cash, SettlementParty.Guest, "", Reason, evidenceId, null),
                new PaymentOperationResult(tenant.Payment), "payment_recorded"),
            (FinancialOperationKind.RecordRefund, new RefundOperationIntent(12.34m, "MAD", Day, PaymentMethod.Cash,
                SettlementParty.Guest, Reason, null, null, tenant.Payment), new RefundOperationResult(tenant.Refund), "refund_recorded"),
            (FinancialOperationKind.CancelReservation, new CancellationOperationIntent(new byte[8], (CancellationInitiator)0,
                Reason, 0m, null, true, null, ["warning"]), new CancellationOperationResult(tenant.Cancellation), "reservation_cancelled"),
            (FinancialOperationKind.CorrectPayment, new CorrectionOperationIntent(tenant.Payment,
                new CorrectionReplacement(13.45m, "MAD", Day, PaymentMethod.Cash, SettlementParty.Guest, null, null, null), Reason),
                new CorrectionOperationResult(tenant.Payment, tenant.Replacement), "payment_corrected"),
            (FinancialOperationKind.ReversePayment, new ReversalOperationIntent(tenant.Payment, Reason),
                new ReversalOperationResult(tenant.Payment), "payment_reversed")
        };

        foreach (var item in cases)
        {
            var operation = Prepare(tenant, kind: item.Kind, intent: item.Intent);
            await InsertAsync(db, operation);
            db.ChangeTracker.Clear();
            var stored = await db.Set<FinancialOperation>().SingleAsync(row => row.Id == operation.Id, Token);
            Assert.Equal(FinancialOperationState.Prepared, stored.State);
            Assert.Equal(operation.PreparedIntent, FinancialOperationIntentCodec.Serialize(stored.Kind, stored.ReadIntent()));
            Assert.Equal(Fingerprint, stored.Fingerprint);
            Assert.Equal(1, stored.FingerprintVersion);
            Assert.Equal(CreatedAt, stored.CreatedAt);
            Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
            Assert.True(stored.CreationOrder > 0);
            Assert.Null(stored.CompletedAt);
            if (item.Intent is PaymentOperationIntent)
            {
                var recovered = Assert.IsType<PaymentOperationIntent>(stored.ReadIntent());
                Assert.Equal(1234567890123456.78m, recovered.Amount);
                Assert.Equal(Reason, recovered.Notes);
                Assert.Equal("", recovered.Reference);
                Assert.Equal(evidenceId, recovered.EvidenceFileId);
            }
            if (item.Intent is CancellationOperationIntent cancellation)
            {
                var recovered = Assert.IsType<CancellationOperationIntent>(stored.ReadIntent());
                Assert.Equal(0m, recovered.RetainedFee);
                Assert.Null(recovered.ActualPlatformFees);
                Assert.Equal(Basis, CancellationOperationBasis.Decode(stored.CancellationBasis));
                var knownZero = cancellation with { ActualPlatformFees = 0m };
                var payload = FinancialOperationIntentCodec.Serialize(stored.Kind, knownZero);
                Assert.Equal(0m, Assert.IsType<CancellationOperationIntent>(
                    FinancialOperationIntentCodec.Deserialize(stored.Kind, payload)).ActualPlatformFees);
            }

            stored.Succeed(tenant.Manager, CompletedAt, item.Result);
            await db.SaveChangesAsync(Token);
            db.ChangeTracker.Clear();
            var terminal = await db.Set<FinancialOperation>().SingleAsync(row => row.Id == stored.Id, Token);
            Assert.Equal(FinancialOperationState.Succeeded, terminal.State);
            Assert.Equal(item.Code, terminal.ResultCode);
            Assert.Null(terminal.PreparedIntent);
            Assert.Equal(operation.ClientRequestId, terminal.ClientRequestId);
            Assert.Equal(Fingerprint, terminal.Fingerprint);
            Assert.Equal(tenant.Manager, terminal.ResolvedBy);
            Assert.Equal(CompletedAt, terminal.CompletedAt);
            Assert.Equal(DateTimeKind.Utc, terminal.CompletedAt!.Value.Kind);
            Assert.False(operation.RowVersion.SequenceEqual(terminal.RowVersion));
            if (item.Result is PaymentOperationResult payment)
                Assert.Equal(payment.PaymentId, terminal.ResultPaymentId);
            if (item.Result is RefundOperationResult refund)
                Assert.Equal(refund.RefundId, terminal.ResultRefundId);
            if (item.Result is CancellationOperationResult cancellationResult)
                Assert.Equal(cancellationResult.CancellationId, terminal.ResultCancellationId);
            if (item.Result is CorrectionOperationResult correction)
            {
                Assert.Equal(correction.OriginalPaymentId, terminal.OriginalPaymentId);
                Assert.Equal(correction.ReplacementPaymentId, terminal.ResultPaymentId);
            }
            if (item.Result is ReversalOperationResult reversal)
            {
                Assert.Equal(reversal.OriginalPaymentId, terminal.OriginalPaymentId);
                Assert.Null(terminal.ResultPaymentId);
            }
            Assert.Throws<InvalidOperationException>(() => terminal.MarkAbandoned(tenant.Manager, CompletedAt));
            await ExpectSqlAsync(() => InsertAsync(db, Prepare(tenant, client: terminal.ClientRequestId)), IdentityIndex, 2601);
            db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task FinancialOperationTerminalTransitionsReleaseSlotAndRejectStaleWrites()
    {
        var tenant = await SeedAsync();
        await using var db = sql.CreateContext(tenant.Id);
        await using var staleDb = sql.CreateContext(tenant.Id);
        var operation = Prepare(tenant);
        await InsertAsync(db, operation);
        var stale = await staleDb.Set<FinancialOperation>().SingleAsync(Token);
        Assert.Throws<InvalidOperationException>(() => operation.Succeed(tenant.OtherManager, CompletedAt,
            new PaymentOperationResult(tenant.Payment)));
        operation.Reject(tenant.Manager, CompletedAt, "financial_period_closed");
        await db.SaveChangesAsync(Token);
        stale.MarkAbandoned(tenant.OtherManager, CompletedAt);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleDb.SaveChangesAsync(Token));
        Assert.False(stale.RowVersion.SequenceEqual(operation.RowVersion));

        var abandoned = Prepare(tenant);
        await InsertAsync(db, abandoned);
        abandoned.MarkAbandoned(tenant.OtherManager, CompletedAt);
        await db.SaveChangesAsync(Token);
        Assert.Throws<InvalidOperationException>(() => abandoned.Reject(tenant.Manager, CompletedAt, "invalid"));
        Assert.Throws<InvalidOperationException>(() => abandoned.ReadIntent());
        foreach (var terminal in new[] { operation, abandoned })
        {
            await ExpectSqlAsync(() => InsertAsync(db, Prepare(tenant, client: terminal.ClientRequestId)), IdentityIndex, 2601);
            db.ChangeTracker.Clear();
        }
        await InsertAsync(db, Prepare(tenant));
        var stored = await db.Set<FinancialOperation>().AsNoTracking().Where(row => row.CompletedAt != null)
            .ToDictionaryAsync(row => row.State, Token);
        var rejected = stored[FinancialOperationState.DefinitivelyRejected];
        Assert.Equal("financial_period_closed", rejected.ResultCode);
        Assert.Equal(operation.ClientRequestId, rejected.ClientRequestId);
        Assert.Equal(tenant.Manager, rejected.ResolvedBy);
        var resolved = stored[FinancialOperationState.AbandonedBeforeExecution];
        Assert.Equal("financial_operation_abandoned", resolved.ResultCode);
        Assert.Equal(abandoned.ClientRequestId, resolved.ClientRequestId);
        Assert.Equal(tenant.OtherManager, resolved.ResolvedBy);
        Assert.All(stored.Values, row =>
        {
            Assert.Null(row.PreparedIntent);
            Assert.Null(row.ResultPaymentId);
            Assert.Equal(Fingerprint, row.Fingerprint);
        });
    }

    [Fact]
    public async Task FinancialOperationSqlEnforcesIdentityAndStateShapes()
    {
        var tenant = await SeedAsync();
        await using var db = sql.CreateContext(tenant.Id);
        var prepared = Prepare(tenant);
        await InsertAsync(db, prepared);

        await RejectColumnChange(Guid.Empty, nameof(FinancialOperation.ClientRequestId), "Identity");
        await RejectColumnChange((short)0, nameof(FinancialOperation.FingerprintVersion), "Identity");
        await RejectColumnChange((FinancialOperationKind)99, nameof(FinancialOperation.Kind), "KindState");
        var invalidState = await db.Set<FinancialOperation>().SingleAsync(Token);
        invalidState.Reject(tenant.Manager, CompletedAt, "financial_period_closed");
        db.Entry(invalidState).Property(row => row.State).CurrentValue = (FinancialOperationState)99;
        await ExpectSqlAsync(() => db.SaveChangesAsync(Token), "CK_FinancialOperation_KindState", 547);
        db.ChangeTracker.Clear();
        await RejectColumnChange(null, nameof(FinancialOperation.PreparedIntent), "StateShape");
        await RejectColumnChange("malformed", nameof(FinancialOperation.PreparedIntent), "StateShape");
        await RejectColumnChange("{\"oversized\":\"" + new string('x', 8192) + "\"}", nameof(FinancialOperation.PreparedIntent), "StateShape");
        await RejectColumnChange(tenant.Payment, nameof(FinancialOperation.ResultPaymentId), "ResultShape");

        var row = await db.Set<FinancialOperation>().SingleAsync(Token);
        row.Succeed(tenant.Manager, CompletedAt, new PaymentOperationResult(tenant.Payment));
        await db.SaveChangesAsync(Token);
        await RejectColumnChange(null, nameof(FinancialOperation.ResultPaymentId), "ResultShape");
        await RejectColumnChange(tenant.Refund, nameof(FinancialOperation.ResultRefundId), "ResultShape");
        await RejectColumnChange(null, nameof(FinancialOperation.CompletedAt), "StateShape");
        await RejectColumnChange(null, nameof(FinancialOperation.ResolvedBy), "StateShape");
        await RejectColumnChange("{}", nameof(FinancialOperation.PreparedIntent), "StateShape");
        var correction = Prepare(tenant, kind: FinancialOperationKind.CorrectPayment,
            intent: new CorrectionOperationIntent(tenant.Payment, ReplacementIntent(), Reason));
        correction.Succeed(tenant.Manager, CompletedAt, new CorrectionOperationResult(tenant.Payment, tenant.Replacement));
        db.Add(correction);
        db.Entry(correction).Property(item => item.ResultPaymentId).CurrentValue = null;
        await ExpectSqlAsync(() => db.SaveChangesAsync(Token), "CK_FinancialOperation_ResultShape", 547);

        async Task RejectColumnChange(object? value, string property, string constraint)
        {
            var current = await db.Set<FinancialOperation>().SingleAsync(Token);
            db.Entry(current).Property(property).CurrentValue = value;
            await ExpectSqlAsync(() => db.SaveChangesAsync(Token), "CK_FinancialOperation_" + constraint, 547);
            db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task FinancialOperationActiveSlotIsReservationWideAndTenantFiltered()
    {
        var tenant = await SeedAsync();
        var other = await SeedAsync();
        await using var db = sql.CreateContext(tenant.Id);
        await using var otherDb = sql.CreateContext(other.Id);
        var first = Prepare(tenant);
        await InsertAsync(db, first);
        var otherKind = Prepare(tenant, actor: tenant.OtherManager, kind: FinancialOperationKind.RecordRefund,
            intent: new RefundOperationIntent(10m, "MAD", Day, PaymentMethod.Cash, SettlementParty.Guest, Reason, null, null, null));
        await ExpectSqlAsync(() => InsertAsync(db, otherKind), ActiveIndex, 2601);
        db.ChangeTracker.Clear();

        await InsertAsync(db, Prepare(tenant, reservation: tenant.OtherReservation, client: first.ClientRequestId));
        await InsertAsync(otherDb, Prepare(other, client: first.ClientRequestId));
        Assert.Equal(2, await db.Set<FinancialOperation>().CountAsync(Token));
        Assert.All(await db.Set<FinancialOperation>().AsNoTracking().ToListAsync(Token), row => Assert.Equal(tenant.Id, row.OrganizationId));
        Assert.Equal(other.Id, (await otherDb.Set<FinancialOperation>().SingleAsync(Token)).OrganizationId);
        await using var unscoped = sql.CreateContext();
        Assert.Empty(await unscoped.Set<FinancialOperation>().ToListAsync(Token));
    }

    [Fact]
    public async Task FinancialOperationConcurrentInsertsCommitExactlyOnePreparedRow()
    {
        var tenant = await SeedAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = 0;
        var results = await Task.WhenAll(InsertContenderAsync(), InsertContenderAsync());
        Assert.Single(results, result => result is null);
        var loser = Assert.Single(results.OfType<SqlException>());
        Assert.Equal(2601, loser.Number);
        Assert.Contains(ActiveIndex, loser.Message);
        await using var fresh = sql.CreateContext(tenant.Id);
        Assert.Equal(FinancialOperationState.Prepared, (await fresh.Set<FinancialOperation>().SingleAsync(Token)).State);

        async Task<SqlException?> InsertContenderAsync()
        {
            await using var db = sql.CreateContext(tenant.Id);
            await db.Database.OpenConnectionAsync(Token);
            if (Interlocked.Increment(ref ready) == 2)
                gate.SetResult();
            await gate.Task.WaitAsync(TimeSpan.FromSeconds(30), Token);
            try
            {
                await InsertAsync(db, Prepare(tenant));
                return null;
            }
            catch (DbUpdateException error) when (error.InnerException is SqlException sqlError)
            {
                return sqlError;
            }
        }
    }

    [Fact]
    public async Task FinancialOperationSqlRejectsForeignResultsAndPrincipalDeletion()
    {
        var tenant = await SeedAsync();
        var other = await SeedAsync();
        await using var db = sql.CreateContext(tenant.Id);
        await ExpectSqlAsync(() => InsertAsync(db, Prepare(tenant, reservation: other.Reservation)),
            "FK_FinancialOperation_Reservation_OrganizationId_ReservationId", 547);
        db.ChangeTracker.Clear();
        await RejectResult(FinancialOperationKind.RecordPayment, DefaultIntent(), new PaymentOperationResult(other.Payment), "ResultPaymentId");
        await RejectResult(FinancialOperationKind.RecordPayment, DefaultIntent(), new PaymentOperationResult(tenant.OtherPayment), "ResultPaymentId");
        var refundIntent = new RefundOperationIntent(20m, "MAD", Day, PaymentMethod.Cash, SettlementParty.Guest,
            Reason, null, null, null);
        await RejectResult(FinancialOperationKind.RecordRefund, refundIntent, new RefundOperationResult(other.Refund), "ResultRefundId");
        await RejectResult(FinancialOperationKind.RecordRefund, refundIntent, new RefundOperationResult(tenant.Refund),
            "ResultRefundId", tenant.OtherReservation);
        var cancellationIntent = new CancellationOperationIntent(new byte[8], CancellationInitiator.Guest, Reason,
            0m, null, false, null, []);
        await RejectResult(FinancialOperationKind.CancelReservation, cancellationIntent,
            new CancellationOperationResult(other.Cancellation), "ResultCancellationId");
        await RejectResult(FinancialOperationKind.CancelReservation, cancellationIntent,
            new CancellationOperationResult(tenant.Cancellation), "ResultCancellationId", tenant.OtherReservation);
        await RejectResult(FinancialOperationKind.CorrectPayment,
            new CorrectionOperationIntent(tenant.OtherPayment, ReplacementIntent(), Reason),
            new CorrectionOperationResult(tenant.OtherPayment, tenant.Replacement), "OriginalPaymentId");
        await RejectResult(FinancialOperationKind.CorrectPayment,
            new CorrectionOperationIntent(tenant.Payment, ReplacementIntent(), Reason),
            new CorrectionOperationResult(tenant.Payment, tenant.OtherPayment), "ResultPaymentId");

        var retained = Prepare(tenant);
        await InsertAsync(db, retained);
        retained.Succeed(tenant.Manager, CompletedAt, new PaymentOperationResult(tenant.Payment));
        await db.SaveChangesAsync(Token);
        db.ChangeTracker.Clear();
        var payment = await db.Set<ReservationPayment>().SingleAsync(row => row.Id == tenant.Payment, Token);
        db.Remove(payment);
        await ExpectSqlAsync(() => db.SaveChangesAsync(Token), "FK_FinancialOperation_ReservationPayment", 547);
        db.ChangeTracker.Clear();
        Assert.Equal(retained.Id, (await db.Set<FinancialOperation>().SingleAsync(Token)).Id);

        async Task RejectResult(FinancialOperationKind kind, FinancialOperationIntent intent, FinancialOperationResult result,
            string column, Guid? reservation = null)
        {
            var operation = Prepare(tenant, reservation: reservation, kind: kind, intent: intent);
            operation.Succeed(tenant.Manager, CompletedAt, result);
            await ExpectSqlAsync(() => InsertAsync(db, operation), column, 547);
            db.ChangeTracker.Clear();
        }
    }

    [Fact]
    public async Task FinancialOperationParticipatesInCallerTransaction()
    {
        var tenant = await SeedAsync();
        Guid committed;
        await using (var db = sql.CreateContext(tenant.Id))
        {
            await using (var transaction = await db.Database.BeginTransactionAsync(Token))
            {
                var operation = Prepare(tenant);
                await InsertAsync(db, operation);
                var payment = await db.Set<ReservationPayment>().SingleAsync(row => row.Id == tenant.Payment, Token);
                payment.Notes = Reason;
                operation.Succeed(tenant.Manager, CompletedAt, new PaymentOperationResult(payment.Id));
                await db.SaveChangesAsync(Token);
                await transaction.RollbackAsync(Token);
            }
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<FinancialOperation>().AsNoTracking().ToListAsync(Token));
            var unchanged = await db.Set<ReservationPayment>().SingleAsync(row => row.Id == tenant.Payment, Token);
            Assert.Null(unchanged.Notes);

            await using var commit = await db.Database.BeginTransactionAsync(Token);
            var second = Prepare(tenant);
            await InsertAsync(db, second);
            unchanged.Notes = Reason;
            second.Succeed(tenant.Manager, CompletedAt, new PaymentOperationResult(unchanged.Id));
            await db.SaveChangesAsync(Token);
            await commit.CommitAsync(Token);
            committed = second.Id;
        }
        await using var fresh = sql.CreateContext(tenant.Id);
        var receipt = await fresh.Set<FinancialOperation>().SingleAsync(Token);
        Assert.Equal(committed, receipt.Id);
        Assert.Equal(tenant.Payment, receipt.ResultPaymentId);
        Assert.Equal(Reason, (await fresh.Set<ReservationPayment>().SingleAsync(row => row.Id == tenant.Payment, Token)).Notes);
    }

    private static FinancialOperation Prepare(Tenant tenant, Guid? reservation = null, Guid? client = null, Guid? actor = null,
        FinancialOperationKind kind = FinancialOperationKind.RecordPayment, FinancialOperationIntent? intent = null)
        => FinancialOperation.Prepare(Guid.NewGuid(), tenant.Id, reservation ?? tenant.Reservation, client ?? Guid.NewGuid(),
            actor ?? tenant.Manager, kind, Fingerprint, 1, intent ?? DefaultIntent(), CreatedAt,
            kind == FinancialOperationKind.CancelReservation ? Basis : null);

    private static PaymentOperationIntent DefaultIntent() =>
        new(20m, "MAD", Day, PaymentMethod.Cash, SettlementParty.Guest, null, null, null, null);

    private static CorrectionReplacement ReplacementIntent() =>
        new(20m, "MAD", Day, PaymentMethod.Cash, SettlementParty.Guest, null, null, null);

    private static async Task InsertAsync(HostGridDbContext db, FinancialOperation operation)
    {
        db.Add(operation);
        await db.SaveChangesAsync(Token);
    }

    private static async Task ExpectSqlAsync(Func<Task> execute, string constraint, int number)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(execute);
        var sqlError = Assert.IsType<SqlException>(error.InnerException);
        Assert.Equal(number, sqlError.Number);
        Assert.Contains(constraint, sqlError.Message);
    }

    private async Task<Tenant> SeedAsync()
    {
        var tenant = new Tenant(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using var db = sql.CreateContext(tenant.Id);
        var owner = Guid.NewGuid();
        var property = Guid.NewGuid();
        var guest = Guid.NewGuid();
        var type = await db.Set<PropertyType>().Where(row => row.Code == "Studio").Select(row => row.Id).SingleAsync(Token);
        db.Add(new Organization { Id = tenant.Id, Reference = $"TEST-{tenant.Id:N}"[..24], Name = "Registry test tenant", IsActive = true });
        foreach (var actor in new[] { tenant.Manager, tenant.OtherManager })
        {
            db.Add(new ApplicationUser { Id = actor, IsActive = true, EmailConfirmed = true });
            db.Add(new OrganizationMember { OrganizationId = tenant.Id, UserId = actor, Role = OrganizationRole.Manager, IsActive = true });
        }
        db.AddRange(
            new Owner { Id = owner, OrganizationId = tenant.Id, UserId = tenant.Manager, Reference = "OWNER", Name = "Synthetic owner", IsActive = true },
            new Property { Id = property, OrganizationId = tenant.Id, OwnerId = owner, TypeId = type, Reference = "PROPERTY",
                Name = "Synthetic property", Address = "Example street", City = "Example city", MaxGuests = 2, Bedrooms = 1, Bathrooms = 1,
                BaseNightlyRate = 100m, CheckInTime = new TimeOnly(15, 0), CheckOutTime = new TimeOnly(11, 0),
                Status = PropertyStatus.Active, OperationalStatus = OperationalStatus.Ready,
                CreatedAt = CreatedAt, UpdatedAt = CreatedAt },
            new Guest { Id = guest, OrganizationId = tenant.Id, Name = "Synthetic guest" });
        db.AddRange(Reservation(tenant.Reservation, "RES-1"), Reservation(tenant.OtherReservation, "RES-2"));
        db.AddRange(Payment(tenant.Payment, tenant.Reservation), Payment(tenant.Replacement, tenant.Reservation),
            Payment(tenant.OtherPayment, tenant.OtherReservation));
        db.AddRange(
            new ReservationRefund { Id = tenant.Refund, OrganizationId = tenant.Id, ReservationId = tenant.Reservation,
                Amount = 10m, RefundedOn = Day, RecordedBy = tenant.Manager, Reason = Reason },
            new ReservationCancellation { Id = tenant.Cancellation, OrganizationId = tenant.Id, ReservationId = tenant.Reservation,
                RecordedBy = tenant.Manager, Reason = Reason });
        await db.SaveChangesAsync(Token);
        return tenant;

        Reservation Reservation(Guid id, string reference) => new()
        {
            Id = id, OrganizationId = tenant.Id, PropertyId = property, GuestId = guest, Reference = reference,
            Source = BookingSource.Direct, CheckInDate = Day, CheckOutDate = Day.AddDays(3), Adults = 1,
            RevenueInputMode = RevenueInputMode.NetDirect, NetPlatformRevenue = 100m
        };

        ReservationPayment Payment(Guid id, Guid reservation) => new()
        {
            Id = id, OrganizationId = tenant.Id, ReservationId = reservation, Amount = 20m, PaidOn = Day, RecordedBy = tenant.Manager
        };
    }

    private sealed record Tenant(Guid Id, Guid Manager, Guid OtherManager, Guid Reservation, Guid OtherReservation,
        Guid Payment, Guid Replacement, Guid OtherPayment, Guid Refund, Guid Cancellation);
}
