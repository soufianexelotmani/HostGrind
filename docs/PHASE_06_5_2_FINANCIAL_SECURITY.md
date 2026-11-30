# Checkpoint 6.5.2 — Financial Security, Closed Periods & Backend Acceptance

## Starting baseline
474cac38fa819dd7fbd2c71fc7ba4693933e4022 (Checkpoint 6.4). 13 migrations applied.

## Closed-period audit findings

Closed-period guards existed in PropertyAvailability (bookings) and PropertyConfigurationService (commission changes). Financial services (PaymentManagement, CancellationManagement, RefundManagement) had no closed-period checks.

## Implemented closed-period protections

- CancellationManagement.CancelAsync now checks `portfolio.HasClosedPeriodAsync(property, stayPeriod)`. If the stay period intersects a closed monthly closure, cancellation is rejected with `financial_period_closed` (409). Cancellation changes retained entitlement/recognized revenue, so it cannot proceed on closed periods.
- Payments: a reservation with closed economic history can receive an eligible payment dated in an open cash month. The actual payment date is checked inside the financial transaction.
- Refunds: settlement of an existing refund obligation is allowed in an open cash month. The actual refund date is checked inside the financial transaction. Revenue-affecting refunds and refund reversal remain deferred to Phase 7.

## Financial authorization matrix

| Operation | Manager (authorized org/property) | Owner | Super Admin |
| --- | --- | --- | --- |
| View financial summary | Yes | Read-only (assigned properties) | Scoped |
| Record payment | Yes | No | Scoped |
| Reverse payment | Yes | No | Scoped |
| Correct payment | Yes | No | Scoped |
| Record refund | Yes | No | Scoped |
| Cancel reservation | Yes | No | Scoped |
| Upload payment/refund evidence | Yes | No | Scoped |
| Download payment/refund evidence | Yes | Read-only (assigned properties) | Scoped |

Authorization enforced via PortfolioAccess.EnsureBookingManager() and property scope checks in each service.

## Tenant isolation

All financial queries filter by OrganizationId (ITenantEntity). Composite tenant foreign keys on ReservationPayment, ReservationCancellation, ReservationRefund. Cross-tenant access rejected by PortfolioAccess.

## Private evidence security

Financial evidence is optional: payments and refunds remain valid without it. It is scoped to the organization and reservation and cannot be reused across unrelated reservations or tenants.

- `PaymentWrite`/`RefundWrite` accept an optional `EvidenceFileId`. Payment creation, payment correction and refund creation validate that the referenced file is in the same tenant, not archived, readable under the scan policy and not already attached to another payment or refund. Failures return `financial_evidence_invalid` (400), `financial_evidence_unreadable` (422) or `financial_evidence_reused` (409).
- Dedicated endpoints attach and download evidence: `POST|GET /api/v1/organizations/{organizationId}/reservations/{id}/payments/{paymentId}/evidence` and the equivalent `refunds/{refundId}/evidence` route. POST accepts multipart field `file`; GET streams the private PDF with `Cache-Control: private, no-store` and `X-Content-Type-Options: nosniff`.
- Uploads reuse the existing `StoredFile`, `IFileStorageService`, `IFileScanner` and `ReservationEvidence` staging policy. Extension, `%PDF-` signature, `PropertyStorage:DocumentBytes`, scanner status and quarantine rules are enforced before metadata is committed. Storage keys and physical paths never appear in API responses.
- Managers upload and download within their organization. Owners may download evidence only for reservations on their own properties. Owners cannot upload or modify evidence; another Owner in the same organization receives 404 and a foreign-tenant manager is rejected before the handler.
- Evidence attaches only when the payment/refund has no evidence yet. Reversed payments/refunds and duplicate attachments return 409 (`payment_already_reversed`, `refund_already_reversed`, `financial_evidence_already_attached`). Original evidence remains attached to reversed/corrected records, so history is preserved.
- Attaching evidence never changes payment/refund amounts, commission, retained fees or the financial summary. Attach operations run under the existing `reservation-financial:{id}` lock and record `payment_evidence_attached` / `refund_evidence_attached` audit entries.

## Financial audit

Audit records created for: payment_recorded, payment_reversed, payment_corrected, reservation_cancelled, refund_recorded, payment_evidence_attached, refund_evidence_attached. Includes actor, organization, reservation, action code, relevant values, timestamp.

## Verification results

- Backend build: 0 warnings, 0 errors.
- SQL suite: **129/129 passed, 0 skipped** (7 m 4 s).
- EF: no pending model changes.
- Migrations: 13 applied; no schema change was required for evidence references.
- `git diff --check`: no whitespace errors (only existing LF/CRLF conversion warnings).
- New tests: `FinancialEvidenceAuthorizationEnforced`, `FinancialEvidenceValidationEnforced`.
- Strengthened tests: `FinancialCrossTenantAccessRejected` (reversal/correction denials and no-side-effect assertions), `FinancialOwnerReadOnlyEnforced` (Owner payment/refund history reads, foreign-Owner 404, mutation denials), `FinancialCrossReservationReferencesRejected` (evidence reuse, cross-tenant references, preserved originals).

## Remaining limitations

- Financial evidence upload/download has no Angular UI yet; only the backend contract is implemented.
- Lock timeout, independent-reservation concurrency and remaining idempotency coverage remain for a later checkpoint.
- Angular financial UI completion, Playwright evidence scenarios, screenshots and performance measurements remain open.
- Migration replay for the full 6.5 sequence has not been rerun in this checkpoint.
- No commit, push, deployment or real payment provisioning was performed.
### E.5 protected cash dates and historic amounts

Payment reversal checks the original cash date. Correction checks both the original and replacement cash dates. The existing property and tenant scope is used for every closure lookup. A closed applicable month returns 409 `financial_period_closed`. Checks occur after authorization and reservation financial locking and before mutation or audit. Equivalent keyed replay returns the original result under the existing rules. Cancellation and economic revisions preserve the stay-period checks, including mixed stays. Evidence attachment remains metadata-only. SQL triggers directly protect closed closure headers and lines. Protection of booking financial values and movements is covered at the application boundary.
