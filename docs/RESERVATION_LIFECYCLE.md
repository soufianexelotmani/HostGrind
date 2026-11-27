# Reservation lifecycle

This document describes the operational reservation lifecycle implemented in Checkpoint 6.4. The authoritative state machine is centralized in `ReservationLifecycleRules`; backend transitions are executed by `ReservationLifecycle`. See also [check-in and check-out](CHECK_IN_CHECK_OUT.md), [stay modifications](STAY_MODIFICATIONS.md) and [lifecycle API notes](RESERVATION_LIFECYCLE_API.md).

## Approved state machine

Normal lifecycle:

`Pending -> Confirmed -> CheckedIn -> CheckedOut`

Terminal statuses:

- `Cancelled` (includes manual Pending expiration with reason `PendingExpired`)
- `NoShow`

Approved transitions:

| Current status | Action | Result |
| --- | --- | --- |
| Pending | Confirm | Confirmed |
| Pending | Expire | Cancelled |
| Confirmed | Check in | CheckedIn |
| Confirmed | Declare NoShow | NoShow |
| CheckedIn | Check out | CheckedOut |
| CheckedIn | Extend stay | CheckedIn |
| CheckedIn | Early checkout | CheckedOut |
| NoShow / CheckedOut | Release nights | same status |

Stay extension and early checkout are business actions, not new statuses. Historical reservation entry remains a separate authorized workflow and is not a lifecycle transition. No generic status mutation endpoint exists.

## Eligibility and warnings

Eligibility is provided by `GET /lifecycle` and enforced server-side. The backend derives the Africa/Casablanca business date from the server clock. Owners are read-only; Managers may act only on authorized reservations in their organization. Owners may read lifecycle eligibility and history for assigned properties.

Warning codes:

- `property_cleaning` — property is `Cleaning` or `NeedsCleaning`; explicit acknowledgement required before check-in.
- `property_check_in_unavailable` — property is inactive, archived, maintenance or unavailable.
- `payment_balance_unverified` — payment status is not `Paid`; checkout is still allowed.
- `overdue_stay` — actual departure is after the contractual checkout date.
- `overstay_schedule_conflict` — another reservation or block overlaps the overstay period.
- `existing_payments_preserved` — a Pending reservation already has payment records.

## Confirmation

`Pending -> Confirmed` revalidates availability, capacity and bookability, validates accepted nightly prices and resolves the effective commission rate from the Casablanca confirmation date. No payment is required. The reservation's own Pending hold is excluded from conflict detection. Accepted nightly prices and the revenue input mode are preserved; prices are not recalculated. The commission rate snapshot is persisted exactly once. Only Active properties are eligible.

## Pending expiration

`Pending -> Cancelled` uses reason `PendingExpired`. A Manager supplies a mandatory reason and explicit confirmation. The applicable Pending hold is released atomically under the shared property lock. The reservation, guest and pricing history are preserved; payment records remain unchanged with an `existing_payments_preserved` warning. No automatic expiry, refunds or financial transactions are created. Repeated requests cannot produce duplicate history or release records.

## Check-in

`Confirmed -> CheckedIn` records the actual arrival timestamp. The default is the current server time; a manually entered timestamp requires justification and must not be in the future. The actual arrival date must fall within `[CheckInDate, CheckOutDate)`. Check-in does not imply payment and does not change `PaymentStatus`. Late arrival within the reserved period is allowed and preserves the contractual check-in date; missed nights are not removed or released. Arrival on or after the contractual checkout date is rejected.

## NoShow

`Confirmed -> NoShow` is Manager-initiated and available from the contractual arrival date. It requires a mandatory reason and an explicit release decision. The Manager chooses to retain or release remaining nights starting today in Casablanca or on a later eligible date before contractual checkout. Contractual dates, accepted prices, financial allocations, commission snapshot and payments are preserved. No actual arrival or departure timestamp is fabricated. A NoShow after contractual checkout requires a reason and has no releasable nights. Historical nights are protected.

## Availability release

Half-open intervals `[CheckInDate, CheckOutDate)` are used. The release date is the first night that becomes available again and is represented immediately by the existing availability predicate; no background job is required. Release is explicit, validated, and performed atomically under the property lock. A retained hold continues to consume availability without representing physical occupancy. Released nights can be booked after the releasing transaction commits. Contractual dates and financial history remain unchanged.

## Lifecycle history

`ReservationStatusHistory` records transitions and terminal actions, including confirmation, Pending expiration, check-in, check-out, NoShow, early checkout and availability release. Extension records an audit event (`reservation_stay_extended`) and a price revision instead of a misleading status change. History is tenant-scoped, paginated (default 10), and records actor, action code, previous and new status, effective and recorded timestamps, reason, release boundary, warning acknowledgement and manual timestamp justification. History is not editable or deletable.

## Closed financial periods

Extensions are rejected with `financial_period_closed` when the stay intersects a closed monthly period and the model cannot safely append open-period nights without modifying protected history. The original commission rate and protected amounts remain authoritative. No financial adjustment engine is created in this checkpoint.

## Deferred

General Confirmed cancellation, payment management, refunds, cancellation fees, financial settlement, correction workflows, cleaning task generation and Owner portal workflows are deferred to later checkpoints. Corrections to already recorded lifecycle events are not implemented; generic status reversal attempts are rejected.