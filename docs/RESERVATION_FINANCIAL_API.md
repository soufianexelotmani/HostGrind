# Reservation financial API idempotency

Payment and refund creation accept an optional `idempotencyKey`. A blank key is treated as absent. Nonblank keys are trimmed before lookup and persistence, with a 450-character limit. SQL Server collation governs key equality. The filtered unique indexes scope non-null keys by organization and reservation independently for payments and refunds. Different reservations can reuse a key. Unkeyed legacy records continue to use nullable keys.

| POST operation | Fields compared when the key already exists |
| --- | --- |
| `/reservations/{id}/payments` | Amount, currency, actual payment date, method, receiver, reference, notes and original evidence ID. |
| `/reservations/{id}/refunds` | Amount, currency, actual refund date, method, payer, reason, reference, original evidence ID and optional linked payment ID. The link identifies a payment on the same reservation. |

Reference, notes and reason are trimmed before comparison. A null optional text field remains distinct from an empty string. A matching replay returns HTTP 201 with the same record ID and the current representation. A changed field returns HTTP 409 `idempotency_conflict`. The same conflict is returned if the specific filtered unique index rejects an insert. New requests still require normal financial validation.

Authentication and write authorization run before a replay can return a record. Lookup is under the reservation financial lock. The movement, key, payment status and creation audit commit together. A pre-commit failure rolls them back, allowing retry with the same key. Later evidence uploaded through the attachment endpoint is identified by the attachment audit and is separate from the original request. Attachment audits written before E.4 did not identify the entry and cannot always establish that provenance.

**Cancellation.** The authorized replay of the original cancellation returns HTTP 200 with the original cancellation ID, including with the version used before that cancellation. A stale first cancellation remains subject to optimistic concurrency. The approved response for divergent material content is HTTP 409 `idempotency_conflict`. Comparison uses the trimmed reason, initiator, retained fee, actual platform fees, release decision, effective release date and acknowledged warnings. Warnings are compared as a case-sensitive set after trimming, without blank entries. The release date is normalized using the original cancellation business date, with the same stay boundaries as creation. Authorization precedes comparison. A first cancellation with an obsolete version returns HTTP 409 `availability_stale`.

New cancellations retain the release decision and normalized warnings in their existing audit entry. Records created before this change use their stored effective release date and any cancellation status history. Migrated cancellation rows use their original reason and retained fee, and the effective release outcome when comparing a retry. The migration's placeholder initiator and missing fees, original release decision and warnings are not treated as historical facts. Replays never backfill or modify any of those records.

## Closed periods

Stay economic dates determine whether cancellation, entitlement changes or unsupported stay extensions would affect protected revenue. A cancellation spanning a closed and open month is rejected as a whole. Payment and settlement refund posting use the actual cash date, even when the stay economics are already closed. Eligible open cash movements append once and preserve economic revenue, the original commission and the Owner share before charges.

New cash entries dated in a closed month return HTTP 409 `financial_period_closed`. Payment reversal checks the original cash date. Correction checks both the original and replacement dates. Equivalent authorized replay remains available after closure. Evidence attachment can update evidence metadata without changing historical amounts. Settlement refunds are capped at the existing refund payable. Revenue-affecting refunds, refund reversal, adjustments, monthly closure generation and settlement processing are outside E.5.

## Financial summary and cancellation rules

The summary exposes original gross, original platform fees, original economic net and `originalCommissionAmount` alongside current economic net (`currentNetPlatformRevenue`), current commission (`commissionAmount`) and `ownerShareBeforeCharges`. Cancellation economics use the captured rate and stay fixed across cash settlement refunds. Unknown entitlement returns a verification indicator and null balances. The original 6.5-A direct-net convention was superseded by the E.6 finalization clarification below.

A new cancellation requires a nonblank reason and explicit valid initiator. A Pending cancellation with a positive retained fee and no captured rate returns 409 `cancellation_commission_snapshot_required`. Actual fees above the retained amount return 409 `cancellation_platform_fees_exceed_revenue`. Replay responses retain the E.4 contract.

