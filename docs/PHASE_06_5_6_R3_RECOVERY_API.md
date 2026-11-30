# 6.5.6-R.3 · Recovery and reconciliation API

The project owner approved the Recovery & Reconciliation API (R.3) after the R.2 internal integration. R.3 implements the approved durable financial operation recovery contract on top of the existing internal `DurableFinancialOperations` protocol. It adds no financial execution logic to controllers, no new financial feature, no database schema change and no migration.

## Authorization and baseline

R.3 began on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` with the R.0/R.1/R.2 work preserved in the worktree. The registry remains `finance.FinancialOperation`, migration 14 remains `20261130133547_DurableFinancialOperationRegistry`, and EF Core is 10.0.15. The approved design remains [Durable financial reconciliation design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md), with the [R.2 integration record](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md) and the [R.1 decision](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md).

The public contract follows the design's Proposed API table. The internal protocol implementation is reused unchanged; controllers only translate typed requests into internal service calls.

## Implemented surface

Base route: `/api/v1/organizations/{organizationId:guid}/reservations/{reservationId:guid}/financial-operations`. Every response, including errors, uses `Cache-Control: no-store`.

| Method and suffix | Request | Success |
| --- | --- | --- |
| `POST` base | `{clientRequestId, observedContext, kind, intent}`. Cancellation intent includes version and releaseDate | `201` and `Location` on new preparation, `200` on equivalent repeat including terminal state |
| `POST /{operationId}/execute` | Empty body. Explicit deliberate confirmation in client | `200` with durable receipt. Repeat returns the same result IDs, no duplicate entry or audit |
| `GET /{operationId}` | Optional `includeIntent=true` for initiator | `200` with status and authorized details |
| `GET` base | Optional `limit` default 20, max 50, and opaque `before` cursor | `200` with `{active, recent, nextCursor, observedContext}`. Active always included. Recent terminal records in descending completion/ID order, proposed 90-day default discovery window |
| `POST /{operationId}/abandon` | Empty body. Explicit authorized confirmation | `200` for transition or repeated abandonment. `409` for succeeded or rejected |

Implemented files: [controller](../backend/Controllers/FinancialOperationsController.cs), [public DTOs](../backend/DTOs/Booking/ReservationFinancialOperationModels.cs), service additions in [DurableFinancialOperations](../backend/Services/DurableFinancialOperations.cs) and validator registration in [SecurityValidation](../backend/Validators/SecurityValidation.cs).

## Implemented behavior

- Preparation is a separate action that only registers a `Prepared` operation under the reservation financial lock; it writes the preparation audit and no movement.
- Execution resolves the operation by scoped ID, enforces the initiating Manager authorization and the `Prepared` state under the transactional lock, then applies the existing locked mutation cores and stores the typed result.
- Status exposes the authoritative state, result code and typed result (`result` is null unless succeeded, with `paymentId`, `refundId`, `cancellationId`, `originalPaymentId` or `replacementPaymentId` as applicable; correction includes both original and replacement IDs, reversal returns the original payment ID). The minimal typed intent is returned only while `Prepared`, only to the initiating Manager, and only when `includeIntent=true`.
- Discovery returns the active prepared entry plus bounded terminal history with an opaque `before` cursor; the discovery window default is 90 days.
- Abandon marks `AbandonedBeforeExecution` only after the server proved no committed mutation exists; waiting executions cannot proceed after an abandonment wins.
- Errors use typed ProblemDetails: `400 financial_operation_invalid` for malformed kind, intent, context or identity; `409 idempotency_conflict`, `financial_operation_pending`, `financial_context_stale`, `financial_operation_terminal`; `503 financial_commit_unknown`; plus existing domain codes.

## Verification performed at the R.3 gate

- **VERIFIED_BUILD** · `dotnet build HostGrid.slnx --no-restore` on the R.3 work completed with **zero errors**. Remaining diagnostics were the pre-existing two NU1900 NuGet vulnerability-feed access warnings and one pre-existing xUnit2013 analyzer warning in the test project; no new build errors.
- **VERIFIED_STATIC** · Reviewed controller authorization surface (`[Authorize]`, session validation, Manager membership, reservation and property authorization, tenant filters), no-store responses, DTO redaction (intent exposure limited to initiator + Prepared + `includeIntent`), typed enum serialization, kind-dispatched intent mapping, cursor encode/decode, typed error mapping, replay and abandonment behavior against the existing R.2 internal implementation. R.3 introduced no EF model, entity or migration change.
- **Migration** · No new migration was created during R.3; the 14-migration inventory and `20261130133547_DurableFinancialOperationRegistry` remain unchanged; no database command was issued and the development catalog was not reset.
- **Repository hygiene** · `git diff --check` reported zero whitespace errors; the EF CLI 10.0.15 pending-model check could not be re-executed from this session (assembly-load failure after a successful build) and was substituted by static diff evidence: the model snapshot delta contains only the pre-existing R.1/R.2 registry additions, and R.3 changed no model code.

## Dispositions at the R.3 gate

| Classification | Result |
| --- | --- |
| R.3 recovery API implementation | **IMPLEMENTED** |
| Backend build | **VERIFIED_BUILD** |
| Backend static authorization/DTO/tenant/redaction/legacy/replay verification | **VERIFIED_STATIC** |
| Automated runtime verification | **RUNTIME_NOT_VERIFIED** |
| Angular recovery client and UI | **DEFERRED_TO_R4** |
| Failure/concurrency runtime matrix | **DEFERRED_TO_R5** |

The owner accepted R.1 by exception and used the lightweight compilation, EF and static verification scope for R.2; R.3 follows the same approved lightweight verification policy. Automated runtime verification remains outstanding; real API execution, concurrency, crash and recovery scenarios remain subject to the later runtime acceptance phases.

## Stop conditions

R.3 is complete at this checkpoint. R.4 (Angular coordinator, financial operations client, booking/lifecycle/calendar views, FR/EN/AR dictionaries and targeted specs) has **not** started; the mandatory preparation cutover was **not** activated; R.5/R.6 and the 6.5.7/6.6/Phase 7 gates remain blocked; no commit, push, deploy, database reset or destructive action was performed. Resume with R.4 only after explicit project-owner approval.

## Final R.3 report

| Classification | Disposition |
| --- | --- |
| Recovery and reconciliation API implementation | **IMPLEMENTED** |
| Backend build | **VERIFIED_BUILD** |
| Backend static verification (authorization, DTO, tenant, redaction, replay, cursor, typed problem review) | **VERIFIED_STATIC** |
| Automated runtime verification | **RUNTIME_NOT_VERIFIED** |
| Angular recovery client and UI | **DEFERRED_TO_R4** |
| Runtime failure/concurrency matrix | **DEFERRED_TO_R5** |
| Final owner decision / next authorized work | **DECISION_REQUIRED** (R.4 requires explicit owner approval) |

R.3 implemented the approved public API over the existing internal durable operations implementation, with no schema change, no migration, no duplicated financial execution logic in controllers, no new financial feature and no runtime execution. Build and static verification, repository hygiene and migration-evidence review were performed; runtime acceptance remains outstanding and must not be claimed as verified.
