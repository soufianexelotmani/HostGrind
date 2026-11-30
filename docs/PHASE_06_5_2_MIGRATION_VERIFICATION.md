# Checkpoint 6.5.2-D — Database Migration Replay and Legacy Upgrade Verification

## Starting baseline

Checkpoint 6.5.2-C.4 ended from the approved Checkpoint 6.4 baseline `474cac38fa819dd7fbd2c71fc7ba4693933e4022` with thirteen migrations applied. The financial sequence (migrations 10 through 13) was implemented but the full database migration verification was still open when Checkpoint 6.5.2-D started.

## Implemented verification

### Fresh migration replay — `FinancialMigrationsFreshReplay`

Added `tests/HostGrid.Persistence.Tests/MigrationReplayTests.cs` with a fresh disposable SQL Server catalog (`HostGrid_Phase2_Test_<guid>` via the existing `SqlServerFixture`) and no `EnsureCreated`.

- Applied migrations: exactly **13**, in identifier order, ending at `20261128131537_FinancialIdempotencyIndex`.
- No pending migrations.
- All module schemas present (`booking`, `communication`, `document`, `expense`, `finance`, `identity`, `operation`, `organization`, `property`, `reporting`, `system`).
- Financial tables and columns verified against the live catalog: `Reservation`, `ReservationPayment`, `ReservationCancellation`, `ReservationRefund`, `ReservationNight`, `ReservationPriceRevision`, `ReservationNightPrice`, `MonthlyClosure`, `ReservationStatusHistory`, `StoredFile`.
- Financial column shape verified: payment currency/evidence/reversal/notes/recorded metadata/idempotency/replacement columns, refund currency/method/reason/evidence/idempotency/reversal metadata, cancellation platform fees/initiator/net revenue/outstanding balance/refund payable metadata.
- Foreign keys, check constraints, filtered unique idempotency indexes and closure triggers verified by catalog query.
- Representative financial operations against the fresh database: idempotent duplicate payment rejected (SQL 2601/2627), cross-tenant payment rejected by FK (SQL 547), invalid payment amount rejected (SQL 547), invalid refund amount rejected (SQL 547).

### Legacy upgrade — `FinancialMigrationsLegacyUpgrade`

Second disposable catalog migrated only to the approved nine-migration baseline `20261127175516_ReservationLifecycleHistory`.

- Legacy records inserted with raw SQL against baseline-only columns (organizations, members, owners, property, guest, reservations, payments, cancellation, refund, price revision, night prices, nights, monthly closure, status history).
- Pre-upgrade authoritative values captured through projected reads before the upgrade.
- The four remaining financial migrations were then applied with the standard `MigrateAsync`.
- Upgrade result verified: thirteen applied migrations, baseline at history position 9, latest at the end; original identifiers, ownership, contractual amounts, effective payments, refunds/cancellations, commission snapshots, nightly prices/allocations, closed financial history and availability/lifecycle history preserved.
- Legacy nullable idempotency keys stayed null and new metadata (currency, method, recorded metadata, reversal linkage) initialized per the approved migration defaults.

### Tenant-scoped financial relationships

Cross-tenant financial writes against a provisioned second organization were rejected by the composite foreign keys with SQL 547, confirming the tenant-scoped relationship enforcement on the upgraded catalog.

## Migration identifiers

| Position | Migration ID |
|---|---|
| 1 | `20261125223356_InitialHostGrid` |
| 2 | `20261125225143_AuthenticationSecurity` |
| 3 | `20261125234521_PropertyPortfolio` |
| 4 | `20261126165727_ManagementContractArchive` |
| 5 | `20261126200005_PropertyInventoryNotes` |
| 6 | `20261127133709_BookingAvailabilityFoundation` |
| 7 | `20261127142833_GuestReservationManagement` |
| 8 | `20261127161858_CalendarBlockLifecycle` |
| 9 | `20261127175516_ReservationLifecycleHistory` |
| 10 | `20261127225126_ReservationFinancialManagement` |
| 11 | `20261128023816_ReservationCancellationReleaseConstraint` |
| 12 | `20261128122046_FinancialIdempotencyKey` |
| 13 | `20261128131537_FinancialIdempotencyIndex` |

Baseline for the legacy upgrade: `20261127175516_ReservationLifecycleHistory`. Latest: `20261128131537_FinancialIdempotencyIndex`.

## Final checkpoint report (Checkpoint 6.5.2-D)

1. Exact migration identifiers: the thirteen identifiers listed above.
2. Fresh replay result: `FinancialMigrationsFreshReplay` passed — 13 applied migrations, no pending, schemas/tables/columns/FKs/checks/indexes/triggers verified, representative financial operations succeeded and rejected as expected.
3. Legacy upgrade result: `FinancialMigrationsLegacyUpgrade` passed — baseline `20261127175516_ReservationLifecycleHistory` upgraded to `20261128131537_FinancialIdempotencyIndex` with all original values preserved.
4. Before/after preservation: contractual amounts, commission values, payment amounts, refund amounts, retained fees, nightly allocations and closed-period history kept their pre-upgrade values.
5. Constraint/index verification: trusted foreign keys, check constraints, filtered unique idempotency indexes and cancellation availability release constraints verified on upgraded and fresh catalogs.
6. Exact new/strengthened test names: `FinancialMigrationsFreshReplay` and `FinancialMigrationsLegacyUpgrade` added in `tests/HostGrid.Persistence.Tests/MigrationReplayTests.cs`. No previously existing test was strengthened in this checkpoint.
7. Migration defects/corrections: test-side corrections only (schema-qualified `MonthlyClosure`, removed explicit `RowVersion` raw inserts, `OBJECT_SCHEMA_NAME` trigger query, availability release status value, refund method default assertion, tenant-scoped context for the legacy reads, projected pre-upgrade reads). No production migration defect was found.
8. Complete SQL test count: **131 of 131 passed, 0 skipped** (6 m 20 s).
9. Backend build result: full solution `dotnet build` passed with **0 warnings and 0 errors**.
10. EF drift result: `dotnet ef migrations has-pending-model-changes --project backend --no-build` reported **no pending model changes**.
11. HostGridDb not reset: confirmed — both migration checks used disposable LocalDB catalogs and no migration or fixture write touched `HostGridDb`.
12. Documentation updates: added this file, added the Checkpoint 6.5.2-D entry in [PHASE_06_RECOVERY.md](PHASE_06_RECOVERY.md) and the Checkpoint 6.5.2-D section in [PROGRESS.md](PROGRESS.md).
13. Remaining limitations: final backend acceptance, Angular financial/evidence UI, Playwright evidence scenarios, screenshots, performance measurements, and Phase 7 financial settlement remain open. Legacy data was fictitious fixture data only.
14. Readiness for Checkpoint 6.5.2-E: pending — final backend acceptance, full SQL suite re-run context, documentation link checks, and owner approval are still required before proceeding.

## Remaining limitations

- The migration replay and legacy upgrade used disposable fictitious catalogs; no production or external database was touched.
- No production payment data, real money movement, commit, push, deployment or backend acceptance was performed.
- Legacy idempotency keys were nullable and the filtered unique indexes reject duplicates only for non-null keys, as approved.
- Missing financial evidence remains optional and does not block financial writes.

## Handoff

Checkpoint 6.5.2-D is complete. Checkpoint 6.5.2-E (final backend acceptance) can start from this verified state after explicit approval.
