# 6.6.1 · Owner reservation portal API, authorization and security

## Baseline

Repository verified on `main`, preserving local commit `8d518afc6ea55a23c94342d9f9dcd59139da391a`. No unrelated work was reset. No migration was introduced. No staging, commit, push or deploy in 6.6.1. No Angular implementation started. No Phase 7 work.

## Existing capability audit

| Capability | Existing route | Controller | Service / query | Authorization | Owner reuse |
| --- | --- | --- | --- | --- | --- |
| Reservation listing | `GET .../reservations` | `ReservationsController.List` | `ReservationManagement.ListAsync` → `ReservationRepository.Summaries` | currently `access.EnsureBookingManager()`; tenant filtered | **Not Owner-compatible.** Replaced by new read-only `GET .../owner/reservations` which reuses `ReservationRepository.Reservations` + `PortfolioAccess.VisibleProperties`, not `EnsureBookingManager` |
| Reservation detail | `GET .../reservations/{id}` | `ReservationsController.Get` | `ReservationManagement.GetAsync` + `ReservationRepository.Summaries` + latest revision | `access.PropertyAsync(read)`, `PropertyAccessHandler` | readable today, but Manager `ReservationView` exposes `ConfirmedBy`, `Notes`, `RowVersion`, `Pricing`, `Historical`, etc.; Owner portal uses minimal `OwnerReservationDetail` |
| Calendar | `GET .../calendar` | `CalendarController.Get` | `CalendarManagement.GetAsync` + `CalendarRepository` | `access.VisibleProperties`, read `PropertyAsync`; Owner `operationalDetails=false`, no `OwnerId` filter | **Reuse unchanged.** Half-open `[start,end)`, bounded range, Owner-safe hides `GuestName`, payment status, operation hints and versions |
| Calendar summary | `GET .../calendar/summary` | `CalendarController.Summary` | `CalendarManagement.SummaryAsync` | same scope | read-only Owner-safe |
| Calendar block reads | `GET .../calendar-blocks/{id}` | `CalendarBlocksController.Get` | `CalendarBlockManagement.FindAsync` | `access.EnsureBookingManager()` | Manager-only; not exposed to Owner portal; Owner calendar reads use minimized `GET .../calendar`; mutations require `EnsureBookingManager` |
| Calendar block mutations | `POST/PUT/POST...cancel` | `CalendarBlocksController` | `CalendarBlockManagement.Create/Update/CancelAsync` | `access.EnsureBookingManager()` | Owner cannot mutate |
| Reservation lifecycle | `GET .../reservations/{id}/lifecycle`, `GET .../reservations/{id}/lifecycle/history` | `ReservationsController.Lifecycle/History` | `ReservationLifecycle.GetAsync/HistoryAsync` | `access.EnsureBookingManager()` | Manager-only; `ReservationLifecycleView`/`ReservationLifecycleEvent` may contain `actorId`, notes, warnings and `rowVersion`; Owner uses minimized `GET .../owner/reservations/{id}/lifecycle` + `/owner/reservations/{id}/lifecycle/history` (`OwnerLifecycleView`/`OwnerLifecycleEvent`, no actor/notes/warnings) |
| Financial summary | `GET .../reservations/{id}/financial-summary` | `ReservationsController.FinancialSummary` | `PaymentManagement.SummaryAsync` | `access.PropertyAsync(read)` | **Reuse authoritative `FinancialSummaryView`.** New `GET .../owner/reservations/{id}/financial-summary` calls the same service; no duplicate calculation |
| Payment history | `GET .../reservations/{id}/payments?page&size` | `ReservationsController.Payments` | `PaymentManagement.ListAsync` | `access.PropertyAsync(read)` + `[Authorize(SecurityPolicies.TenantManager)]` (Manager/SuperAdmin; Owner blocked) | **Reuse `PaymentManagement.ListAsync`; minimize Owner projection** `OwnerPaymentView`; no `RecordedBy`, `Notes`, `RowVersion`, raw `EvidenceFileId`. Legacy `PaymentView` route restricted to Manager/SuperAdmin in 6.6.1-A; Owners use `/owner/.../payments` |
| Refund history | `GET .../reservations/{id}/refunds?page&size` | `ReservationsController.Refunds` | `RefundManagement.ListAsync` | `access.PropertyAsync(read)` + `[Authorize(SecurityPolicies.TenantManager)]` (Manager/SuperAdmin; Owner blocked) | **Reuse `RefundManagement.ListAsync`; minimize Owner projection** `OwnerRefundView`; no `RecordedBy`, `RowVersion`. Legacy `RefundView` route restricted to Manager/SuperAdmin in 6.6.1-A; Owners use `/owner/.../refunds` |
| Cancellation outcome | `GET .../reservations/{id}/cancellation` | `ReservationsController.Cancellation` | `CancellationManagement.GetAsync` | **`access.EnsureBookingManager()`** currently | **Not Owner-compatible.** New `GET .../owner/reservations/{id}/cancellation` queries `ReservationCancellation` and returns `OwnerCancellationView` without `RecordedBy`; no duplicate financial calculation |
| Payment evidence download | `GET .../reservations/{id}/payments/{paymentId}/evidence` | `ReservationsController.PaymentEvidence` | `FinancialEvidence.PaymentAsync` + `ReservationEvidence.DownloadAsync` | `access.PropertyAsync(read)`, `StoredFile` scope, `nosniff`, `private,no-store` | **Reuse unchanged.** Owner can download only evidence on a payment of an authorized reservation; no upload |
| Refund evidence download | `GET .../reservations/{id}/refunds/{refundId}/evidence` | `ReservationsController.RefundEvidence` | `FinancialEvidence.RefundAsync` + `ReservationEvidence.DownloadAsync` | `access.PropertyAsync(read)`, `StoredFile` scope, `nosniff`, `private,no-store` | **Reuse unchanged.** Owner can download only evidence on a refund of an authorized reservation; no upload |
| Financial mutations | `POST .../payments`, `POST .../refunds`, `POST .../cancel`, `POST .../payments/{id}/correct`, `POST .../payments/{id}/reverse`, `POST .../payments/{id}/evidence`, `POST .../refunds/{id}/evidence`, `POST .../financial-operations`, `POST .../financial-operations/{id}/execute`, `POST .../financial-operations/{id}/abandon` | `ReservationsController`, `FinancialOperationsController`, `CalendarBlocksController` | `PaymentManagement`, `RefundManagement`, `CancellationManagement`, `DurableFinancialOperations`, `FinancialEvidence`, `CalendarBlockManagement` | `access.EnsureBookingManager()` / `EnsureCurrentManagerAsync` (Manager only) / `EnsureBookingManager` | **Owner denied.** No Owner-specific route added |

