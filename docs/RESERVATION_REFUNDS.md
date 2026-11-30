# Refund management UI — Checkpoint 6.5.5

## Scope

This checkpoint completed the **refund management interface** using the accepted financial backend. No backend formula, status precedence, eligibility rule, allocation rule, commission snapshot, closed-period rule, idempotency semantic, lock order, authorization rule, schema or migration changed. The E.7 baseline of 171/171 SQL tests remains the accepted backend result. Payment (6.5.3) and cancellation (6.5.4) behavior was preserved.

HostGrid records a refund that was already executed outside the application. It does not send money, process cards, automate refunds, or perform revenue-affecting refunds. Refund reversal, correction, deletion, reassignment and transfer accounting remain Phase 7 deferrals.

## Architecture

Focused standalone components under `frontend/src/app/features/bookings/`:

| Component | Responsibility |
| --- | --- |
| `FinancialPanel` | Orchestration, authoritative reloads and shared dialogs; no inline refund form. |
| `RefundSummary` | Authoritative refund settlement values. |
| `RefundHistory` | Paginated responsive history with evidence actions. |
| `RefundWorkflow` | Form, validation, confirmation, idempotency, retry and submission. |
| `RefundRecordForm` | Typed reactive form with optional linked payment and PDF evidence. |
| `RefundEvidenceActions` | Private PDF upload/download from history. |
| `RefundApi` | Typed access to accepted refund routes. |

Supporting files are `refund-models.ts` and FR/EN/AR `refund-copy.ts`. No new dependency, NgRx or duplicate summary component was introduced.

## Actual API contract

`RefundApi` uses only accepted routes: `GET .../refunds?page&size`, `POST .../refunds`, `POST .../refunds/{id}/evidence`, `GET .../refunds/{id}/evidence`. It also relies on the existing `GET .../financial-summary`, payment history and cancellation detail reads from `FinancialPanel`. `RefundWrite` uses exact fields `amount`, `currency: 'MAD'`, `refundedOn`, `method`, `payer`, `reason`, `reference`, `evidenceFileId`, `paymentId` and `idempotencyKey`. No preview, reversal, correction, reassignment, allocation or payment-processing endpoint exists or was invented.

## Eligibility

Refund submission is offered only when authoritative `refundPayable` is a positive number and the user is authorized. Zero payable shows a localized explanation; unknown payable shows “Unknown” with no zero substitution and no form. Frontend eligibility is advisory; the backend remains authoritative for entitlement, closed periods, limits and authorization.

## Financial presentation

The summary distinguishes guest entitlement, effective payments/refunds/net cash, outstanding balance, refund payable, backend payment status, current economic revenue, current commission and owner share before charges. Where a cancellation exists it also shows retained fee, actual platform fees and captured rate. Owner share before charges is never called final owner profit. All values and statuses come from backend DTOs; nothing is recalculated in Angular. Settlement refunds do not reduce retained economic revenue or commission twice.

## History and linked payments

History uses backend pagination, shows amount, currency, method, payer, actual and recorded dates, reason, reference, linked-payment state, evidence availability and status, with skeletons, empty/error/retry states, responsive cards and accessible actions. No edit, delete, correction or reversal control is exposed.

Where eligible non-reversed payments exist, the form offers an optional linked payment using the actual payment identifier and shows amount, method, holder and date. No FIFO, proportional allocation, automatic assignment or holder transfer was added. S07 remains intact: active linked refunds block payment reversal/correction, and effective receipts below refunds are rejected by the backend.

## Recording, confirmation and idempotency

The form validates positive two-decimal amounts against known refund payable, required reason, MAD, supported method/payer, valid actual date with Africa/Casablanca business-date semantics, and eligible linked payments. Values survive recoverable errors and are never silently clamped. A confirmation step explains external execution, cash settlement effects, no double revenue reduction, no free editing/deletion, and no V1 reversal/reassignment.

