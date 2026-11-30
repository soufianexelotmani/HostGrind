# Payment management UI — Checkpoint 6.5.3

## Scope

This checkpoint completes the **payment management interface only** on top of the accepted financial backend. Cancellation and refund UI behavior is preserved unchanged; their full localization is scheduled for 6.5.4 and 6.5.5. No backend formula, migration, authorization rule, lock order, idempotency semantic or financial status precedence was changed.

HostGrid records payments already received. It does not execute payments, process cards, store bank credentials or reconcile external platform transactions.

## Architecture

The financial feature remains lazy-loaded through the reservation detail route. The previous single panel was split into focused standalone components under `frontend/src/app/features/bookings/`:

| Component | Responsibility |
| --- | --- |
| `FinancialPanel` | Orchestration, loading, dialog state, idempotency keys and authoritative reloads. |
| `PaymentSummary` | Responsive authoritative summary with unknown-value handling. |
| `PaymentHistory` | Paginated payment list, holder/method/status labels and authorized actions. |
| `PaymentRecordForm` | Typed reactive form for a new payment and optional PDF evidence. |
| `PaymentCorrectionForm` | Atomic correction request with reason and replacement fields. |
| `PaymentReversalDialog` | Explicit reversal confirmation with required reason. |
| `PaymentEvidenceActions` | Private PDF upload/download actions. |

Supporting files: `payment-api.ts` (typed HTTP client), `payment-models.ts` (DTO shapes and exact enum constants), `payment-copy.ts` (FR/EN/AR copy and error identifiers). Angular signals, existing PrimeNG/Tailwind tokens, Transloco, Lucide icons and existing HTTP interceptors are reused. No new dependency or state-management library was added.

## Typed API integration

`PaymentApi` uses the accepted tenant-scoped routes only:

| Operation | Route |
| --- | --- |
| Summary | `GET /api/v1/organizations/{org}/reservations/{id}/financial-summary` |
| History | `GET .../payments?page={n}&size={n}` |
| Create | `POST .../payments` |
| Correct | `POST .../payments/{paymentId}/correct` |
| Reverse | `POST .../payments/{paymentId}/reverse` |
| Evidence upload | `POST .../payments/{paymentId}/evidence` (multipart `file`) |
| Evidence download | `GET .../payments/{paymentId}/evidence` |

No authoritative balance or commission is calculated in Angular. Nullable backend fields remain null in the DTO and render as localized unknown values. Obsolete read responses are discarded with a generation counter, following the existing reservation pattern. The accepted history endpoint returns a page list without a total count, so the UI offers next/previous pages based on a full 20-row page and documents that no server total or column sorting is available.

## Summary field semantics

- **Original contractual economics:** original gross and platform fees when known, original net platform revenue, captured commission rate and original commission amount.
- **Current economic values:** current net economic revenue, current commission and owner share **before charges** (never labelled final owner profit).
- **Cash and settlement:** guest entitlement, effective payments, effective refunds, effective net cash, outstanding balance, refund payable and backend payment status with an explicit verified/unverified indicator.

Historical commission snapshots are never recalculated with the current property rate. Status text is accompanied by a badge tone, not colour alone.

## Direct-Net and unknown values

When the backend returns null, the UI shows a localized “Unknown” indicator. It never displays 0 MAD, never substitutes economic net revenue for guest entitlement, never derives payment progress from an unknown entitlement and never computes an outstanding balance locally. New payment recording is disabled with an explanation when entitlement is unknown; unrelated eligible actions such as correction or reversal remain independent.

Verified reference: net economic revenue 4,250 MAD, captured rate 20 %, commission 850 MAD, owner share before charges 3,400 MAD, with gross, platform fees, entitlement and both balances unknown.

## Payment workflows

**Recording.** Amount (positive, at most two decimals), currency MAD, exact backend method (Cash 0, BankTransfer 1, Card 2, Other 3, PlatformPayout 4), exact holder (Manager 0, Owner 1, Platform 3), actual payment date, optional reference and notes. Amount is checked against a known outstanding balance; the backend remains authoritative.

