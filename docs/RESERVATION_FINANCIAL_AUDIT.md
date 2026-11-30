# Reservation financial audit (Checkpoint 6.5-A)

## Existing entities inspected

- `Reservation` (booking): contractual amounts, revenue mode, commission snapshot/amount, payment status, nights.
- `ReservationPayment` (booking): Id, OrganizationId, ReservationId, Amount, PaidOn, Receiver (SettlementParty), Method (PaymentMethod), Reference. Missing: recorded timestamp, recorded-by user, currency, notes, evidence link, reversal/correction linkage, rowversion.
- `ReservationCancellation` (booking): Id, OrganizationId, ReservationId, Reason, CancelledAt, RetainedFee. Missing: initiator, recorded timestamp, acting user, platform fees, net cancellation revenue, commission, balance/refund payable, availability release metadata.
- `ReservationRefund` (booking): Id, OrganizationId, ReservationId, PaymentId?, Amount, RefundedOn, Payer (SettlementParty), Reference. Missing: method, reason, recorded timestamp, acting user, evidence, correction linkage, funds source semantics.
- `ReservationNight` (booking): nightly net/commission/rate (protected financial history).
- `ReservationStatusHistory`, `ReservationPriceRevision`, `CommissionRateHistory`.
- `MonthlyClosure`, `MonthlyClosureLine`, `FinancialTransaction`, `FinancialAdjustment`, `CommissionAdjustment`, `OwnerPayout`.
- `StoredFile`, `AuditLog`.

## Existing enums

- `PaymentStatus`: Unpaid, PartiallyPaid, Paid, PartiallyRefunded, Refunded.
- `SettlementParty`: Manager, Owner, Guest, Platform, Vendor.
- `PaymentMethod`: Cash, BankTransfer, Card, Other. **Missing PlatformPayout** (add per approved decision 3).

## Existing financial formula

NetPlatformRevenue = GrossAmount - PlatformFees (for gross modes). ManagerCommission = NetPlatformRevenue × CommissionRateSnapshot / 100. OwnerShareBeforeCharges = NetPlatformRevenue - ManagerCommission. Direct-net preserves mode and does not invent gross/fees.

## Gaps identified

1. `ReservationPayment` lacks recorded timestamp, recorded-by, currency, notes, evidence, reversal/correction linkage, rowversion.
2. `ReservationCancellation` lacks initiator, recorded timestamp, acting user, platform fees, net cancellation revenue, commission, balance/refund payable, release metadata.
3. `ReservationRefund` lacks method, reason, recorded timestamp, acting user, evidence, correction linkage, funds source.
4. `PaymentMethod` lacks `PlatformPayout`.
5. No reservation-level financial summary DTO.
6. No payment reversal/replacement workflow.
7. No cancellation eligibility in `ReservationLifecycleRules` (general cancellation not yet a lifecycle action).
8. `ReservationCancellation` has no rowversion.
9. `ReservationRefund` has no rowversion.

## Approved additional decisions (resolved during 6.5-A)

1. Commission treatment for a cancelled Pending reservation with a retained fee but no commission snapshot: reject the retained-fee cancellation branch; do not silently confirm the reservation.
2. Guest-facing balance semantics for direct-net reservations: treat the stored net amount as the guest amount due; do not invent gross/fees.
3. Distinction between guest payments, platform-held funds and platform payout transfers: record recipient category only; no transfer workflow in 6.5.
4. Refund allocation across multiple payments and multiple funds recipients: refunds are reservation-level, not tied to a single payment; optional PaymentId link.
5. Payment eligibility for Cancelled, NoShow and expired Pending reservations: payments allowed only for Pending/Confirmed/CheckedIn/CheckedOut.
6. Revenue-affecting refund eligibility, reasons and entitlement adjustment mechanism: deferred to Phase 7; 6.5 records refunds as cash settlement only.
7. Cancellation revenue recognition and nightly allocation: preserve historical nights; no new allocation engine.
8. Revenue-affecting refund recognition across financial periods: deferred to Phase 7.
9. Treatment of cancellation platform fees exceeding retained revenue: reject the cancellation with a typed business conflict.
10. Refund correction and reversal semantics: reuse payment reversal policy; no separate refund reversal in 6.5.
11. Payment status precedence for zero entitlement, unknown balances and partially refunded reservations: unknown balance => Unpaid with verification indicator; zero entitlement => Paid.
12. New cash movements after the relevant stay revenue period has closed: allow new cash movements in open periods; reject rewriting closed history.

## Unresolved business decisions (require clarification) (none remaining)

1. Commission treatment for a cancelled Pending reservation with a retained fee but no commission snapshot.
2. Guest-facing balance semantics for direct-net reservations (amount is net, not gross).
3. Distinction between guest payments, platform-held funds and platform payout transfers.
4. Refund allocation across multiple payments and multiple funds recipients.
5. Payment eligibility for Cancelled, NoShow and expired Pending reservations.
6. Revenue-affecting refund eligibility, reasons and entitlement adjustment mechanism.
7. Cancellation revenue recognition and nightly allocation.
8. Revenue-affecting refund recognition across financial periods.
9. Treatment of cancellation platform fees exceeding retained revenue.
10. Refund correction and reversal semantics.
11. Payment status precedence for zero entitlement, unknown balances and partially refunded reservations.
12. New cash movements after the relevant stay revenue period has closed.

## Implementation plan

Milestone 6.5-B begins with schema extensions (additive migration), payment service, controller, DTOs, validation, and tests. Cancellation (6.5-C) and refunds (6.5-D) follow. Angular integration (6.5-F) after backend stability. Closed-period and concurrency protections preserved.