One idempotency key is generated per logical refund and preserved after an ambiguous response. While unresolved, changed content is blocked until the user either retries the exact original body or explicitly discards it. Duplicate submission is disabled while pending. Equivalent replays are treated as success; divergent replays show `idempotency_conflict`. A rejected request that did not commit leaves the key available. No request body or evidence is stored in localStorage. After success, summary, refund history, payment history and reservation detail are refreshed through the shared `changed` output.

## Mandatory scenarios

The approved cancellation settlement sequence was verified: gross 5,000 MAD, payments 3,000 MAD, captured rate 20 %, current rate 25 %, retained fee 1,000 MAD, platform fees 100 MAD, net revenue 900 MAD, commission 180 MAD and owner share before charges 720 MAD. The 800 MAD refund yields refunds 800 MAD, net cash 2,200 MAD, refund payable 1,200 MAD and `PartiallyRefunded`; the 1,200 MAD refund yields refunds 2,000 MAD, net cash 1,000 MAD, refund payable 0 and `PartiallyRefunded`; an additional 1 MAD is rejected. Commission is never recalculated with the 25 % current rate.

The separate full-refund scenario (entitlement 0, payments 3,000 MAD, refunds 3,000 MAD, net cash 0, refund payable 0, status `Refunded`) is rendered from backend values. `Refunded` is never inferred merely from zero payable.

## Direct-Net, evidence and closed periods

Unknown Direct-Net original values remain localized “Unknown”; no net revenue becomes entitlement and no refundable amount is inferred. A cancellation-created entitlement is shown only as an authoritative result. PDF-only private evidence uses the accepted upload/download routes, signature/scanner/quarantine rules, no hardcoded maximum size, no storage paths and released object URLs. If recording succeeds but evidence fails, the refund remains, partial success is explained and evidence can be retried from history. An earlier closed stay may still receive an open-period settlement; a closed cash date returns `financial_period_closed` without rewriting closures, allocations, original amounts or commission snapshots.

## Roles, errors and localization

Manager records and views within authorized scope; Owner is read-only with evidence download only; Super Admin uses the existing explicit scoped policy. Exact backend codes are localized, including refund amount/currency/reason/date errors, `refund_exceeds_eligible`, `financial_entitlement_unknown`, `financial_period_closed`, `payment_already_reversed`, `payment_not_found`, evidence errors, `idempotency_conflict`, `financial_lock_timeout`, `availability_stale` and HTTP 400/401/403/404/409/413/415/422/503 fallbacks. All refund content is translated in FR/EN/AR with RTL, MAD formatting, Casablanca dates, responsive layouts 360–1440 px and dark theme.

## Verification and screenshots

Targeted Vitest: **30/30**; complete Angular suite **104/104** in 13 files. Existing Edge regression **13/13** with rate limiting enabled. Production build **430.35 kB initial / 115.22 kB transfer**, lazy `financial-panel` chunk about 96.66 kB raw / 17.35 kB transfer, under the 500 kB budget. Production npm audit 0; full audit 16 moderate development advisories.

Manual verification used a disposable LocalDB catalog, Mailpit and fictitious accounts. Thirteen `phase655-*.png` screenshots cover payable summary, partial form, linked payment, confirmation, both settlement outcomes, completed history, full refund, excessive conflict, closed-period conflict, private evidence, Arabic RTL and dark theme.

## Limitations

No refund preview endpoint exists. Revenue-affecting refunds, reversal, correction, reassignment, transfer ledger, external reconciliation, closure generation, owner payouts, expenses and adjustment engine are approved Phase 7 deferrals. Checkpoint 6.5.6 completed comprehensive cross-feature Angular acceptance and replaced unsafe refund discard with scoped reconciliation. Final closure ensured acknowledgement does not clear unresolved state, replay-only clearing, cross-operation blocking and user/session isolation; see [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md). Financial Playwright acceptance is 6.5.7.

Checkpoint 6.5.6-R.4 migrated fresh refund recording to durable prepare/execute; the original refund identity and evidence separation are preserved, and authoritative discovery blocks affected writes on failure. Mandatory preparation cutover was not activated. See [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md).

R.4.1 subsequently activated mandatory preparation; R.6 records final implementation acceptance and the outstanding runtime verification. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).
