# HOSTGRID — CHECKPOINT 6.5
# Payments, Cancellations & Refunds — Complete Approved Implementation Specification

Checkpoint 6.4 is officially approved and closed. The approved starting commit is `474cac38fa819dd7fbd2c71fc7ba4693933e4022`.

## Mission

Implement reservation-level payment management, cancellation management, refund recording, financial consistency protection and Angular integration. Reuse existing financial entities and infrastructure. Do not implement online payment processing, gateways, reconciliation, payouts, full accounting or Phase 7 settlement.

## Eighteen approved business decisions

1. Payment recording is manual only.
2. Unlimited partial payments with complete history.
3. Payment methods: Cash, BankTransfer, Card, PlatformPayout, Other (add PlatformPayout to PaymentMethod enum).
4. Record whether Manager, Owner or platform holds the funds.
5. Reject new payments exceeding the outstanding balance.
6. Derive payment status automatically from recorded payments and refunds.
7. Correct confirmed payment records using audited reversal and replacement, never deletion.
8. Payment evidence is optional and private.
9. General cancellation permitted only for Pending and Confirmed.
10. Cancellation reason and initiator mandatory.
11. Manager manually records the actual retained cancellation fee.
12. Cancellation immediately releases eligible remaining nights while preserving historical nights.
13. Refunds are manually recorded after external execution.
14. Multiple partial refunds up to the eligible refundable amount.
15. Cancellation commission uses the original commission rate applied to actual retained net cancellation revenue.
16. Revenue-affecting refunds recalculate eligible net revenue using the original commission rate without rewriting closed history.
17. Closed financial periods remain protected; unsupported corrections deferred to Phase 7.
18. Actual payment and refund dates remain separate from stay revenue recognition dates.

## Scope

Reservation-level financial management only. No online processing, gateways, reconciliation, payouts, full accounting ledger, double-entry, monthly closure management, expense management, general adjustment engine, automated cancellation policies, external sync, Owner financial portal, or Azure deployment.

## Milestones

- 6.5-A Technical audit.
- 6.5-B Payment management.
- 6.5-C Cancellation management.
- 6.5-D Refund management.
- 6.5-E Financial consistency.
- 6.5-F Angular financial integration.
- 6.5-G Final acceptance.

## Key formulas

NetPlatformRevenue = GrossRevenue - PlatformFees
ManagerCommission = NetPlatformRevenue × CommissionRateSnapshot / 100
OwnerShareBeforeCharges = NetPlatformRevenue - ManagerCommission

Balance:
EffectivePayments = sum of valid non-reversed incoming payments
EffectiveRefunds = sum of valid non-reversed executed refunds
NetCashReceived = EffectivePayments - EffectiveRefunds
OutstandingBalance = Max(CurrentGuestAmountDue - NetCashReceived, 0)
RefundPayable = Max(NetCashReceived - CurrentGuestAmountDue, 0)

Cancellation:
CurrentGuestAmountDue = RetainedCancellationFee
NetCancellationRevenue = RetainedCancellationFee - ActualCancellationPlatformFees
CancellationCommission = NetCancellationRevenue × OriginalCommissionRate / 100
OwnerShareBeforeCharges = NetCancellationRevenue - CancellationCommission
OutstandingBalance = Max(CurrentGuestAmountDue - NetCashReceived, 0)
RefundPayable = Max(NetCashReceived - CurrentGuestAmountDue, 0)

Monetary precision: backend decimal, SQL decimal, MAD, two decimals, MidpointRounding.AwayFromZero, no floating point.

## Payment management

Manual recording only. Reuse ReservationPayment. Unlimited partial payments. Methods: Cash, BankTransfer, Card, PlatformPayout, Other. Recipients: Manager, Owner, Platform. Validate existence, authorization, eligibility, positive amount, currency, method, recipient, date, outstanding balance, duplicates, external reference, closed periods, evidence. Reject overpayment. Derive PaymentStatus automatically. Correction via audited reversal + replacement, never deletion. Optional private evidence via StoredFile. Paginated history, typed errors, no physical DELETE.

## Cancellation management

Eligible: Pending, Confirmed. Not: CheckedIn, CheckedOut, NoShow, Cancelled. Reuse lifecycle rules. Mandatory reason + initiator. Manager records actual retained fee. Release eligible remaining nights, preserve historical. Atomic transaction. No automatic refund. NoShow/early-checkout reuse existing workflows.

## Refund management