## Reused functionality

`PortfolioAccess.OrganizationId`, `PortfolioAccess.OwnerId`, `PortfolioAccess.VisibleProperties`, `PortfolioAccess.PropertyAsync`, `PropertyAccessHandler`, `TenantSecurityMiddleware`, `HostGridDbContext` tenant filters, `ReservationRepository`, `PortfolioRepository.PageAsync`, `PaymentManagement.SummaryAsync`, `PaymentManagement.ListAsync`, `RefundManagement.ListAsync`, `FinancialSummaryView`, `CalendarManagement`, `FinancialEvidence`, `SecurityRequestException`, no-store responses.

No duplicate financial calculations. No raw EF entities are returned. No durable `PreparedIntent`, fingerprint, `RowVersion`, audit, `ConfirmedBy`, `RecordedBy`, `AvailabilityReleasedBy`, `HistoricalEnteredBy`, guest contact or Manager notes in new Owner DTOs.

## New or modified source

- `backend/Controllers/OwnerReservationPortalController.cs` (new read-only controller)
- `backend/Services/OwnerReservationPortalService.cs` (new scoped service)
- `backend/DTOs/Booking/OwnerReservationPortalModels.cs` (new explicit Owner DTOs)
- `backend/Program.cs` (register `OwnerReservationPortalService`)

No existing financial service or controller behavior was relaxed for financial reads. `CancellationManagement.GetAsync` remains Manager-only. No change to `PropertyAccessHandler`. No schema/migration change.

