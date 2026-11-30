# 6.5.6-R.4 · Angular durable financial recovery

## Baseline and preserved work

R.4 began on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` with R.0–R.3 accepted and uncommitted. The 14-migration inventory, latest `20261130133547_DurableFinancialOperationRegistry`, was preserved; no migration, schema, database reset or backend change was made. The prior interim R.4 work was preserved: the typed [financial operations API client](../frontend/src/app/features/bookings/financial-operations-api.ts) and the evolved [coordinator](../frontend/src/app/features/bookings/financial-operation-coordinator.ts) with durable/local state separation.

## Exact Angular API contracts

[financial-operations-api.ts](../frontend/src/app/features/bookings/financial-operations-api.ts) declares string enums for the public kinds (`RecordPayment`, `RecordRefund`, `CancelReservation`, `CorrectPayment`, `ReversePayment`) and states (`Prepared`, `Succeeded`, `DefinitivelyRejected`, `AbandonedBeforeExecution`), the opaque `FinancialOperationContext` (reservation/ledger versions), kind-discriminated typed intents, typed results (`paymentId`, `refundId`, `cancellationId`, `originalPaymentId`, `replacementPaymentId`), status and discovery responses, and the exact R.3 routes: `POST` base (prepare), `GET` base (discovery), `GET /{operationId}` (status, `includeIntent`), `POST /{operationId}/execute`, `POST /{operationId}/abandon`. No `/prepare` suffix is used. `HttpParams` bind `limit` and opaque `before` cursor.

## Durable flow and coordinator architecture

[DurableFinancialFlow](../frontend/src/app/features/bookings/durable-financial-flow.ts) is the single prepare/execute boundary: it obtains authoritative observed context from discovery, calls `prepare`, adopts the `Prepared` status, then calls `execute` with **only** the server-issued operation ID, adopts the terminal result and clears local coordination. Components never resend modified financial content to the execute endpoint, never execute automatically, and classify errors without treating a network failure as proof of rollback. The flow also exposes `verify`, `abandon` and fresh `discover`.

The coordinator keeps local states (`idle`, `submitting`, `ambiguous`, `reconciling`) separate from adopted durable states. Records are scoped by authenticated user, organization, reservation and kind; stale asynchronous discovery responses are discarded by generation and scope checks. No `localStorage`, `sessionStorage`, IndexedDB, File or binary evidence is stored.

## Discovery lifecycle and recovery interface

[FinancialPanel](../frontend/src/app/features/bookings/financial-panel.ts) loads authoritative discovery on scope entry and refresh. It adopts the active operation, exposes recent terminal operations, and blocks the affected writes when discovery fails while leaving read-only views available. Discovery responses are never treated as proof that a write failed, and acknowledgement never clears unresolved state. The contextual recovery section in [financial-panel.html](../frontend/src/app/features/bookings/financial-panel.html) supports:

- **Prepared** (initiator): verify result, resume the exact operation, safe abandonment.
- **Another Manager's Prepared**: redacted blocker copy; no private intent and no execution action; safe abandonment remains available under the approved D03 rule (backend authorizes the actual actor).
- **Succeeded / DefinitivelyRejected / Abandoned**: authoritative outcome and localized result copy; no retry that creates a new identity.
- **Discovery unavailable / uncertain outcome**: explicit retry and refresh actions, writes blocked, no force unlock.

Intent visibility from `GET /{operationId}?includeIntent=true` is authoritative: the server returns the intent only to the initiating Manager while Prepared, so the UI gates resume on that response rather than estimating ownership.

## Five mutation integrations

| Mutation | New integration | Status |
| --- | --- | --- |
| Record payment | Typed `RecordPayment` prepare + execute; amount, MAD, date, method, receiver, reference, notes, evidence and PlatformPayout intent preserved | **IMPLEMENTED**, static reviewed |
| Record refund | Typed `RecordRefund` prepare + execute; authoritative payable, payer, reason, optional linked payment and evidence preserved; no revenue recalculation | **IMPLEMENTED**, static reviewed |
| Cancellation | Typed `CancelReservation` prepare + execute; version, initiator, fees, release semantics and existing confirmation preserved | **IMPLEMENTED**, static reviewed |
| Correction | Single typed `CorrectPayment` identity carrying original and replacement with one reason | **IMPLEMENTED**, static reviewed |
| Reversal | Single typed `ReversePayment` identity carrying original payment ID and reason | **IMPLEMENTED**, static reviewed |

The shared [DurableFinancialFlow](../frontend/src/app/features/bookings/durable-financial-flow.ts) is used by the panel and both workflows. Evidence upload remains a separate authorized action: the record result is retained when an attachment fails, and only attachment is retried; no `File` object is kept by the coordinator. FR/EN/AR recovery keys were added to [payment-copy.ts](../frontend/src/app/features/bookings/payment-copy.ts) with dynamic switching, RTL, responsive panels and existing light/dark tokens.

## Verification performed

- **VERIFIED_BUILD** · `npm run build` under Node 24.15.0 on the final R.4 work: TypeScript and Angular template compilation passed with zero errors. Initial bundle **430.25 kB raw / 115.05 kB transfer** (below the 500 kB budget); the lazy `financial-panel` chunk is about **107.47 kB raw / 18.88 kB transfer**.
- **VERIFIED_STATIC** · Compared all five client intents and routes to the R.3 DTOs/controller; confirmed no production component calls legacy mutation methods (`PaymentApi.create/correct/reverse`, `RefundApi.create`, `CancellationApi.submit`); reviewed session/user scope, redaction-based ownership gate, stale-response generation checks, acknowledgement behavior, evidence separation and localization completeness.
- **RUNTIME_NOT_VERIFIED** · No live API/Edge recovery scenario was executed in R.4. The 5,000 / 3,000 / 1,000 / 100 MAD reference case and all lost-response, reload, multiple-tab and concurrency scenarios remain for the R.5 runtime matrix.
- **TEST FIXTURES PENDING** · The existing Angular specs still assert legacy mutation routes and do not flush durable discovery. Consequently the full suite is red at this contract transition (42 failures across four financial spec files in the intermediate run); no assertion was removed or weakened and no spec file was edited. Migrating fixtures to the R.3 routes is required before claiming a green suite, and is deliberately outside this lightweight gate.

## Remaining legacy callers and cutover readiness

| Caller | Path | R.4 state | Cutover action required |
| --- | --- | --- | --- |
| `PaymentApi.create` | `POST .../payments` | No production caller; methods retained for compatibility | Require preparation for fresh writes; keep authorized equivalent keyed replay |
| `PaymentApi.correct` | `POST .../payments/{id}/correct` | No production caller | Require preparation; keep historical replay |
| `PaymentApi.reverse` | `POST .../payments/{id}/reverse` | No production caller | Require preparation; keep historical replay |
| `RefundApi.create` | `POST .../refunds` | No production caller | Require preparation; keep authorized keyed replay |
| `CancellationApi.submit` | `POST .../cancel` | No production caller | Require preparation; keep authorized versioned replay |
| Evidence endpoints | `POST|GET .../payments/{id}/evidence`, `POST|GET .../refunds/{id}/evidence` | Production, intentional | Preserve unchanged; must not require preparation |
| Read endpoints | summary, payments, refunds, cancellation, lifecycle | Production, intentional | Preserve read-only and Owner access |

All five production mutation entry points are migrated, but the backend still accepts fresh legacy mutations because mandatory preparation was **not activated**. That backend restriction remains **CUTOVER_PENDING** and requires explicit owner approval (design D02 and compatibility plan). Required backend changes: enforce preparation for fresh writes under the existing reservation financial lock while preserving authorized equivalent replays, reads, evidence semantics and lifecycle writers; return the approved typed `financial_preparation_required` conflict for unprepared fresh mutations. No such backend change was made in R.4.

## Remaining risks and decision

The durable UI is implemented but not end-to-end verified. Full browser reload, browser closure, logout/reauthentication, expired session, tenant/reservation switching, multiple tabs, discovery failure and lost response recovery are covered by design and static review only. Recent history is displayed as information, never as proof of an external payment. No universal exactly-once claim is made; the guarantee is limited to the same durable identity and the approved reservation guard.

**DECISION_REQUIRED** · R.4 is complete at its implementation gate. Mandatory preparation cutover must not be activated, and R.5/R.6, 6.5.7, 6.6 and Phase 7 must not start, without explicit project-owner approval.