Manual recording of externally executed refunds. Full/partial/multiple. Distinguish settlement of existing refund payable (no revenue re-reduction) from new revenue-affecting refund (recalculate eligible net revenue using original commission rate). Validate eligibility, limits, funds source, duplicate prevention, closed periods. Preserve payment records. No physical deletion of executed refunds.

## Financial consistency

Centralize calculations. Reuse commission/nightly services. No competing engines. Invariants: effective totals from valid records, refunds <= eligible received, payments <= outstanding, original commission snapshots unchanged, direct-net no double deduction, closed records immutable, no double revenue reduction, cash dates separate from recognition dates.

## Closed-period protection

Never reopen closed periods. Never rewrite closed MonthlyClosure/MonthlyClosureLine/protected nightly allocations/historical commission/transaction history. Typed conflict for unsupported historical preservation.

## Concurrency

Reuse sp_getapplock. Financial-only ops need consistent reservation-level serialization. Deterministic lock order. Rowversion where appropriate. Prevent concurrent overpayment/excessive refunds/duplicate cancellation/etc.

## Idempotency

Inspect existing conventions; use existing if available; otherwise small scoped mechanism. Do not rely on amount+timestamp alone.

## Authorization

Managers within scope; Owners read-only; SuperAdmin existing scoped model. Validate membership, org, reservation, property, owner, file scope.

## Audit & privacy

Audit sensitive financial actions. Exclude credentials, card numbers, document contents, tokens, unnecessary PII.

## Database & migration

Additive migrations only when required. Preserve 9 migrations. No reset. Composite tenant FKs, monetary precision, check constraints, indexes, concurrency tokens. No fabricated legacy values.

## Angular integration

Reuse existing feature structure. Financial summary, payments, refunds, cancellation outcome, history, documents. Lazy-loaded where appropriate. Keep 500 kB budget. Payment form, history+correction, cancellation form with preview, refund form. Calendar cancellation from previews. Accessibility/RTL/dark/mobile.

## Tests

Real SQL Server. Payment: first/multiple/full/rejected overpayment/zero-negative/precision/method/recipient/date/status/manager-owner-platform funds/unknown balance/evidence/cross-tenant/unauthorized/reversal/replacement/duplicate reversal/history/correction-with-refunds/closed-period. Cancellation: pending/confirmed/reject checkedin-checkedout-noshow/duplicate/reason/initiator/zero-partial-full fee/platform fees/snapshot/pending-without-snapshot/outstanding/refund-payable/preserve payments-refunds/no auto refund/release/history/closed/tenant/rollback. Refund: full/partial/multiple/settlement-of-obligation/excessive/no-eligible-funds/preserve payments/status/date/reason/duplicate/source/revenue-affecting/commission/double-reduction/direct-net/closed/unauthorized/cross-tenant/atomic. Concurrency: simultaneous payments/refunds, payment vs cancellation, refund vs reversal, refund vs cancellation, cancellation vs confirmation/checkin/extension, duplicate retry, stale rowversion, rollback, lock timeout, independent concurrency. Angular: summary, unknown balance, payment form validation/limit/recipient, history, reversal/correction, cancellation eligibility/preview, refund validation/payable, warnings, duplicate submission, typed conflicts, refresh, owner action hiding. Playwright: partial + second payment, reject overpayment, history, correction, cancel, released availability, refund payable, partial + remaining refund, final summary, reject excessive, protected conflict, owner rejection, RTL, mobile, dark, keyboard. Preserve existing tests.

## Performance

Measure summary retrieval, paginated payment/refund history, payment/cancellation/refund mutation, calendar refresh after cancellation. Bounded pagination, no-tracking projections, no N+1. No Azure claims.

## Security

Tenant isolation, object-level auth, owner read-only, private evidence auth, file signature/scanner, rate limiting, idempotency, audit, sensitive data exclusion, no unrestricted mutation endpoints, no client-authoritative balances/commission, no secrets, no PWA caching of sensitive data.

## Documentation

Create/update PHASE_06_5_SPEC.md, RESERVATION_FINANCIAL_AUDIT.md, RESERVATION_PAYMENTS.md, RESERVATION_CANCELLATIONS.md, RESERVATION_REFUNDS.md, RESERVATION_FINANCIAL_RULES.md, RESERVATION_FINANCIAL_API.md, RESERVATION_FINANCIAL_UI.md, PHASE_06_RECOVERY.md, PHASE_06_CHECKPOINTS.md, PROGRESS.md, BUSINESS_RULES.md, DATABASE_DESIGN.md, DATABASE.md, ERD.md, SECURITY.md.