## E.6 finalization API behavior

Direct-net no longer treats stored economic net as guest entitlement. Unknown gross, fees, guest due, outstanding balance and refund payable serialize as null. Existing keyed movements can be replayed without new writes. A new payment, a settlement refund or a correction that increases cash requires known entitlement and otherwise returns 409 `financial_entitlement_unknown`. An eligible cancellation establishes entitlement through the retained fee. Reversal and non-increasing correction can proceed independently when the original, period and refund guards allow them.

Correction and reversal preserve effective receipts sufficient to cover the recorded refunds. A fall below the refund total returns 409 `payment_would_invalidate_refunds`. An active refund explicitly linked to the payment blocks either change with 409 `payment_linked_to_refund`. This V1 restriction is owner-approved: no replacement is created, the original payment and refund are preserved, the refund-to-payment relationship is unchanged, and controlled refund reassignment is a Phase 7 limitation. An amount-increasing correction is capped by the remaining balance. Closed-period rules still apply.

Refunded requires positive effective payments fully matched by effective refunds. PartiallyRefunded means that a positive refund is below effective payments, including after the refund obligation is fully settled. A known zero entitlement with no movements is Paid.

## PlatformPayout intent

`POST /reservations/{id}/payments` accepts an optional `intent` for `PlatformPayout`:

| Field | Value |
| --- | --- |
| `intent` | `NewGuestReceipt` or `ExistingFundsTransfer` |

A new `PlatformPayout` request must declare `NewGuestReceipt`. The amount then follows all existing payment validations: positive amount, MAD, method and receiver, actual cash date, open cash period, known guest entitlement, outstanding balance, evidence and idempotency. `ExistingFundsTransfer` is rejected because the receipt endpoint does not record a transfer ledger. A missing intent returns 400 `payment_intent_required`; an unsupported value returns 400 `payment_intent_invalid`; a transfer returns 409 `financial_transfer_not_supported`. A transfer declaration on another payment method is also rejected with 409 `financial_transfer_not_supported`.

The intent is validated at request time and is not stored. Historical PlatformPayout payments created before this contract have no recorded intent. An authorized equivalent replay of such a payment remains valid with or without `NewGuestReceipt`; replaying it with `ExistingFundsTransfer` returns 409 `idempotency_conflict`. A new explicitly declared receipt replays with the original result. A failed request does not consume its idempotency key, so an authorized retry with the same key and `NewGuestReceipt` can succeed.

Correction and replacement requests apply the same rule when the replacement method is `PlatformPayout`. Correcting a `PlatformPayout` payment to another method does not require an intent. The declaration remains a submitter assertion; V1 does not independently reconcile external platform transactions or detect every misclassified receipt. A transfer ledger and external reconciliation remain Phase 7.

Checkpoint 6.5.2-E.7 re-verified this contract in the complete 171/171 SQL regression without changing the DTO, schema or error codes. The intent is validated at request time only: payment-content idempotency compares amount, currency, date, method, receiver, reference, notes and original evidence; a transfer intent on replay is rejected as a conflict; no durable historical intent column exists or is inferred.

## 6.5.6-R.3 recovery and reconciliation API

The Recovery & Reconciliation API is implemented under the approved contract. Base route: `/api/v1/organizations/{organizationId}/reservations/{reservationId}/financial-operations`. Every response, including errors, uses `Cache-Control: no-store`.

- `POST /financial-operations` prepares a durable operation from `{clientRequestId, observedContext, kind, intent}` and returns `201` plus `Location` on new preparation, or `200` on an equivalent repeat including terminal state.
- `POST /financial-operations/{operationId}/execute` executes the prepared intent by explicit deliberate confirmation and returns the durable receipt.
- `GET /financial-operations/{operationId}` returns the authoritative status; `includeIntent=true` returns the minimal typed intent only to the initiating Manager while Prepared.
- `GET /financial-operations?limit&before` returns reservation-scoped discovery with the always-included active entry and bounded terminal history plus an opaque cursor.
- `POST /financial-operations/{operationId}/abandon` abandons a Prepared operation after the server proved no committed mutation exists.

