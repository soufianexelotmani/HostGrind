# Check-in and check-out

This document covers normal and operational check-in and check-out behavior from Checkpoint 6.4. See [reservation lifecycle](RESERVATION_LIFECYCLE.md) for the state machine and [stay modifications](STAY_MODIFICATIONS.md) for extension and early checkout.

## Check-in rules

- Reservation must be `Confirmed`.
- Reservation must belong to the authorized organization and property.
- Property must be `Active` and not `Maintenance` or `Unavailable`.
- Actual arrival date must be within `[CheckInDate, CheckOutDate)`.
- Rowversion must be current.
- The reservation must not be cancelled or declared NoShow.
- Duplicate check-in is rejected.

Property readiness:

- `Cleaning` or `NeedsCleaning` produces `property_cleaning` and requires explicit Manager acknowledgement. The operational status is preserved; the property is not marked Ready and no cleaning task is created.
- `Maintenance`, `Unavailable`, `Inactive` or `Archived` rejects check-in.

## Timestamps

- Actual timestamps are persisted in UTC and displayed in Africa/Casablanca.
- The default arrival timestamp is the current server time.
- Manual timestamps require justification, must not be in the future, and are validated server-side.
- Both effective and recording timestamps are stored, along with the acting user.
- `ActualCheckOutAt` must not precede `ActualCheckInAt`.

## Late check-in

Arrival during the reserved period is allowed. The original contractual check-in date is preserved. Missed nights are not removed, released or repriced and commission is not recalculated. If arrival is on or after the contractual checkout date, ordinary check-in is rejected and an authorized workflow is required.

## Check-out rules

- Reservation must be `CheckedIn`.
- `ActualCheckInAt` must be recorded.
- Actual departure timestamp is validated for chronology.
- Rowversion must be current.
- Contractual dates, accepted prices, commission snapshot and financial records are preserved.
- The default departure timestamp is the current server time; justified manual entry is allowed.

## Unpaid balance

Checkout does not require full payment. When `PaymentStatus` is not `Paid`, the `payment_balance_unverified` warning is shown and explicit acknowledgement is required. Payment records and `PaymentStatus` are preserved; no automatic settlement, refund or payment status change occurs. If a reliable balance cannot be calculated, an unknown/unavailable state is shown rather than a fabricated zero.

## Late checkout

Departure after the contractual checkout date records the actual departure timestamp, shows `overdue_stay`, and requires acknowledgement. Contractual dates, prices and commission are preserved. No nights, charges or extensions are created automatically. If another reservation or block overlaps the overstay period, `overstay_schedule_conflict` is surfaced without rewriting either reservation. Contractual availability remains authoritative for future bookability.

## Cleaning integration

Successful checkout produces durable, idempotent audit and status history evidence that Phase 8 can consume. No cleaning task, assignment or operational status change is created automatically. Duplicate checkout requests do not create duplicate events.

## Operational warnings summary

| Code | Meaning | Acknowledgement |
| --- | --- | --- |
| `property_cleaning` | Property needs or is undergoing cleaning | Required before check-in |
| `property_check_in_unavailable` | Property cannot accept check-in | Blocks check-in |
| `payment_balance_unverified` | Outstanding or unverified balance | Required before checkout |
| `overdue_stay` | Departure after contractual checkout | Required before checkout |
| `overstay_schedule_conflict` | Overstay overlaps another interval | Surfaced, not blocking |

## Screenshots

- [Check-in](screenshots/phase64-check-in.png)
- Cleaning-warning, check-out and unpaid-balance captures are covered by the lifecycle browser scenario when the property and payment fixtures support them.