## Owner reservation listing contract

`GET /api/v1/organizations/{organizationId}/owner/reservations`

Server-paged bounded (`page`, `size` 1–100, default 20), deterministic sorting (`arrival`, `departure`, `-departure`, `reference`, `-reference`, default arrival descending then ID). Filters narrow only server-authorized scope: `property`, `source`, `status`, `paymentStatus`, `arrivalFrom`, `arrivalTo`, `departureFrom`, `departureTo`, `reference`. No `owner`/`organization` filter is accepted as authority. Empty results return an empty page. `Page.Items/Total/PageNumber/PageSize`.

`OwnerReservationSummary`: `id`, `reference`, `propertyId`, `propertyName`, `source`, `checkInDate`, `checkOutDate`, `status`, `paymentStatus`, `netAmount`. No guest, external reference, notes, internal version or Manager fields. `PropertyFilter` can only narrow `VisibleProperties`. Archived/historical visibility follows `VisibleProperties` and existing reservation data; not silently changed.

## Owner reservation detail contract

`GET .../owner/reservations/{id}` returns `OwnerReservationDetail`: `summary`, `property` (`id`,`reference`,`name`,`address`,`city`,`status`), `adults`, `children`, `nightCount`, `currency` (`MAD`), `originalGrossAmount`, `originalPlatformFees`, `originalNetPlatformRevenue`, `commissionRateSnapshot`, `originalCommissionAmount`, `confirmationDate`, `actualCheckInAt`, `actualCheckOutAt`, `availabilityReleasedFrom`, authoritative `financial` (`FinancialSummaryView`), and `cancellation` (`OwnerCancellationView`, null when none).

`FinancialSummaryView` is reused unchanged from `PaymentManagement.SummaryAsync`; Direct-Net unknown remains null; owner share before charges is `OwnerShareBeforeCharges`, distinct from Phase 7 final profit/payout. Original commission and captured rate are read-only. No final monthly profit/payout. No guest name/email/phone, `notes`, `confirmedBy`, `recordedBy`, `historicalEnteredBy`, `availabilityReleasedBy`, `rowVersion`, `pricing`, durable registry or recovery intent.

## Owner cancellation contract

`GET .../owner/reservations/{id}/cancellation` returns 404 when none, else `OwnerCancellationView`: `id`, `initiator`, `cancelledAt`, `recordedAt`, `retainedFee`, `actualPlatformFees`, `netCancellationRevenue`, `cancellationCommission`, `outstandingBalance`, `refundPayable`, `availabilityReleasedFrom`. No `recordedBy`, no `rowVersion`. No automatic refund. No Phase 7 closure/payout calculation.

## Owner financial read contracts

- `GET .../owner/reservations/{id}/financial-summary` → `FinancialSummaryView`
- `GET .../owner/reservations/{id}/payments?page&size` → `Page<OwnerPaymentView>`. `OwnerPaymentView`: `id`,`amount`,`currency`,`paidOn`,`recordedAt`,`method`,`receiver`,`isReversed`,`reversesPaymentId`,`replacedByPaymentId`,`hasEvidence`.
- `GET .../owner/reservations/{id}/refunds?page&size` → `Page<OwnerRefundView>`. `OwnerRefundView`: `id`,`amount`,`currency`,`refundedOn`,`recordedAt`,`payer`,`method`,`isReversed`,`reversedByRefundId`,`hasEvidence`.
- Evidence reuses `GET .../reservations/{id}/payments/{paymentId}/evidence` and `GET .../reservations/{id}/refunds/{refundId}/evidence`. `hasEvidence` replaces raw `evidenceFileId`. No upload.

Legacy Manager-private `PaymentView`/`RefundView` routes are restricted to Manager/SuperAdmin in 6.6.1-A; `FinancialSummaryView` remains a shared read because it contains no prohibited fields; Owner portal documents minimized `/owner/...` routes as the intended contract.

## Owner calendar contract