## Unresolved business decision safeguards

Before implementing dependent mutations, determine whether authoritative docs already define:
1. Commission treatment for cancelled Pending with retained fee but no snapshot.
2. Guest-facing balance semantics for direct-net.
3. Distinction between guest payments, platform-held funds and platform payout transfers.
4. Refund allocation across multiple payments/recipients.
5. Payment eligibility for Cancelled/NoShow/expired Pending.
6. Revenue-affecting refund eligibility/reasons/entitlement adjustment.
7. Cancellation revenue recognition and nightly allocation.
8. Revenue-affecting refund recognition across periods.
9. Cancellation platform fees exceeding retained revenue.
10. Refund correction/reversal semantics.
11. Payment status precedence for zero entitlement/unknown/partially refunded.
12. New cash movements after stay revenue period closed.

Reuse approved answers; request clarification for genuinely unresolved; continue independent work meanwhile.

## Implementation quality

SOLID, DRY, KISS, YAGNI, DI, async, CancellationToken, FluentValidation, explicit DTOs, typed exceptions, ProblemDetails, structured logging, existing boundaries. Thin controllers. No duplicate calculations. No unnecessary deps.

## Interruption recovery

Update PHASE_06_RECOVERY.md after every milestone.

## Execution permissions

Scoped commands, no sandbox bypass, no DB reset, no security weakening, no destructive git, no push.

## Final acceptance report

Complete report with 36 sections (executive summary through readiness for 6.6).

## Final execution instruction

Start with 6.5-A. Perform audit and identify unresolved semantics before implementing dependent mutations. Continue through B-G using 18 approved decisions. Request clarification only for genuinely unresolved policies, unexpected blockers, or required permissions. Do not stop for routine progress. Do not auto-commit unfinished. Do not create final acceptance commit until explicitly authorized. Do not push. Do not start 6.6. Deliver complete final acceptance report and stop for approval.
## Approved cancellation replay decision

An authorized equivalent cancellation replay returns HTTP 200 with the original result even with the original RowVersion. Divergent normalized material content returns HTTP 409 `idempotency_conflict`. A first cancellation with an obsolete version returns HTTP 409 `availability_stale`. Preserve the original records and use available historical information without backfilling undocumented values. See the [financial API contract](RESERVATION_FINANCIAL_API.md).

## Owner-approved E.6 finalization clarifications

A02 is superseded as to guest entitlement. Direct-net preserves economic net, its captured commission and Owner share before charges. Gross, fees, guest due and both balances remain null when unknown. Supported workflows can establish entitlement independently, such as the retained fee entered at cancellation. No new entitlement input or historical backfill is authorized.

A11 and S06 use the following precedence for known entitlement: positive payments exactly matched by refunds yield Refunded, a positive refund below effective payments yields PartiallyRefunded, and otherwise net cash against entitlement yields Paid, PartiallyPaid or Unpaid. Zero entitlement and no movements yields Paid. Unknown entitlement yields Unpaid with the verification indicator.

### Owner-approved E.6 final closure decisions

**S07 linked-refund protection.** A payment with an active explicitly linked refund cannot be reversed or corrected through replacement in V1. Reject with 409 `payment_linked_to_refund`. Preserve the original payment, refund, link, amounts, payment status, rowversion and audit records. Do not create a replacement, partially reverse, or automatically reassign refunds. Corrections without an explicitly linked active refund remain eligible when financial, authorization, concurrency and closed-period rules are satisfied. Controlled refund reassignment is deferred to Phase 7 and is not implemented functionality.

**PlatformPayout intent.** New PlatformPayout payment requests must declare `intent: NewGuestReceipt` or `ExistingFundsTransfer`. `NewGuestReceipt` proceeds through all existing validations. `ExistingFundsTransfer` is rejected on the guest receipt endpoint with 409 `financial_transfer_not_supported`; missing intent returns 400 `payment_intent_required`; invalid values return 400 `payment_intent_invalid`. Historical PlatformPayout records without a stored intent remain replayable with the original result; a divergent transfer declaration on replay returns 409 `idempotency_conflict`. The intent is validated at request time and not persisted. Correction and replacement apply the same rule when the replacement method is PlatformPayout. Other payment methods remain compatible. The declaration is a user assertion; external reconciliation and the transfer ledger remain Phase 7.