**PlatformPayout intent.** The intent control starts unselected. `NewGuestReceipt` (0) is the only supported new selection. `ExistingFundsTransfer` (1) is presented as unsupported and blocked before submission. The exact API value is sent only for method 4; other methods send `intent: null`. The same rule applies to replacement payments. Historical intent is never displayed or fabricated.

**Idempotency.** A fresh UUID key is generated per logical payment operation and reused on retry after an ambiguous response. Submission is blocked while a request is pending; no optimistic row is appended. A typed `idempotency_conflict` is shown without silently changing content or generating a new key. After success the key is consumed, summary/history are reloaded and a localized success message is shown.

**Correction.** One atomic `correct` request carries the original payment ID, replacement fields and a required reason. Original and replacement are visibly linked in history. Backend restrictions for active linked refunds, insufficient effective receipts, closed periods, unknown entitlement, stale versions and authorization are surfaced as localized messages. Refunds are never reassigned by the UI.

**Reversal.** An explicit confirmation requires a reason and a checked acknowledgement that the operation corrects a recorded movement and is not a guest refund. Reversed payments remain visible and never contribute to effective totals.

**Evidence.** PDF-only files are selected locally and uploaded as a separate authorized request after payment creation. Loading state, configured server size limits and scanner/quarantine rules are respected; no path or public URL is exposed. Object URLs for downloads are released after use. If a payment is recorded but evidence upload fails, the payment remains, partial success is explained and evidence can be retried from history without duplicating the payment.

## Roles

Manager write actions are shown within the authorized organization scope. Owner presentations are read-only with no create, correct, reverse or upload controls, while authorized evidence download remains available. Super Admin follows the existing explicit scoped authorization policy; hidden controls never replace backend authorization.

## Errors and localization

Exact backend codes are mapped to localized messages, including `payment_overpayment`, `financial_entitlement_unknown`, `financial_period_closed`, `payment_linked_to_refund`, `payment_would_invalidate_refunds`, `payment_intent_required`, `payment_intent_invalid`, `financial_transfer_not_supported`, `idempotency_conflict`, `financial_lock_timeout`, `availability_stale`, evidence validation/authorization codes and HTTP 400/401/403/404/409/413/415/422/503 fallbacks. Unknown codes use a localized generic message; stack traces, storage paths and internal exception details are never rendered. All payment labels, statuses, methods, holders, intents, validation messages, notifications and accessibility names exist in FR, EN and AR, with RTL and responsive layouts using existing design tokens.

## Verification and screenshots

Targeted Vitest coverage: 16 payment UI tests (summary/unknown values, status, form validation, overpayment, intent, idempotency retry, duplicate prevention, history refresh, reversed rows, atomic correction, linked-refund rejection, reversal confirmation, evidence success/failure, Owner read-only and French error text). Full Angular suite: **51/51**. Production build: **430.39 kB initial / 115.18 kB transfer**, under the 500 kB budget; lazy `financial-panel` chunk about 74.8 kB. Existing Edge regression: **13/13** with rate limiting enabled. Manual synthetic verification produced twelve screenshots in `docs/screenshots/phase653-*.png`.

## Limitations

The history endpoint has no server-provided total, sorting or filter contract. Evidence has no replacement/deletion workflow. Request-time PlatformPayout intent is not durable and is not external reconciliation. Checkpoint 6.5.6 completed comprehensive Angular financial acceptance and added scoped ambiguous-operation protection. Final closure removed acknowledgement as proof of failure, preserved the original key until successful replay, blocked incompatible cross-workflow mutations, and fixed dynamic localization of summary/history labels; see [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md). Financial Playwright acceptance is 6.5.7 and Owner portal acceptance is 6.6.

Checkpoint 6.5.6-R.4 replaced the fresh legacy payment, correction and reversal calls with typed durable preparation and explicit execution through the shared flow; recovery, discovery failures and the FR/EN/AR recovery copy are documented in [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md). Mandatory preparation cutover was not activated.

R.4.1 subsequently activated mandatory preparation; R.6 records final implementation acceptance and the outstanding runtime verification. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).