Reuse `GET .../calendar`. Owner `operationalDetails=false`; no `OwnerId` filter; `CalendarBlockReason` filter requires Manager; blocked `GET /calendar-blocks` mutations require `EnsureBookingManager`; no `POST/PUT`. Half-open `[start,end)`, existing availability calculations, bounded range, no availability mutation. Owner reservation `GET /owner/reservations/{id}` does not grant availability operations.

## Strict read-only enforcement

`OwnerReservationPortalController` exposes only `GET`. `OwnerReservationPortalService.EnsureOwner` requires an active organization Owner membership (`PortfolioAccess.OwnerId` non-null) after `OrganizationId`. Property scope comes only from `VisibleProperties`/`PropertyAsync`, never client IDs. `PropertyAccessHandler` requires `tenant.AuthorizedOrganizationId == resource.OrganizationId` and read access. `TenantSecurityMiddleware` revalidates `CurrentUserView`, active session, active membership and organization. `TokenService.ValidateAsync` rejects disabled/revoked sessions. Global `TenantSecurityMiddleware` CSRF still applies to non-GET but there are no mutating routes.

Owner cannot create/edit reservation, confirm/expire/check-in/check-out/early-checkout/release/no-show/extend, cancel, payment, correction, reversal, refund, evidence upload, `financial-operations` prepare/execute/abandon/discovery, calendar block mutation. Financial operations require `EnsureCurrentManagerAsync`. Existing Manager reads remain; `ReservationManagement.ListAsync` still requires Manager. Existing Owner requests (`OwnersController`) remain separate. `GET /calendar-blocks/{id}` is Manager-only (`CalendarBlockManagement.FindAsync` `EnsureBookingManager`); `CalendarBlockEvent` `version`/`description`/`legacyReason`/`canEdit`/`canCancel` are not exposed to Owners; shared `GET /calendar` blocks are minimized for Owner. `FinancialOperationsController` `EnsureCurrentManagerAsync` rejects Owners. No force-unlock. No raw `FinancialOperation` returned.

## Authorization matrix

| Scenario | Result |
| --- | --- |
| Owner A lists/opens `GET /owner/reservations` for Property A in own org | Allowed if active Owner membership + `VisibleProperties`; scoped |
| Owner A filters to Property A | Narrowing allowed after server scope; still scoped |
| Owner A filters to Property B (Owner B) | filter ignored / no authorized result; `PropertyAsync` denied; no `owner` filter |
| Owner A guesses Owner B reservation ID in same org | `access.PropertyAsync(read)` denies 404; no disclosure; `EnsureOwner` |
| Owner A accesses reservation in another organization | `TenantSecurityMiddleware` 403; `PropertyAccessHandler` org check; no disclosure |
| Owner A reads financial summary/payments/refunds/cancellation for authorized reservation | Allowed read-only |
| Owner A downloads evidence on authorized payment/refund | Allowed `PropertyAsync(read)` + `StoredFile`; `private,no-store`; `nosniff` |
| Owner A downloads evidence on unauthorized payment/refund/reservation | denied; `PaymentMissing`/`RefundMissing`/`EvidenceMissing`; scope checked |
| Owner A uploads evidence | denied (`EnsureBookingManager`); no route on `/owner/reservations` |
| Owner A prepares/executes/abandons financial operation | denied (`EnsureCurrentManagerAsync` / `EnsureBookingManager`); no `/owner` route |
| Owner A mutates reservation/availability/cancellation/payment/refund | denied; no mutating `/owner` route |
| Manager existing reads | unchanged; Manager can still use `GET /reservations`, `GET .../payments`, etc. |
| Super Admin explicitly scoped read | existing `PropertyAccessHandler` preserved; `TenantSecurityMiddleware` explicit org; `EnsureOwner` on `/owner/reservations` requires Owner membership, existing `GET /reservations` remains |
| Disabled Owner / revoked session / inactive membership | `TokenService.ValidateAsync` + active membership reject; no private state returned |
| Scoped property filter | cannot expand scope; `VisibleProperties` + `PropertyAsync` |

## Privacy review

