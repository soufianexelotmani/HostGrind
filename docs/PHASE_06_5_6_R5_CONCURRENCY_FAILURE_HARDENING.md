# 6.5.6-R.5 · Concurrency, failure handling and technical hardening

## Scope and baseline

R.5 is a focused static hardening and acceptance checkpoint under the owner-approved lightweight policy. The repository stayed on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc`; the 14-migration inventory and R.0–R.4.1 work were preserved. No runtime scenario, Code Integrity troubleshooting, test-suite repair, database reset, migration or architecture change was attempted.

## Reviewed implementation boundaries

- Durable service [DurableFinancialOperations](../backend/Services/DurableFinancialOperations.cs): prepare/observe under the financial lock, execute under transaction-owned locks (availability → financial for cancellation), abandonment under the financial lock, terminal replay, fresh-scope commit resolution, discovery and status projections.
- Registry entity [FinancialOperation](../backend/Entities/Finance/FinancialOperation.cs): `ValidateResolution` allows transitions only from `Prepared`, `Complete` clears `PreparedIntent`, records `ResolvedBy`/`CompletedAt` and typed result references, and validates result shape and actor attribution.
- Shared wrappers in [PaymentManagement](../backend/Services/PaymentManagement.cs), [RefundManagement](../backend/Services/RefundManagement.cs) and [CancellationManagement](../backend/Services/CancellationManagement.cs): mandatory preparation after replay resolution; locked cores remain available only to internal durable execution.
- Angular [coordinator](../frontend/src/app/features/bookings/financial-operation-coordinator.ts), [flow](../frontend/src/app/features/bookings/durable-financial-flow.ts), [panel](../frontend/src/app/features/bookings/financial-panel.ts), refund and cancellation workflows, and the typed [API client](../frontend/src/app/features/bookings/financial-operations-api.ts).

## Concurrency and lock-order findings

| Review | Finding |
| --- | --- |
| Concurrent preparation attempts | Observation and prepare compare context under the same reservation-financial lock; filtered prepared-slot index plus `EnsureClearAsync` prevent a second active slot. **VERIFIED_STATIC** |
| Concurrent execution of one operation | `WithOperationLockAsync` reloads state under the lock; only `Prepared` may execute; terminal replay returns the retained result without re-entering a mutation core. **VERIFIED_STATIC** |
| Execution versus abandonment | Both hold the same transaction-owned lock and require `Prepared`; a winning abandonment fences waiting executions. **VERIFIED_STATIC** |
| Payment/refund, refund/cancellation, correction/reversal | Reservation-wide prepared guard blocks incompatible writers; shared lock ordering preserved; no global lock introduced. **VERIFIED_STATIC** |
| Prepared versus entitlement/property/lifecycle/evidence writers | Existing `EnsureClearAsync` call sites in reservation revision, lifecycle, auxiliary availability and evidence remain inside their transactions. **VERIFIED_STATIC** |
| Check-then-write races | No unprotected check-then-write found in the reviewed paths; replay lookup precedes cutover rejection inside the same lock. **VERIFIED_STATIC** |

## State, failure and recovery findings

Four durable states only; no `Executing` state. Terminal rows are immutable, keep identity/fingerprint/actor/result and drop `PreparedIntent`; abandonment cannot execute; successful replay creates no new movement. Uncertain commit is resolved through a fresh authorized locked read before any retry, transport/authorization failures never become definitive rejection, and the frontend never auto-executes on reload or acknowledgement. All are **VERIFIED_STATIC** only. The 5,000/3,000/20%/25%/1,000/100 MAD reference case with 800 MAD then 1,200 MAD refunds was reviewed against unchanged calculation code; it was **not executed**.

## Confirmed defects corrected

| Defect | Source and failure condition | Correction |
| --- | --- | --- |
| Discovery cursor repeated rows across pages | `DurableFinancialOperations.DiscoverAsync` generated the next cursor from `page[0]` (newest) while the query selects strictly older rows; page 2 repeated all but the first row of page 1 | Cursor now uses `page[page.Length - 1]`, the oldest returned row; active entries are fetched separately and remain visible regardless of page boundary. **DEFECT_FIXED**, static only |
| Stale recovery response after scope change | `FinancialPanel.verifyRecovery/resumeRecovery/abandonRecovery` applied results after the user changed organization, reservation or session | Each action captures scope plus a recovery generation, increments it on scope refresh, and discards late results/errors; discovery adoption already used generation and scope guards. **DEFECT_FIXED**, static only |

## Mandatory preparation, security and evidence

All five fresh legacy mutations are rejected with `financial_preparation_required` after authorization and authorized replay resolution; equivalent historical payment/refund/cancellation replays, durable execution, reads, evidence and lifecycle paths are unchanged — **VERIFIED_STATIC**. Session validation, tenant/property scope, initiator-only execution, redacted second-Manager status, D03 abandonment, Owner read-only behavior, no-store responses, no private-body logging and no browser persistence were reviewed — **VERIFIED_STATIC**. Evidence remains a separate action: success is independent of attachment failure, uncertain attachment keeps potentially referenced files, object URLs are revoked and no File/binary is persisted in the registry — **VERIFIED_STATIC**. Long-term orphaned-file reconciliation remains an acknowledged risk.

## Verification debt

Historical backend result: **171 passed**. R.1/R.2 backend runtime verification was blocked or waived. Intermediate R.4 frontend result: **132 passed**. A later R.4 intermediate run had **42 failures** during the legacy-to-durable contract transition. The final durable frontend regression remains **unverified**; fixtures still assert legacy POST routes and lack durable discovery responses. Affected categories: payment creation/correction/reversal, refund creation/evidence, cancellation submission, shared safety coordinator specs. These fixtures must be migrated to the R.3 contract; no assertion was deleted, skipped or weakened.

## Verification performed

- **VERIFIED_BUILD** · `dotnet build HostGrid.slnx --no-restore`: 0 errors (only the pre-existing NU1900 feed warning).
- **VERIFIED_BUILD** · `npm run build` under Node 24.15.0: zero errors; initial bundle 430.25 kB raw / 115.04 kB transfer, lazy financial panel 109.04 kB raw / 19.16 kB transfer, below the 500 kB budget.
- Static transaction, lock-order, state-transition, authorization, API-contract and recovery reviews recorded above; 14 migrations preserved; `git diff --check` passed; documentation links verified with zero broken links.

## Readiness

The two confirmed defects are fixed statically and both builds pass, but no runtime proof exists for concurrency, failure injection, reload recovery or the reference financial journey. R.6 must supply that evidence, migrate the 42 failing fixtures without weakening assertions, and complete the full acceptance record. R.6, 6.5.7, 6.6 and Phase 7 were not started; nothing was staged, committed, pushed or deployed.
