# Checkpoint 6.5.1 — Financial Concurrency & Idempotency

## Starting baseline

474cac38fa819dd7fbd2c71fc7ba4693933e4022 (Checkpoint 6.4). 11 migrations applied after 6.5 backend work.

## Concurrency audit findings

- `PaymentManagement.CreateAsync` and `RefundManagement.CreateAsync` previously performed balance checks and inserts without a transaction or lock, allowing concurrent overpayment/excessive refund.
- `CancellationManagement.CancelAsync` already used the shared property lock via `AvailabilityTransactions`.

## Implemented protections

- Reservation-level exclusive lock via `AuthenticationRepository.LockResourceAsync("reservation-financial:" + id)` (sp_getapplock, transaction-owned).
- `PaymentManagement.CreateAsync` and `RefundManagement.CreateAsync` now wrap balance check + insert + status recomputation in a transaction with the reservation lock.
- Idempotency key support added to `ReservationPayment` and `ReservationRefund` (nullable `IdempotencyKey` column, additive migration `FinancialIdempotencyKey`).
- `PaymentWrite` and `RefundWrite` DTOs accept optional `IdempotencyKey`.
- Idempotency check performed inside the lock: same key + same amount returns existing; same key + different amount returns 409 `idempotency_conflict`.

## Lock acquisition order

1. Property lock (for cancellation, via AvailabilityTransactions).
2. Reservation-financial lock (for payment/refund).
No nested acquisition of both; deterministic single lock per operation.

## Idempotency contract

- Key is tenant-scoped (queries filter by ReservationId which is tenant-scoped).
- Replaying with same key and same amount returns the existing record (201).
- Replaying with same key and different amount returns 409 `idempotency_conflict`.
- Failed transactions do not create idempotency records (key only persisted on successful commit).

## New tests

- `FinancialConcurrentPaymentsCompeteForBalance`: two concurrent payments, one succeeds, one rejected; final 75/25.
- `FinancialIdempotencyPaymentRetryNoDuplicate`: retry with same key returns existing; reuse with different amount → 409.

## Verification results

- Backend build: 0 warnings, 0 errors.
- SQL suite: **109/109 passed, 0 skipped** (5 m 21 s).
- Migrations: 12 applied (added `FinancialIdempotencyKey`).
- EF: no pending model changes.

## Remaining limitations

- Idempotency only on payments and refunds; cancellation idempotency not yet implemented.
- No refund concurrency test yet (payment concurrency verified).
- Closed-period protection for financial mutations not yet verified by tests.
- Angular financial UI completion, E2E, docs, screenshots, performance deferred to 6.5.2+.
## Checkpoint 6.5.2-E.3 locking verification

New financial lock contract for creation, refund, reversal, correction, cancellation, financial evidence, confirmation and reservation revision/extension. All take a transaction-owned lock keyed by reservation ID. A property lock, where required, precedes the financial lock. Financial-only payments on different reservations, including on a shared property, use independent keys. An action requiring availability still waits for the shared property lock.

The production financial wait remains 10 seconds and is configurable under `Availability:FinancialLockTimeoutMilliseconds`. SQL lock timeout returns 503 `financial_lock_timeout`. Cancellation and deadlock return distinct typed responses if SQL reports them and the request itself is still active. Financial writes and their audits commit together.

See the [current backend acceptance report](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e3-financial-locking) for the E.3 transaction tests. The historical 6.5.1 results and limitations above describe that earlier checkpoint.

## Checkpoint 6.5.2-E.4 replay contract

See the [financial API contract](RESERVATION_FINANCIAL_API.md) for the current scope and full material field list. The earlier amount-only comparison described the initial implementation. Keyed writes and replays use the same reservation financial lock. Authorization precedes disclosure. The transaction holds the financial movement, key, status and audit through commit or rollback. Cancellation replay now follows property authorization and acquisition of the property and reservation locks. The approved response for conflicting cancellation replay is HTTP 409 `idempotency_conflict`.