Data minimization implemented. `PaymentView`/`RefundView`/`ReservationView`/`CancellationView` are not returned by new Owner routes. `recordedBy`, `confirmedBy`, `availabilityReleasedBy`, `historicalEnteredBy`, `actorId`, `rowVersion`, `evidenceFileId`, `idempotencyKey`, `PreparedIntent`, `fingerprint`, `result`, `resolvedBy`, `initiatedBy`, `clientRequestId`, `notes`, `guest`, `externalBookingId`, `historical`, `pricing` are excluded from new projections. `hasEvidence` boolean only. Legacy `GET /payments`/`GET /refunds` Manager `PaymentView`/`RefundView` routes are restricted to Manager/SuperAdmin; `FinancialSummaryView` shared read is prohibited-field-free; `GET /calendar-blocks/{id}` is Manager-only. No raw storage path. No error disclosure. No raw EF entities.

**Approved 6.6.1-A:** O02 Owner guest-personal-information confidentiality approved; Owner V1 sees no guest names/phones/emails/personal addresses/identity documents/private guest notes; not expanding guest visibility.

## Verification performed

- **VERIFIED_BUILD** · `dotnet build HostGrid.slnx --no-restore` passed with 0 errors (pre-existing xUnit2013 only; no repeated blocked EF CLI attempt).
- **VERIFIED_STATIC** · reviewed `OwnerReservationPortalController`, `OwnerReservationPortalService`, `PropertyAccessHandler`, `TenantSecurityMiddleware`, `PortfolioAccess.VisibleProperties`, `PaymentManagement`, `RefundManagement`, `CancellationManagement`, `FinancialEvidence`, `CalendarManagement`, `CalendarBlockManagement`, `ReservationRepository`, `PaymentView`/`RefundView`/`CancellationView`. No raw entity; no Owner write route; no financial recalculation; no N+1 in list (joined projected query + count only on bounded payment/refund pages); no durable intent.
- **Migration inventory** · 14 migrations preserved; no model/migration change. No DB reset. No HostGridDb modification.
- **Repository hygiene** · `git diff --check`, doc links. No `.local-tools`, secrets, generated outputs added.

## Actual runtime verification

**RUNTIME_NOT_VERIFIED for 6.6.1 Owner API.** Build and static verification performed; no live synthetic Owner A/B cross-organization matrix was executed in this checkpoint. Runtime scenarios A–K from the checkpoint remain required; production readiness remains blocked by `docs/TECHNICAL_DEBT.md`. No claim is made for `VERIFIED_RUNTIME`.

## Remaining limitations

- Guest privacy approved (O02); guest info stays excluded. Free-text `reason`/`reference` on cancellation/payment/refund cannot be guaranteed PII-free; see `docs/TECHNICAL_DEBT.md`.
- Full regression not repeated in 6.6.1-A; runtime security matrix A–P verified in 6.6.1-A (see `PHASE_06_6_1_A_OWNER_PRIVACY_HARDENING.md`).
- `CalendarProperty.operationalStatus` not gated by `operationalDetails`; not in prohibited list; `GET /calendar-blocks/{id}` is Manager-only.
- `FinancialSummaryView.verificationNote` system-generated, no PII.
- No production malware scanning proof; authorized financial-evidence PDF contents are NOT sanitized/redacted; document-level privacy policy required; orphaned evidence reconciliation; long-term retention; monitoring; deployment readiness. See `docs/TECHNICAL_DEBT.md`.

## Angular integration handoff (6.6.2)

Use `/owner/reservations`, `/owner/reservations/{id}`, `/owner/reservations/{id}/cancellation`, `/owner/reservations/{id}/financial-summary`, `/owner/reservations/{id}/payments`, `/owner/reservations/{id}/refunds`, `/owner/reservations/{id}/lifecycle`, `/owner/reservations/{id}/lifecycle/history`, existing `/calendar`, existing evidence GET routes. Owner routes are read-only. Reuse existing `Owner` auth, `PortfolioContext`, `CalendarComponent`, financial summary/history components where they do not render Manager actions. Hide correction/reversal/cancellation/payment/refund/evidence upload/recovery actions. `CanManage=false`. Render `FinancialSummaryView` nulls as unknown. Do not expose durable intent. FR/EN/AR RTL. No Owner mutation.