The intent uses the `kind` discriminator (`RecordPayment`, `RecordRefund`, `CancelReservation`, `CorrectPayment`, `ReversePayment`) selecting a dedicated validated DTO with exactly the approved fields; no body tenant or actor is accepted. Status and discovery carry typed results and the bounded redacted projections described in the [R.3 record](PHASE_06_5_6_R3_RECOVERY_API.md). Runtime verification and the Angular recovery client remain pending.

## Checkpoint 6.5.3 frontend contract

## Checkpoint 6.5.5 frontend refund contract

The refund UI uses `GET .../refunds?page&size`, `POST .../refunds` with exact `RefundWrite` fields, and `POST|GET .../refunds/{id}/evidence`. One idempotency key is generated per logical refund and preserved after an ambiguous response; changed material content is blocked until the original is retried or explicitly discarded. No refund preview, reversal, correction, reassignment or allocation endpoint exists, and no such endpoint was invented. See [refund management](RESERVATION_REFUNDS.md).

## Checkpoint 6.5.4 frontend cancellation contract

The cancellation UI uses `POST .../reservations/{id}/cancel` with exact `version`, `reason`, `initiator`, `retainedFee`, `actualPlatformFees`, `releaseRemainingNights`, `releaseDate` and `acknowledgedWarnings` fields, plus `GET .../cancellation` and `GET .../lifecycle` for authoritative outcome and eligibility. The body keeps the current base64 rowversion; a stale token is shown as `availability_stale` and is never silently refreshed. A divergent replay is reported as `idempotency_conflict` without creating a second cancellation. No cancellation preview endpoint or idempotency header exists, so pre-submit amounts are labelled estimates. See [cancellation management](RESERVATION_CANCELLATIONS.md).

The payment UI consumes only these accepted routes: `GET .../financial-summary`, `GET .../payments?page&size`, `POST .../payments`, `POST .../payments/{id}/reverse`, `POST .../payments/{id}/correct`, and `POST|GET .../payments/{id}/evidence`. `PaymentWrite` keeps `currency: 'MAD'`, exact numeric enum values and the optional `intent`, `evidenceFileId` and `idempotencyKey` fields. The frontend starts every new logical payment with a fresh key, preserves it across an ambiguous retry, sends the same key with unchanged content and never creates a replacement key silently. Correction carries `paymentId`, `replacement` and `reason` in a single atomic request; no separate reversal-plus-create sequence is used. Null summary fields remain null in the DTO and render as localized unknown values. See [payment management](RESERVATION_PAYMENTS.md) and the [financial UI record](RESERVATION_FINANCIAL_UI.md).

## Mandatory preparation cutover (R.4.1)

Fresh legacy payment, refund, cancellation, correction and reversal requests now return **409 `financial_preparation_required`** from the shared mutation services, after authorization and replay resolution. Authorized equivalent keyed payment/refund and versioned cancellation replays are preserved; divergent replays still conflict. New operations must be prepared through `POST .../financial-operations` and explicitly executed by operation ID. Reads, evidence endpoints and nonfinancial lifecycle routes are unaffected. See [R.4.1 cutover](PHASE_06_5_6_R4_1_MANDATORY_PREPARATION_CUTOVER.md).

R.6 consolidated final API acceptance: durable preparation is mandatory for all five fresh mutations, historical equivalent replays are preserved, and runtime acceptance is outstanding. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).

6.5.9 closed the financial module for development acceptance with the final matrix, verified reference journey, remaining runtime verification and production-readiness blockers. See [6.5.9 final acceptance](PHASE_06_5_9_FINAL_FINANCIAL_ACCEPTANCE.md) and [technical debt](TECHNICAL_DEBT.md).
