# Reservation lifecycle API

Routes are scoped to `/api/v1/organizations/{organizationId}/reservations/{id}`. The existing Manager membership and property checks apply. All responses use the reservation controller's `no-store` policy. Mutations take the current base64 rowversion from reservation detail and return HTTP 204 on success.

| Route | Request and role |
| --- | --- |
| `GET /lifecycle` | Server-provided action eligibility, warnings, Casablanca business date, actual timestamps, and release metadata. |
| `GET /lifecycle/history` | Paginated status history with actors and effective and recorded times. The existing pricing history stays at `/history`. |
| `POST /confirm` | Version. Rechecks availability, capacity, accepted prices and effective commission. |
| `POST /expire` | Version and explanation. Records PendingExpired and preserves payments. |
| `POST /check-in`, `POST /check-out` | Version, optional actual timestamp and manual timestamp justification, and acknowledgement codes. |
| `POST /no-show` | Version, reason, explicit retain/release choice, and release date when releasing. |
| `POST /early-checkout` | Departure payload plus reason, retain/release choice, and release date when releasing. |
| `POST /release` | Version, reason and first released night for an eligible terminal reservation. |
| `POST /extension-preview` | Proposed checkout date. Direct reservations use the existing property quote engine. |
| `POST /extend` | Version, proposed checkout, reason, explicit acceptance, additional nightly prices, and incremental amount or fees where the pricing basis requires them. |

Date-only boundaries are half-open and use Africa/Casablanca. Use explicit offsets for manually recorded timestamps. A release boundary can start today or later within the remaining stay. Its effect is represented by the existing availability predicate. A post-stay NoShow has no releasable nights.

The current extension writer rejects an original stay intersecting a closed period or containing persisted financial nightly allocations. Its reservation-level aggregate calculation does not currently establish that appending nights in those cases preserves protected amounts. This is a supported typed-conflict path under the approved policy. No financial adjustments are generated. [Approved decisions](PHASE_06_4_SPEC.md#approved-continuation-decisions)
