# Stay modifications

This document covers CheckedIn stay extension and early checkout from Checkpoint 6.4. See [reservation lifecycle](RESERVATION_LIFECYCLE.md) and [check-in and check-out](CHECK_IN_CHECK_OUT.md).

## Stay extension

Only `CheckedIn` reservations are eligible. Extension uses a dedicated action, not the general reservation update endpoint.

Rules:

- New checkout date must be later than the current checkout date and within a 366-night stay.
- Property must be `Active`.
- Additional nights are revalidated for availability and capacity.
- Overlaps with other reservations are rejected (`booking_conflict`).
- Overlaps with calendar blocks are rejected (`calendar_block_conflict`).
- Rowversion must be current.
- Original accepted nightly prices are preserved.
- Original commission rate snapshot is preserved.
- Prices for added nights must be explicitly accepted.
- Direct reservations use the property pricing engine for proposed additional prices.
- External (Airbnb/Booking.com) and direct-net reservations require an explicitly entered incremental amount and, where applicable, incremental platform fees matching the accepted additional prices.
- The extension appends a new price revision; historical nights are not recalculated.
- The commission amount is recalculated at reservation level using the original rate; closed financial history is not rewritten.

## Closed financial periods

A stay may cross calendar months and contain nights in a closed financial period. The extension writer first protects the existing stay dates as historical. If the reservation has persisted nightly allocations, a missing or null commission snapshot, or a closed-period intersection that cannot be safely appended to, the operation is rejected with `reservation_extension_financial_history_protected` or `financial_period_closed`. No financial adjustment engine is created in this checkpoint; Phase 7 handles recognition and settlement.

## Early checkout

Only `CheckedIn` reservations are eligible. The actual departure occurs before the contractual checkout date.

Rules:

- Actual departure timestamp is recorded and validated for chronology.
- A mandatory reason is required.
- The Manager chooses whether to retain or release remaining nights.
- If releasing, a validated release date is required; the release date must be today in Casablanca or later and before contractual checkout.
- Contractual dates, accepted prices, financial allocations, commission snapshot and payments are preserved.
- The reservation transitions to `CheckedOut`.
- Early checkout and any selected release commit atomically.
- No automatic night removal, amount reduction, refund, commission recalculation or property readiness change occurs.

## Retained hold versus released nights

- Retained hold: the property continues to show as held through contractual checkout; the released boundary remains null.
- Released nights: the effective availability boundary becomes the release date; the calendar reflects the new availability immediately after commit.
- A retained hold may consume availability without representing physical occupancy.
- Released nights can be booked by a waiting reservation after the releasing transaction commits.

## Concurrency

- Two concurrent extensions cannot append duplicate nights.
- An extension and a competing reservation or calendar block cannot both claim overlapping nights.
- Early checkout and extension cannot create an inconsistent final state; exactly one succeeds and the other returns `availability_stale`.
- Failed extensions roll back all price revisions, nightly rows and status changes.

## Screenshots

- [Stay extension](screenshots/phase64-stay-extension.png)
- [Early checkout](screenshots/phase64-early-checkout.png)