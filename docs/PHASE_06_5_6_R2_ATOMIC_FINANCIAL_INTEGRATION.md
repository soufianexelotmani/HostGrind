# 6.5.6-R.2 · Atomic financial integration

## Authorization and baseline

The project owner accepted R.1 by explicit exception based on successful compilation and native SQL Server verification. Windows Code Integrity blocked the unsigned xUnit test assembly before discovery. Automated xUnit execution remains unverified. The 171 historical passes are a prior baseline. The owner waived automated execution for R.2 and authorized internal integration only. [R.1 record](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md)

R.2 began on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` with R.0 and R.1 changes unstaged. The registry remains `finance.FinancialOperation`, migration 14 remains `20261130133547_DurableFinancialOperationRegistry`, and R.2 makes no EF model or migration changes. D01–D06 remain in effect. [Approved design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md)

## Internal protocol

**IMPLEMENTED** · The scoped `DurableFinancialOperations` service provides observation, preparation, execution and abandonment. It uses the existing scoped DbContext. It checks the current session and live Manager membership, reservation scope and property access before writes and again after obtaining the transactional lock. Queries use the existing tenant filters. Preparing and executing an operation are separate actions. Prepare alone writes a Prepared row and audit without a movement. The reservation-wide guard and filtered index prevent a second active operation. Existing request identity is checked before freshness, and replay requires matching kind, versioned fingerprint and initiating actor. Reusing the identity with divergent content returns `idempotency_conflict`. The internal observation binds tenant and reservation, reservation rowversion, latest operation rowversion, and latest payment/refund rowversions. The two cash versions detect legacy ledger changes even when the reservation's payment status does not change. [Internal service](../backend/Services/DurableFinancialOperations.cs)

**IMPLEMENTED** · v1 computes SHA-256 over the operation kind and one explicit, deterministic typed encoding from the registry codec. Decimal values are encoded without insignificant scale, and optional text keeps null/empty distinct while trimming as in existing idempotency. Cash dates, currency, parties, amounts, method, evidence ID, linked payment, PlatformPayout intent and reasons are bound as applicable. Correction binds its original ID and replacement fields. Cancellation binds normalized ordinal warning set and effective release date using the original stay and business date. The original rowversion remains an execution precondition in the stored typed intent and is excluded from the fingerprint. When the computed release date would change by execution, execution records a definitive stale outcome if rollback is proven. [Fingerprint](../backend/Services/FinancialRequestFingerprint.cs) · [Shared idempotency](../backend/Services/FinancialIdempotency.cs)

## Atomic execution and lock coverage

**VERIFIED_STATIC** · Existing mutation services expose locked cores. Payment, refund, correction and reversal use one caller-owned SQL transaction with the reservation-financial lock. Cancellation uses the existing AvailabilityTransactions wrapper and locks property availability before the reservation-financial lock. All intermediate saves, financial effects, audit records and the registry result are enclosed in that transaction. The registry is transitioned after the domain mutation has furnished the typed result. The cancellation gets its ID before EF writes the graph. No second transaction owns the durable result. The success audit references the operation ID and shares the request correlation with the movement audits.

| Writer | Actual lock order and outcome |
| --- | --- |
| Payment and refund creation | Financial only. Locked cores preserve eligibility, existing cash validation, evidence and audit. Durable result retains the new payment or refund ID |
| Cancellation | Availability then financial. Uses existing retained-fee, release and status logic and captured rate. Stores cancellation ID with history and audit |
| Correction | Financial only. Original reversal and replacement are one operation. Existing correction audit, durable reversal audit and both result IDs commit together |
| Reversal | Financial only. Uses original movement and restrictions and records original payment ID as the durable result |
| Reservation edit, reprice, entitlement or property reassignment | Sorted availability locks, target property configuration lock on the existing revision path, then financial. Auxiliary availability revision takes sorted availability then financial |
| Confirm, extend and expire | Availability, configuration, then financial |
| Check-in, checkout, early checkout, no-show and release | Availability then financial, including the auxiliary direct release writer |
| Payment/refund evidence attachment | Property configuration then financial. Rechecks scope and guard before associating the file |
| Prepare, observation and abandon | Financial only |

Legacy payment/refund equivalent keyed replays and authorized equivalent cancellation replays are resolved before the active guard. These paths return the existing entry and have no financial effect. All fresh legacy writes check the guard while holding the same lock. With no Prepared operation, fresh legacy writes remain enabled during the compatibility window. They retain their current lost-response limitations. Unrelated reservations, ordinary reads, and read-only previews do not acquire the guard. Public preparation enforcement and migration of clients remain later work.

[Payment and correction](../backend/Services/PaymentManagement.cs) · [Refund](../backend/Services/RefundManagement.cs) · [Cancellation](../backend/Services/CancellationManagement.cs) · [Availability transactions](../backend/Services/AvailabilityTransactions.cs) · [Revision](../backend/Services/ReservationManagement.cs) · [Lifecycle](../backend/Services/ReservationLifecycle.cs) · [Auxiliary writers](../backend/Services/PropertyAvailability.cs) · [Guard](../backend/Services/FinancialMutationGuard.cs)

## Replay, abandonment and failures

| Situation | Behavior |
| --- | --- |
| Succeeded or definitively rejected | The originally initiating Manager receives the retained terminal result when executing that identity again. A success replay does not call a mutation core or write another audit. Correction returns the same replacement, and reversal returns the original payment |
| Prepared, explicit abandonment | Under the same financial lock, confirm the state is Prepared and atomically write AbandonedBeforeExecution with actual actor and audit. All execution paths require Prepared under that lock, so a waiting execution cannot proceed after abandonment wins. Repeat abandonment returns the retained state. A different current Manager can abandon after this proof and cannot execute another Manager's intent |
| Allowlisted domain rejection | When SQL savepoints are supported, create one before effects and roll back to it on rejection. Clear tracking, reload the row under lock, and commit the rejection code and audit. Without a supported or successful rollback, the outer transaction unwinds and the preparation remains available |
| Authorization failure, cancelled work, lock timeout, transient SQL error or rollback | Never saved as DefinitivelyRejected. Transaction disposal or rollback releases the locks. Payment/refund/adjustment paths map recognized transient SQL errors to a retryable busy error |
| Commit acknowledgement interrupted | Execution and abandonment open a fresh dependency scope and DbContext, reauthorize and reacquire locks to read the persisted outcome. Unconfirmed results produce a recoverable error. This path does not automatically rerun a mutation. Lost preparation acknowledgement can be retried with the original client identity or recovered by future reservation discovery |
| Successful response lost | Succeeded is durable. An explicit retry of the operation identity follows the terminal replay path |

**IMPLEMENTED** · Evidence cleanup distinguishes failure before commit from uncertainty after commit begins. Before commit, failed staged uploads are cleaned up. After commit begins, the service preserves the file on exception, including when SQL might have committed its association. An actual rollback with unknown outcome can therefore leave an orphan. Automated cleanup or reconciliation is outside this checkpoint. No evidence content is stored in the registry. [Evidence](../backend/Services/FinancialEvidence.cs)

## Verification and readiness

- **VERIFIED_BUILD** · `dotnet build HostGrid.slnx --no-restore` built the solution and existing test project. The final build took 6.36 s with zero errors and two NU1900 feed-access warnings.
- **VERIFIED_STATIC** · Reviewed commit ownership, lock order, tenant-filtered access, terminal transitions, and legacy replay/guard placement. EF CLI 10.0.15 found no pending model changes and listed 14 migrations with `--no-connect`. Both Git diff checks and the untracked-file whitespace check passed. Verified 215 local document links across the seven updated checkpoint documents.
- **VERIFIED_SQL** · R.1 native evidence for registry schema, legacy upgrade, result FKs and active-slot contention is still applicable. It covers persistence primitives.
- **RUNTIME_NOT_VERIFIED** · R.2 did not run xUnit or write to a database. Real execution, savepoint failures, commit-outcome resolution, external file lifecycle and guard contention need runtime acceptance. The reference case remains 5,000 MAD gross, 3,000 MAD receipts, captured 20% commission despite the current 25% property rate, 1,000 MAD retained and 100 MAD platform fees. Its expected result is 900 MAD net revenue, 180 MAD commission and 720 MAD Owner share. Refunds of 800 MAD and 1,200 MAD consume the 2,000 MAD obligation, ending at 1,000 MAD net cash and PartiallyRefunded. The calculation code is preserved. Prior native checks are supplementary. Existing tests are preserved and compiled.
- **DEFERRED_TO_R3** · Public prepare/execute/recovery contracts, context-token encoding, status/problem mapping and API authorization acceptance. **DEFERRED_TO_R4** · Angular discovery and recovery. The browser reload limitation remains open.
- **DECISION_REQUIRED** · R.2 is ready for owner review against its compilation and static-verification scope. Start R.3 only on explicit authorization.

## Files

Added [DurableFinancialOperations](../backend/Services/DurableFinancialOperations.cs), [FinancialRequestFingerprint](../backend/Services/FinancialRequestFingerprint.cs), and [FinancialMutationGuard](../backend/Services/FinancialMutationGuard.cs). Updated [DI registration](../backend/Program.cs), payment, refund, cancellation, reservation revision, lifecycle, auxiliary availability, evidence and idempotency services linked above. Updated this record, the [R.1 decision](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md), [design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md), [acceptance plan](PHASE_06_5_6_R_ACCEPTANCE_PLAN.md), [recovery](PHASE_06_RECOVERY.md), [checkpoints](PHASE_06_CHECKPOINTS.md) and [progress](PROGRESS.md).
