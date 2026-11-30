# 6.5.6-R.4.1 · Mandatory financial preparation cutover

## Authorization and baseline

Execution of the owner's R.4.1 prompt constitutes explicit project-owner approval of the mandatory preparation cutover. R.0–R.4 were accepted under the lightweight verification policy. The worktree stayed on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc`; R.0–R.4 changes remain uncommitted and preserved. No migration, schema or database command was introduced.

## Implemented restriction

Fresh legacy financial mutations are rejected server-side at the shared mutation-service boundary with **HTTP 409** and typed ProblemDetails code `financial_preparation_required`. The single authority for the code is [FinancialMutationGuard](../backend/Services/FinancialMutationGuard.cs) (`PreparationRequired()`). The guard is applied in the five legacy public wrappers, after authorization, scope checks, the reservation-financial lock and authorized historical replay resolution, and before the fresh locked core:

| Operation | Legacy public wrapper | Locked core used by durable execution (unchanged) |
| --- | --- | --- |
| Payment recording | [PaymentManagement.CreateAsync](../backend/Services/PaymentManagement.cs) | `CreateLockedAsync` |
| Refund recording | [RefundManagement.CreateAsync](../backend/Services/RefundManagement.cs) | `CreateLockedAsync` |
| Cancellation | [CancellationManagement.CancelAsync](../backend/Services/CancellationManagement.cs) | `CancelLockedAsync` |
| Payment correction | [PaymentManagement.CorrectAsync](../backend/Services/PaymentManagement.cs) | `CorrectLockedAsync` |
| Payment reversal | [PaymentManagement.ReverseAsync](../backend/Services/PaymentManagement.cs) | `ReverseLockedAsync` |

No controller-only or client-side check was added, no client bypass flag exists, and no automatic legacy fallback or new identity retry was introduced. Internal durable execution remains authorized through the exact prepared operation ID, the reservation-wide Prepared guard, the property-availability → financial lock ordering, transaction-owned locks, atomic mutation/audit/registry completion, tenant/property scope, initiator-only execution, redacted second-Manager blocker, safe abandonment and uncertain-commit recovery.

## Historical compatibility

Authorized equivalent keyed replays for payment and refund, and versioned equivalent cancellation replay, remain ahead of the new rejection in their wrappers; divergent content still returns `idempotency_conflict` / `availability_stale`. No historical registry row is fabricated. An already-reversed payment is not accepted as an equivalent historical correction or reversal replay: those endpoints have no legacy replay contract and now require preparation for every fresh request. Successful durable operations remain replayable through `POST .../financial-operations/{operationId}/execute`.

## Frontend compatibility

All five production mutation entry points already use the R.3 prepare/execute protocol through the shared durable flow. Legacy methods remain only as compatibility API surface for approved historical behavior and existing fixtures; no production component calls them. The new `financial_preparation_required` code is localized to FR/EN/AR guidance in the payment, refund and cancellation dictionaries, so an unexpected legacy response displays readable guidance rather than a raw code.

## Verification performed

- **VERIFIED_BUILD** · `dotnet build HostGrid.slnx --no-restore` passed with **0 errors** (two pre-existing NU1900 feed warnings and one pre-existing xUnit2013 analyzer warning only).
- **VERIFIED_BUILD** · `npm run build` under Node 24.15.0 passed (frontend localization change). Initial bundle **430.25 kB raw / 115.05 kB transfer**; lazy financial panel **108.61 kB raw / 19.09 kB transfer**, below the 500 kB budget.
- **VERIFIED_STATIC** · Audited every public financial mutation route in `ReservationsController` (payment, reversal, correction, cancellation, refund) and confirmed each reaches one of the five patched wrappers; no alternative public writer bypasses the cutover. Verified replay-before-rejection ordering, internal durable use of the unlocked-by-cutover `*LockedAsync` cores, unaffected read/evidence/lifecycle paths, and FR/EN/AR localization of the new code.
- **Migration inventory** · 14 migrations, latest `20261130133547_DurableFinancialOperationRegistry`, unchanged. EF CLI 10.0.15 still fails to load the startup assembly in this environment, so pending-model verification was substituted by static evidence: no EF model, entity configuration or migration file was changed by R.4.1.
- **Repository hygiene** · `git diff --check` passed (line-ending warnings only); documentation links verified with zero broken links.

## Remaining risks and verification debt

- **RUNTIME_NOT_VERIFIED** · No live API, SQL or browser scenario was executed. End-to-end mandatory-preparation behavior, historical replay equivalence under the cutover, and recovery UX remain unverified until R.5.
- The 42 intermediate frontend failures documented in the [R.4 record](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md) remain **unresolved contract-transition verification debt**; no test or assertion was changed in R.4.1.
- No universal exactly-once claim is made; the guarantee remains limited to the same durable identity and the approved reservation guard.

## Readiness

Mandatory preparation is implemented but end-to-end unverified. R.5 runtime acceptance must confirm rejections, replays, locks and recovery before any further cutover claim. R.5, R.6, 6.5.7, 6.6 and Phase 7 were not started; nothing was staged, committed, pushed or deployed.
