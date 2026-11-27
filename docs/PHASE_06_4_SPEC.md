# HOSTGRID — CHECKPOINT 6.4
# Reservation Lifecycle, Check-in, Check-out and Stay Management

## 1. Authorization and mission

You are continuing the existing HostGrid project as a senior full-stack software engineer specializing in ASP.NET Core, Angular, SQL Server, transactional business systems, security and property management software.

Checkpoint 6.3 has been completed, verified and officially approved.

You are explicitly authorized to implement Checkpoint 6.4 only.

Your mission is to implement the complete operational reservation lifecycle, including:

- Pending reservation confirmation.
- Manual Pending expiration.
- Guest check-in.
- Guest check-out.
- NoShow declaration.
- Controlled availability release.
- CheckedIn stay extensions.
- Early checkout.
- Actual arrival and departure timestamps.
- Reservation lifecycle history.
- Operational warnings.
- Reservation and calendar UI integration.
- Security, concurrency, regression testing and documentation.

Do not start Checkpoint 6.5 or any subsequent phase.

Do not rebuild existing functionality.

Preserve all previously approved architectural, financial, security and business decisions.

---

## 2. Mandatory project context recovery

Before modifying any files, read the authoritative repository specifications:

- AGENTS.md
- MASTER_PROMPT.md
- ARCHITECTURE.md
- DATABASE_DESIGN.md
- BUSINESS_RULES.md
- DESIGN_SYSTEM.md
- IMPLEMENTATION_PLAN.md
- AZURE_DEPLOYMENT.md
- README.md

Read the relevant documentation:

- docs/PROGRESS.md
- docs/PHASE_05_ACCEPTANCE.md
- docs/PHASE_06_SPEC.md
- docs/PHASE_06_CHECKPOINTS.md
- docs/PHASE_06_RECOVERY.md
- docs/PHASE_06_TECHNICAL_AUDIT.md
- docs/RESERVATION_BUSINESS_RULES.md
- docs/RESERVATION_CONCURRENCY_DESIGN.md
- docs/AVAILABILITY_ENGINE.md
- docs/GUEST_MANAGEMENT.md
- docs/RESERVATION_MANAGEMENT.md
- docs/RESERVATION_PRICING.md
- docs/HISTORICAL_RESERVATIONS.md
- docs/CONTRACTS_AND_COMMISSION.md
- docs/INVENTORY_AND_PRICING.md
- docs/CALENDAR_MANAGEMENT.md
- docs/CALENDAR_BLOCKS.md
- docs/CALENDAR_API.md
- docs/CALENDAR_UI_GUIDE.md
- docs/DATABASE.md
- docs/ERD.md
- docs/SECURITY.md
- docs/UI_GUIDE.md

Inspect actual implementations rather than relying exclusively on older documentation.

If a document does not exist, identify the equivalent authoritative document.

If documentation conflicts with an explicitly approved business decision, report the inconsistency and reconcile the documentation without silently changing business behavior.

---

## 3. Approved baseline

Checkpoint 6.3 final acceptance recorded:

- 78/78 SQL Server integration tests passed.
- Zero skipped SQL Server tests.
- 34/34 Angular unit tests passed.
- 11/11 Playwright Edge scenarios passed in one execution.
- Rate limiting remained enabled.
- Backend build passed with zero warnings or errors.
- Angular initial production bundle: 429.63 kB.
- Angular warning budget: 500 kB.
- Eight applied EF Core migrations.
- Latest migration: 20261127161858_CalendarBlockLifecycle.
- No EF Core model drift.
- Zero reported npm production vulnerability findings.
- Zero reported NuGet production vulnerability findings.
- Direct and proxied API liveness and readiness returned HTTP 200.
- 205 relative documentation links resolved.
- FullCalendar Standard 6.1.20 with MIT-licensed packages and declared Angular 21 compatibility.

Previous local performance measurements:

| Properties | 30 days | 93 days |
| --- | --- | --- |
| 10 | 68 ms | 72 ms |
| 50 | 90 ms | 136 ms |
| 100 | 128 ms | 196 ms |

These are local measurements, not production performance guarantees.

Inspect Git status and confirm the approved 6.3 baseline has been preserved.

The expected baseline commit message is:

feat: implement global calendar and date blocking (checkpoint 6.3)

Do not assume its hash.

If approved 6.3 changes remain uncommitted, stop before implementation and request baseline preservation.

Never reset, clean or discard existing work.

---

## 4. Architectural constraints

Preserve the existing architecture:

### Backend

- ASP.NET Core 10.
- Single HostGrid.Api application project.
- Layered modular monolith.
- Controllers.
- Domain-specific services.
- Domain-specific repositories.
- EF Core Code First.
- SQL Server.
- FluentValidation.
- Explicit DTOs and mappings.
- Centralized exception handling.
- ProblemDetails.
- ASP.NET Core Identity.
- JWT authentication and rotating refresh sessions.
- Tenant and resource authorization.

### Frontend

- Angular 21.
- Standalone components.
- Signals.
- RxJS.
- Reactive Forms.
- PrimeNG.
- Tailwind CSS.
- Transloco.
- Lucide icons.
- FullCalendar Standard.
- Lazy-loaded feature routes.
- French, English and Arabic RTL.
- Light, dark and system themes.

Do not introduce:

- Microservices.
- MediatR.
- CQRS infrastructure.
- A generic repository.
- Additional architectural layers without justification.
- NgRx.
- FullCalendar Premium.
- Unnecessary dependencies.
- A second occupancy engine.
- A second commission calculation engine.

Reuse the existing implementation.

---

## 5. Internal milestones

Implement the checkpoint through seven internal milestones:

### 6.4-A — Lifecycle State Machine

Audit the existing reservation model, statuses, history and transition rules.

Implement centralized transition validation and lifecycle action infrastructure.

### 6.4-B — Confirmation and Pending Expiration

Implement Pending confirmation and controlled manual expiration.

### 6.4-C — Check-in and Check-out

Implement actual arrival and departure recording, operational warnings and protected timestamps.

### 6.4-D — NoShow and Availability Release

Implement explicit NoShow declaration and controlled release of reserved nights.

### 6.4-E — Stay Extension and Early Checkout

Implement transactional stay extensions and early departure management.

### 6.4-F — Angular Lifecycle Integration

Integrate all authorized actions into reservation pages and calendar views.

### 6.4-G — Final Acceptance

Complete regression testing, security verification, migration verification, documentation and screenshots.

After each milestone:

- Run relevant tests.
- Record actual results.
- Update the recovery documentation.
- Record completed and remaining work.
- Preserve a resumable implementation state.

Do not mark an unverified milestone as complete.

---

## 6. Approved reservation state machine

Reuse the existing ReservationStatus enum.

The normal lifecycle is:

Pending → Confirmed → CheckedIn → CheckedOut

Additional terminal statuses:

- Cancelled.
- NoShow.

Checkpoint 6.4 permits the following operations:

| Current status | Action | Result |
| --- | --- | --- |
| Pending | Confirm | Confirmed |
| Pending | Expire | Cancelled |
| Confirmed | Check in | CheckedIn |
| Confirmed | Declare NoShow | NoShow |
| CheckedIn | Check out | CheckedOut |
| CheckedIn | Extend stay | CheckedIn |
| CheckedIn | Early checkout | CheckedOut |

Stay extension is a business action, not a new reservation status.

Early checkout is a business action, not a new reservation status.

Manual Pending expiration uses Cancelled with the reason PendingExpired.

General cancellation of Confirmed reservations and financial cancellation handling belong to Checkpoint 6.5.

Do not implement a generic endpoint allowing arbitrary status changes.

Reject unauthorized or invalid transitions.

Terminal reservations must not be reopened through ordinary update endpoints.

Preserve the existing historical reservation entry workflow.

Historical entry is a distinct authorized workflow and must not be confused with normal operational transitions.

---

## 7. Centralized lifecycle action validation

Create or extend a domain-specific lifecycle service using existing project conventions.

Possible service naming:

- IReservationLifecycleService.
- ReservationLifecycleService.

These names are suggestions, not mandatory duplication of existing abstractions.

Centralize:

- Allowed transitions.
- Required current status.
- Date eligibility.
- Property eligibility.
- Authorization.
- Required reasons.
- Warning acknowledgements.
- Rowversion validation.
- Availability checks.
- Commission snapshot requirements.
- Audit history.
- Lifecycle action results.

Expose permitted actions through an appropriate reservation detail DTO or dedicated read endpoint.

The backend must remain authoritative.

Frontend action visibility is not a security boundary.

Do not duplicate business rules independently in Angular.

---

## 8. Pending reservation confirmation

Implement the transition:

Pending → Confirmed

Approved requirements:

- Revalidate reservation availability.
- Revalidate current property capacity.
- Revalidate property bookability.
- Validate reservation amounts and accepted nightly prices.
- Resolve the effective commission rate.
- Do not require an advance payment.
- Do not require full payment.

Use the existing transaction-owned SQL Server property lock.

The reservation's own Pending hold must not be treated as a conflicting reservation.

Do not bypass conflicts with other reservations or calendar blocks.

Only Active properties are eligible for new confirmed bookings.

Use the Africa/Casablanca business date of confirmation to resolve the effective commission rate.

Persist the commission rate snapshot exactly once.

Reuse the existing commission lookup and calculation logic from Checkpoint 6.2.

Use the previously approved reservation-level decimal rounding policy:

MidpointRounding.AwayFromZero to two decimal places.

Preserve the existing accepted nightly prices.

Do not recalculate accepted prices automatically during confirmation.

Do not deduct platform fees twice.

Direct-net reservations must retain their original revenue input mode.

Unknown gross revenue or platform fees must remain unknown rather than being fabricated.

Record:

- Confirmation timestamp.
- Confirming user.
- Previous and new status.
- Commission snapshot.
- Relevant audit metadata.

Do not fabricate historical confirmation metadata for legacy reservations.

If the existing model contains legacy Confirmed reservations without complete snapshots, preserve the previously approved compatibility restrictions.

Do not silently reconstruct historical rates.

---

## 9. Manual Pending expiration

Implement:

Pending → Cancelled

Use the explicit reason:

PendingExpired

Requirements:

- Manager-initiated action.
- Mandatory reason or explanatory note.
- Explicit confirmation.
- Current status validation.
- Rowversion validation.
- Shared SQL Server property lock.
- Atomic release of the applicable Pending hold.
- Preservation of the original reservation.
- Preservation of guest and pricing history.
- Audit event.
- Status history.
- Release timestamp.
- Acting user identifier.

Do not physically delete the reservation.

Do not automatically expire Pending reservations through a background job.

Do not automatically issue refunds.

Do not create financial transactions.

If payment records exist, preserve them unchanged and expose a warning that financial handling is separate.

The payment and refund workflow remains deferred to Checkpoint 6.5.

Repeated expiration requests must not produce duplicate history or release records.

---

## 10. Check-in business rules

Implement:

Confirmed → CheckedIn

Record the actual arrival timestamp.

The default timestamp is the current server time.

Display and interpret business dates using Africa/Casablanca.

Allow a manually entered actual arrival timestamp when justified.

Validate:

- Reservation is Confirmed.
- Reservation belongs to the authorized organization.
- Manager has access to the property.
- Reservation has not been cancelled.
- Reservation has not been declared NoShow.
- Reservation has not already been checked in.
- Submitted rowversion is current.
- Actual arrival timestamp is valid.
- Actual arrival date falls within the eligible stay period.

Do not automatically modify accepted prices, financial allocations, contractual dates or commission snapshots.

Check-in does not imply payment.

Check-in does not automatically change PaymentStatus.

---

## 11. Early and late check-in

### Early check-in

If the guest arrives on a date before the contractual check-in date:

- Do not directly allow the check-in.
- Require an eligible reservation revision first.
- Revalidate availability.
- Revalidate capacity.
- Preserve accepted nightly prices for unchanged nights.
- Explicitly accept additional nightly prices.
- Preserve the original commission rate snapshot for Confirmed reservations.
- Use the existing protected revision workflow.

Do not automatically extend the reservation backwards.

Arrival earlier than the property's suggested check-in time on the same contractual date must not be confused with arrival on an earlier date.

If a same-day early-arrival policy is not defined, request approval before enforcing additional restrictions.

### Late check-in

Allow late arrival during the existing reserved period.

Record the actual arrival timestamp.

Preserve the original contractual check-in date.

Do not automatically remove missed nights.

Do not automatically release missed nights.

Do not automatically reduce the reservation amount.

Do not automatically recalculate commission.

If the requested arrival is on or after the contractual checkout date, reject ordinary check-in and require an appropriate authorized workflow.

---

## 12. Property readiness warnings

Check the existing Property.OperationalStatus.

When the property is NeedsCleaning or Cleaning:

- Display a clear operational warning.
- Require explicit Manager acknowledgement.
- Record the acknowledgement.
- Allow check-in after acknowledgement.
- Preserve the existing operational status.

Do not automatically mark the property Ready.

Do not create or complete cleaning tasks.

Do not bypass reservation availability rules.

For Maintenance, Unavailable, Inactive or Archived properties, inspect the existing approved business rules.

Do not assume the cleaning-warning override applies to every operational or administrative status.

If the treatment of existing Confirmed reservations on these properties is unresolved, request explicit approval before implementing the corresponding check-in behavior.

Existing reservation history must remain accessible.

---

## 13. Actual timestamp handling

Use the existing UTC timestamp conventions.

Requirements:

- Persist actual timestamps in UTC.
- Display timestamps in Africa/Casablanca.
- Use an injectable clock or the existing time abstraction.
- Do not rely on the browser clock for authoritative validation.
- Correctly handle Morocco timezone offset changes.
- Do not hardcode UTC+1.
- Validate manually submitted timestamps.
- Require justification for manual timestamp overrides.
- Record both the effective event timestamp and the action recording timestamp.
- Record the acting user.

ActualCheckOutAt must not precede ActualCheckInAt.

Do not fabricate actual arrival or departure timestamps.

Do not silently rewrite existing historical timestamps.

Do not accept future actual timestamps through ordinary lifecycle actions.

The approved manual override concerns recording an actual event, not scheduling a future event.

Any correction to an already recorded lifecycle event requires the separate correction policy described below.

---

## 14. Normal check-out

Implement:

CheckedIn → CheckedOut

Requirements:

- Validate current status.
- Validate ActualCheckInAt where required by the existing model.
- Record actual departure timestamp.
- Validate departure chronology.
- Validate rowversion.
- Record the acting user.
- Record lifecycle history and audit information.
- Preserve contractual dates.
- Preserve accepted nightly prices.
- Preserve commission snapshots.
- Preserve financial records.

The default actual departure timestamp is the current server time.

Allow justified manual timestamp entry under the approved timestamp policy.

Do not automatically create new financial transactions.

Do not automatically settle balances.

Do not automatically close financial periods.

Do not automatically generate refunds.

Use the dedicated early-checkout workflow when departure occurs before the contractual checkout date.

Use the approved late-checkout handling when departure occurs after the contractual checkout date.

---

## 15. Check-out with unpaid balance

Check-out must not require full payment.

If the reservation has an outstanding balance:

- Display the outstanding balance when reliably available.
- Display a clear warning.
- Require explicit Manager acknowledgement.
- Allow check-out.
- Preserve payment records.
- Preserve the existing PaymentStatus.
- Preserve the outstanding financial obligation.
- Record the acknowledgement in audit history.

Do not mark the reservation Paid automatically.

Do not fabricate payment records.

Do not implement the complete payment management engine in this checkpoint.

If the current payment data is insufficient to calculate a reliable outstanding balance, show an appropriate unknown or unavailable state rather than a fabricated zero balance.

Checkpoint 6.5 will complete payment, cancellation and refund workflows.

---

## 16. Late checkout

If the guest departs after the contractual checkout date:

- Record the actual departure timestamp.
- Display an overdue-stay warning.
- Require explicit acknowledgement.
- Preserve contractual dates.
- Preserve accepted nightly prices.
- Preserve the commission snapshot.
- Record the overstay for separate regularization.

Do not automatically add nights.

Do not automatically charge additional amounts.

Do not automatically extend the reservation.

Do not silently displace another reservation or calendar block.

If another reservation exists during the overstay period, surface the operational conflict without rewriting either reservation.

An actual departure event must not be rejected solely because recording the truthful departure reveals a historical conflict.

However, no new contractual occupancy or financial allocation may be created implicitly.

Inspect the current availability and calendar model for overdue CheckedIn stays.

If the exact treatment of overdue physical occupancy, future bookability or operational conflict indicators is unresolved, request approval before introducing a new blocking policy.

Do not treat contractual availability as proof that a physically occupied property is ready for another guest.

---

## 17. NoShow declaration

Implement:

Confirmed → NoShow

Approved requirements:

- Manager-initiated action only.
- Available from the contractual arrival date.
- Mandatory reason.
- Explicit availability release decision.
- Validated release date.
- Shared SQL Server property lock.
- Rowversion validation.
- Audit event.
- Reservation status history.

Use Africa/Casablanca for date eligibility.

Preserve:

- Original contractual check-in date.
- Original contractual checkout date.
- Original accepted nightly prices.
- Original financial allocations.
- Original commission rate snapshot.
- Existing payment records.

Do not automatically calculate cancellation fees.

Do not automatically issue refunds.

Do not automatically reduce the reservation amount.

Do not automatically mark the reservation unpaid.

NoShow must not fabricate ActualCheckInAt or ActualCheckOutAt.

The Manager must explicitly approve which remaining nights are released.

Do not release historical nights retroactively.

Do not introduce an automatic NoShow background job.

If a NoShow is declared after the contractual stay has ended, record the absence without inventing releasable future nights.

Confirm the precise eligibility and release behavior if the existing approved model does not define this case.

---

## 18. Availability release

Reuse the availability engine implemented during Checkpoint 6.1.

Preserve the distinction between:

- Contractual stay dates.
- Actual arrival and departure timestamps.
- Effective availability boundaries.
- Accepted nightly prices.
- Financial nightly allocations.

Use half-open date intervals:

[CheckInDate, CheckOutDate)

The release date represents the first night that becomes available again.

For NoShow and early checkout:

- Require an explicit Manager decision.
- Validate the selected release boundary.
- Preserve historical nights.
- Preserve contractual dates.
- Preserve financial history.
- Record release reason.
- Record release timestamp.
- Record releasing user.
- Perform release atomically under the existing property lock.

Do not use a generic update to change CheckOutDate as a substitute for releasing nights.

Do not duplicate the existing availability interval logic.

If the user chooses not to release remaining nights, preserve the effective hold until its existing boundary.

Before implementing ambiguous release cases, confirm the following if not already defined in authoritative documentation:

- Whether the release date can equal the Casablanca business date.
- Whether it can be later than the actual departure date.
- Whether a future release date requires another manual action or is represented immediately by a future effective boundary.
- Whether a no-release choice is supported by the existing model.
- How to handle release dates in or adjacent to closed financial periods.

Do not invent financial changes while resolving operational availability.

---

## 19. CheckedIn stay extension

Implement a dedicated stay extension action.

Only CheckedIn reservations are eligible.

Do not use the ordinary general-purpose reservation update endpoint.

Requirements:

- New contractual checkout date must be later than the current checkout date.
- Revalidate property eligibility.
- Revalidate the additional nights.
- Revalidate capacity if relevant.
- Reject overlaps with other reservations.
- Reject overlaps with calendar blocks.
- Use the shared SQL Server property lock.
- Validate rowversion.
- Preserve the original accepted nightly prices.
- Preserve the original commission rate snapshot.
- Propose prices for newly added nights.
- Require explicit acceptance of the additional pricing.
- Record the previous and new checkout dates.
- Record the acting user.
- Record the reason.
- Record the accepted financial change.
- Record audit history.

Use the existing pricing precedence:

1. Custom date-specific rule.
2. Seasonal rate.
3. Weekend rate.
4. Base nightly rate.

For Direct reservations, use the existing suggested-price workflow.

For Airbnb and Booking.com reservations, preserve the approved external amount and allocation semantics.

Do not assume the external platform automatically accepts the extension.

All external platform updates remain manual in V1.

If extension pricing for an external total or direct-net reservation cannot be represented without inventing a financial allocation policy, request approval before implementing that pricing branch.

The extension must not recalculate historical accepted nights.

The commission rate remains the original snapshot.

Any recalculated commission amount must use the existing approved reservation-level calculation policy and must not rewrite closed financial history.

---

## 20. Stay extension and closed financial periods

A stay may cross calendar months.

A stay may have historical nights associated with a closed financial period.

Do not modify closed monthly closures or closure lines.

Do not reopen closed periods.

Do not silently redistribute historical nightly amounts.

Preserve all existing database-level protections.

Before implementing extensions that affect a reservation containing closed-period nights, determine whether the current model can safely append new open-period nights without modifying protected history.

If it cannot, reject the unsupported operation and request approval for a future adjustment workflow.

Do not create a new financial adjustment engine in Checkpoint 6.4.

Financial recognition, monthly settlement and adjustment policies remain reserved for Phase 7.

---

## 21. Early checkout

Implement a dedicated early-checkout action.

Only CheckedIn reservations are eligible.

The actual departure occurs before the contractual checkout date.

Requirements:

- Record actual departure timestamp.
- Validate chronology.
- Require an explicit reason.
- Require a Manager decision about remaining availability.
- Validate the selected release date.
- Preserve original contractual dates.
- Preserve original accepted nightly prices.
- Preserve financial allocations.
- Preserve commission snapshots.
- Preserve payment records.
- Record status history.
- Record availability release history.
- Record the acting user.
- Transition to CheckedOut.

The early checkout and any selected availability release must be committed atomically.

Do not automatically release remaining nights.

Do not automatically shorten the contractual stay.

Do not automatically reduce the guest's amount.

Do not automatically create a refund.

Do not automatically recalculate commission.

Do not automatically mark the property Ready.

If the Manager chooses to release nights, the calendar must reflect the new effective availability immediately after a successful commit.

If the Manager retains the hold, the calendar must continue showing the remaining held nights accurately.

---

## 22. Lifecycle corrections

The approved rule is:

No unrestricted reversal of reservation statuses.

Do not allow:

- CheckedOut → CheckedIn through an ordinary edit.
- CheckedIn → Confirmed through an ordinary edit.
- NoShow → Confirmed through an ordinary edit.
- Cancelled → Pending through an ordinary edit.
- Direct manipulation of historical lifecycle events.

The complete correction policy is not yet approved.

For this checkpoint:

- Protect recorded lifecycle history.
- Reject generic status reversal attempts.
- Preserve immutable historical evidence.
- Document correction scenarios requiring future approval.

If implementation requires a correction workflow beyond justified timestamp entry during the original action, stop and request explicit approval.

Do not silently invent a correction policy.

Do not expose an inactive or fake correction button.

---

## 23. Reservation lifecycle history

Reuse ReservationStatusHistory and the existing audit infrastructure.

Extend the existing model only when required.

History must support appropriate evidence for:

- Confirmation.
- Pending expiration.
- Check-in.
- Check-out.
- NoShow.
- Stay extension.
- Early checkout.
- Availability release.
- Operational warning acknowledgement.
- Manual timestamp justification.

Not every lifecycle action changes ReservationStatus.

For example, stay extension preserves CheckedIn.

Do not force non-transition actions into misleading status history records.

Reuse existing revision and audit structures where appropriate.

If an additional lifecycle event entity is necessary, justify it and avoid duplicating existing history.

Record relevant metadata:

- OrganizationId.
- ReservationId.
- PropertyId.
- Acting user.
- Action type.
- Previous and new status when applicable.
- Effective timestamp.
- Recorded timestamp.
- Reason.
- Relevant previous and new values.
- Release boundary when applicable.
- Warning acknowledgement when applicable.
- Correlation or operation identifier where supported.

History must be tenant-scoped.

History must not expose authentication secrets or unnecessary guest personal information.

Do not allow ordinary history deletion or editing.

---

## 24. Future cleaning integration

Automatic cleaning task generation belongs to Phase 8.

Do not implement the Cleaning module now.

Ensure successful checkout produces durable, auditable evidence that can later be consumed by the cleaning workflow.

Reuse the existing status history or durable lifecycle event infrastructure.

Do not introduce a message broker.

Do not introduce a distributed event bus.

Do not create duplicate checkout events on repeated requests.

Do not automatically create cleaning tasks.

Do not automatically assign external contacts.

Do not automatically change the property's operational status unless a separately approved rule already requires it.

Document how Phase 8 can consume successful checkout events idempotently.

---

## 25. Transaction and concurrency requirements

Reuse the existing SQL Server transaction-owned sp_getapplock infrastructure.

The shared lock must remain consistent across:

- Reservation creation.
- Reservation revision.
- Reservation confirmation.
- Pending expiration.
- Availability release.
- Stay extension.
- Early checkout.
- Calendar block creation.
- Calendar block revision.
- Calendar block cancellation.
- Relevant property status and capacity changes.

Use the same organization and property lock resource convention.

Revalidate authoritative state after acquiring the lock.

Use rowversion for optimistic concurrency.

Protect status transitions from concurrent requests.

Do not rely solely on a previously loaded frontend DTO.

Do not rely solely on advisory availability responses.

Lifecycle actions affecting availability, pricing or status history must commit atomically with their required records.

If any part fails:

- Roll back all related changes.
- Do not leave a partial status transition.
- Do not leave an orphan history record.
- Do not leave a partial availability release.
- Do not leave partially appended nightly prices.
- Do not leave an inconsistent commission amount.

Preserve existing transient lock failure behavior.

Do not introduce global locks that unnecessarily serialize unrelated properties.

---

## 26. Idempotency and duplicate action protection

Protect against:

- Double-clicks.
- Repeated HTTP submissions.
- Concurrent requests from multiple browser tabs.
- Network retries.
- Stale rowversion submissions.

Reuse the existing idempotency infrastructure if available.

If no generic idempotency mechanism exists, use the existing transaction, rowversion and state validation patterns.

A repeated action must not:

- Create duplicate lifecycle events.
- Apply an extension twice.
- Release nights twice.
- Recalculate commission repeatedly.
- Create duplicate financial records.
- Create duplicate future cleaning triggers.

Return a consistent result or a typed conflict according to existing API conventions.

Do not claim exactly-once distributed delivery.

---

## 27. API design

Follow the existing versioned organization-scoped REST conventions.

Possible action endpoints:

- POST /api/v1/organizations/{organizationId}/reservations/{id}/confirm
- POST /api/v1/organizations/{organizationId}/reservations/{id}/expire
- POST /api/v1/organizations/{organizationId}/reservations/{id}/check-in
- POST /api/v1/organizations/{organizationId}/reservations/{id}/check-out
- POST /api/v1/organizations/{organizationId}/reservations/{id}/no-show
- POST /api/v1/organizations/{organizationId}/reservations/{id}/extend
- POST /api/v1/organizations/{organizationId}/reservations/{id}/early-checkout
- GET /api/v1/organizations/{organizationId}/reservations/{id}/history

Adapt endpoint names to established repository conventions.

Do not duplicate equivalent existing endpoints.

Use action-specific request DTOs.

Do not accept arbitrary Reservation entities from the frontend.

Include only fields required by each action.

Examples:

- RowVersion.
- ActualArrivalAt.
- ActualDepartureAt.
- Reason.
- WarningAcknowledged.
- ReleaseRemainingNights.
- ReleaseDate.
- NewCheckOutDate.
- Explicitly accepted additional nightly pricing.

Derive OrganizationId, acting user, current status and authoritative financial information server-side.

Do not trust client-provided commission amounts.

Use existing ProblemDetails conventions.

Distinguish:

- Invalid request.
- Invalid lifecycle transition.
- Unauthorized access.
- Missing resource.
- Stale rowversion.
- Availability conflict.
- Closed-period protection.
- Transient lock failure.

Preserve existing 400, 403/404, 409 and 503 conventions as appropriate.

Update OpenAPI documentation.

---

## 28. Authorization and tenant isolation

Managers may perform lifecycle actions only on authorized reservations within their organization.

Owners must remain read-only.

Do not implement the complete Owner reservation portal before Checkpoint 6.6.

Any existing Owner-readable reservation or calendar API must continue enforcing assigned-property restrictions.

Super Admin access must follow the existing explicitly scoped administrative policy.

Do not automatically grant Super Admin operational mutation privileges if the current policy is read-only.

Do not weaken:

- Active organization membership checks.
- Resource authorization.
- Tenant query filters.
- Tenant-qualified foreign keys.
- Session revocation.
- MFA requirements.
- Audit requirements.

Prevent IDOR through reservation identifiers, property identifiers, history identifiers and organization route parameters.

Verify tenant and property ownership before returning sensitive lifecycle information.

Do not expose another tenant's reservation details in conflict messages.

---

## 29. Database and migration requirements

Inspect the existing entities before proposing schema changes:

- Reservation.
- ReservationStatusHistory.
- ReservationNight.
- ReservationCancellation.
- ReservationRefund.
- ReservationPayment.
- CalendarBlock.
- FinancialTransaction.
- FinancialAdjustment.
- MonthlyClosure.
- MonthlyClosureLine.
- AuditLog.

Inspect existing confirmation, release, revision and actual timestamp fields.

Reuse existing columns and relationships.

If additional schema changes are necessary:

- Use an additive EF Core migration.
- Preserve all eight existing migrations.
- Preserve existing reservation data.
- Preserve existing calendar block data.
- Preserve commission snapshots.
- Preserve accepted nightly prices.
- Preserve closed financial history.
- Preserve tenant-qualified foreign keys.
- Preserve rowversion concurrency.
- Preserve UTC datetime2 conventions.
- Preserve decimal precision.
- Preserve appropriate check constraints and indexes.

Do not create a migration merely to satisfy a checkpoint expectation.

Do not reset or recreate HostGridDb.

Do not fabricate missing historical lifecycle metadata during migration.

Review generated migration SQL.

Verify migration replay on an isolated SQL Server catalog.

Verify upgrade from the approved eight-migration baseline.

Verify no pending EF Core model changes.

Apply a necessary reviewed migration to the existing development database using the established safe workflow.

---

## 30. Angular reservation details

Extend the existing reservation detail page or drawer.

Display:

- Reservation reference.
- Property.
- Guest summary.
- Booking source.
- Contractual check-in date.
- Contractual checkout date.
- Actual arrival timestamp.
- Actual departure timestamp.
- Reservation status.
- Payment status.
- Accepted nightly prices.
- Commission snapshot.
- Availability release information.
- Relevant operational warnings.
- Available lifecycle actions.

Display contractual dates and actual timestamps separately.

Do not label a released availability boundary as the contractual checkout date.

Use the backend-provided action eligibility.

Show only relevant actions for the current status.

### Pending

- Confirm.
- Expire.

### Confirmed

- Check in.
- Declare NoShow.
- Existing authorized reservation revision action.

### CheckedIn

- Check out.
- Extend stay.
- Early checkout.

### Terminal reservations

- Read-only details.
- Lifecycle history.
- Existing authorized historical information.

Do not expose arbitrary status dropdowns.

Do not add nonfunctional buttons for future checkpoints.

---

## 31. Angular lifecycle forms

Use accessible dialogs or drawers following the existing HostGrid design system.

### Confirmation form

Display:

- Reservation dates.
- Accepted pricing.
- Revenue input mode.
- Relevant commission information.
- Validation warnings.
- Explicit confirmation action.

The server determines the authoritative effective commission rate.

### Pending expiration form

Display:

- Reservation reference.
- Held dates.
- Mandatory reason.
- Release consequence.
- Existing payment warning if applicable.

### Check-in form

Display:

- Contractual arrival date.
- Actual arrival timestamp.
- Optional justified manual timestamp entry.
- Property readiness warning.
- Required acknowledgement when applicable.

### Check-out form

Display:

- Actual arrival.
- Contractual departure.
- Actual departure.
- Outstanding balance warning.
- Overstay warning.
- Required acknowledgement when applicable.

### NoShow form

Display:

- Contractual stay dates.
- Mandatory reason.
- Remaining reserved nights.
- Explicit release decision.
- Validated release date.
- Financial consequences deferred notice.

### Stay extension form

Display:

- Current checkout date.
- Proposed checkout date.
- Additional nights.
- Availability result.
- Existing accepted prices.
- Proposed additional prices.
- Updated financial preview.
- Original commission rate.
- Explicit pricing acceptance.

### Early checkout form

Display:

- Actual departure.
- Contractual checkout.
- Remaining nights.
- Mandatory reason.
- Explicit availability release decision.
- Selected release boundary.
- Notice that financial amounts are not automatically reduced.

All forms must support:

- Reactive Forms.
- Server-side validation errors.
- Loading states.
- Disabled duplicate submission.
- Keyboard navigation.
- Focus management.
- Responsive layouts.
- Accessible labels.
- French, English and Arabic.
- RTL.
- Light and dark themes.

Do not use browser alert dialogs as the primary confirmation interface.

---

## 32. Calendar integration

Reuse the existing calendar architecture:

- Custom 30-day portfolio grid.
- FullCalendar Standard property views.
- Reservation previews.
- Existing filters.
- Existing date blocking.
- Daily indicators.

Add lifecycle actions to authorized reservation previews.

Do not introduce drag-and-drop status changes.

Do not introduce drag-and-drop stay extensions.

Open the same reusable lifecycle forms used by the reservation details.

After a successful lifecycle action:

- Refresh the reservation detail.
- Refresh the relevant calendar feed.
- Refresh daily indicators.
- Refresh effective availability.
- Preserve the selected property and date range when practical.
- Display a localized success notification.

After a failed action:

- Preserve the current UI context.
- Display the appropriate error.
- Refresh stale data when necessary.
- Do not display an optimistic success for a failed transaction.

---

## 33. Calendar semantics after lifecycle actions

Preserve the approved Checkpoint 6.3 rules.

Pending holds consume availability but do not count as occupied.

Confirmed and CheckedIn nights count toward the approved occupancy summary.

Realized historical nights remain visible and count according to the approved historical occupancy policy.

NoShow must not create realized occupied nights.

Early checkout must distinguish actual realized stay nights from retained contractual holds.

A retained hold may consume availability without representing physical occupancy.

Released nights must become available only according to the authoritative effective boundary.

Cancelled Pending reservations must not continue blocking released dates.

Display filters must never change authoritative availability.

Do not count a property as available merely because a reservation is hidden by a filter.

For overdue CheckedIn stays, do not silently change the approved contractual calendar semantics.

If additional physical occupancy indicators or blocking rules are necessary, request approval for their exact definition.

Document the distinction between:

- Scheduled arrivals and departures.
- Actual arrivals and departures.
- Contractual occupancy.
- Realized occupancy.
- Effective availability.
- Physical readiness.

---

## 34. Localization and design requirements

Preserve HostGrid branding:

- Primary terracotta: #B45338.
- Secondary sand: #E8C49C.
- Light background: #FAF7F2.
- Dark text: #30251F.
- Manrope.
- Tajawal.
- Lucide icons.

Use existing design tokens and theme infrastructure.

Translate all new:

- Status labels.
- Action labels.
- Form labels.
- Validation messages.
- Warning messages.
- Confirmation text.
- History labels.
- Empty states.
- Success messages.
- Error messages.

Support:

- French.
- English.
- Arabic RTL.

Use localized date and time formatting.

Use MAD formatting for monetary values.

Do not hardcode untranslated backend enum values as the primary user-facing labels.

Do not rely exclusively on color to communicate reservation status.

---

## 35. Mandatory SQL Server integration tests

Extend the existing real SQL Server integration suite.

Do not replace SQL Server tests with EF Core InMemory or SQLite for transactional behavior.

Cover at minimum the following categories.

### Confirmation

- Valid Pending confirmation.
- Confirmation without payment.
- Commission resolution on Casablanca confirmation date.
- Preservation of accepted nightly prices.
- Direct-net input preservation.
- Rejection of inactive property confirmation.
- Rejection of invalid capacity.
- Rejection of conflicting availability.
- Own Pending hold excluded from conflict detection.
- Concurrent confirmation attempts.
- Stale rowversion rejection.

### Pending expiration

- Valid manual expiration.
- Required reason.
- Correct PendingExpired reason.
- Availability release.
- Preservation of payment records.
- Duplicate expiration protection.
- Rejection of non-Pending expiration.
- Concurrent expiration versus confirmation.

### Check-in

- Valid Confirmed check-in.
- Early-date arrival rejected.
- Late arrival during reserved dates.
- Arrival on or after checkout date rejected.
- Cleaning warning requires acknowledgement.
- Operational status preserved.
- Manual timestamp justification.
- Future timestamp rejection.
- Duplicate check-in rejection.
- Cross-tenant rejection.

### Check-out

- Valid CheckedIn checkout.
- Outstanding balance warning.
- Checkout permitted with unpaid balance.
- PaymentStatus preserved.
- Actual departure chronology validation.
- Late checkout recorded without automatic extension.
- Duplicate checkout protection.
- Durable checkout history.

### NoShow

- Valid NoShow declaration.
- Rejection before contractual arrival date.
- Mandatory reason.
- Explicit release validation.
- Original financial amounts preserved.
- Commission snapshot preserved.
- No fabricated actual timestamps.
- Released nights become available.
- Historical nights protected.

### Stay extension

- Valid extension.
- Existing accepted prices preserved.
- New nightly prices explicitly accepted.
- Original commission rate preserved.
- Overlapping reservation rejection.
- Overlapping calendar block rejection.
- Closed-period protection.
- Concurrent extension versus reservation creation.
- Concurrent extension versus calendar block creation.
- Concurrent extension requests.
- Rollback after injected failure.

### Early checkout

- Valid early checkout.
- Explicit release decision.
- Retained hold behavior.
- Released-night availability.
- Original contractual dates preserved.
- Financial amounts unchanged.
- Commission snapshot unchanged.
- Atomic checkout and release.
- Concurrent early checkout versus extension.

### History and authorization

- Complete lifecycle history.
- Non-transition action audit.
- Acting user recorded.
- Effective and recorded timestamps distinguished.
- Owner mutation rejection.
- Cross-organization rejection.
- Super Admin scope enforcement.
- Terminal reservation protection.
- Generic status mutation rejection.
- No duplicate lifecycle events.

### Calendar regression

- Updated daily indicators after confirmation.
- Pending expiration releases availability.
- NoShow does not create realized occupancy.
- Early checkout distinguishes realized nights and retained holds.
- Display filters do not change availability.
- Released dates can be booked safely.
- Same-day turnover remains supported.

Use representative parameterized tests where appropriate.

Report actual test counts.

---

## 36. Mandatory concurrency verification

Use real SQL Server transactions.

Verify at minimum:

1. Two concurrent Pending confirmation requests cannot produce duplicate confirmation events.
2. Confirmation and expiration cannot both succeed against the same stale Pending state.
3. Two concurrent check-in requests cannot produce duplicate arrivals.
4. Two concurrent checkout requests cannot produce duplicate departure events.
5. Two concurrent extensions cannot append duplicate nights.
6. An extension and a competing reservation cannot both claim overlapping nights.
7. An extension and a competing calendar block cannot both claim overlapping nights.
8. Early checkout and extension cannot create inconsistent final state.
9. A waiting reservation can use a released night after the releasing transaction commits.
10. Failed lifecycle operations roll back all related changes.
11. Independent properties retain appropriate concurrency.
12. Lock timeout behavior remains consistent with the approved availability engine.

Do not weaken existing locking or concurrency tests.

Do not introduce arbitrary sleeps as the primary concurrency synchronization mechanism.

---

## 37. Angular unit tests

Add focused unit tests covering:

- Backend-provided lifecycle action visibility.
- Required warning acknowledgement.
- Pending confirmation form.
- Pending expiration reason validation.
- Check-in timestamp validation.
- Manual timestamp justification.
- Checkout warning handling.
- NoShow release controls.
- Extension price acceptance.
- Early checkout release selection.
- Stale rowversion handling.
- Duplicate submission protection.
- Lifecycle history rendering.
- Calendar refresh after successful actions.
- Failed actions preserving the current state.

Preserve all 34 existing Angular unit tests.

Use existing testing conventions.

Do not weaken assertions to obtain passing results.

---

## 38. Playwright live browser verification

Extend the existing Playwright Edge suite.

Use synthetic accounts and isolated test catalogs.

Keep rate limiting enabled.

Verify representative end-to-end workflows:

### Manager normal lifecycle

- Create a Pending reservation.
- Confirm it.
- Check in.
- Check out.
- Inspect lifecycle history.
- Verify reservation and calendar refresh.

### Manager alternative lifecycle

- Expire a Pending reservation.
- Declare a valid NoShow.
- Release nights.
- Verify another reservation can use the released interval.

### Stay modification

- Check in.
- Extend the stay.
- Verify existing prices are preserved.
- Verify new nights require explicit acceptance.
- Perform early checkout.
- Verify the selected release behavior.

### Operational warnings

- Property readiness warning.
- Explicit acknowledgement.
- Unpaid balance warning.
- Successful checkout without automatic payment changes.

### Authorization

- Owner cannot perform lifecycle mutations.
- Unauthorized reservation identifiers are rejected.
- Existing Super Admin restrictions remain enforced.

### Responsive and localization

- French desktop.
- English desktop.
- Arabic RTL.
- Dark theme.
- Mobile width of approximately 390 px.
- Keyboard navigation.
- Accessible dialogs.
- No horizontal page overflow.

Preserve all 11 existing Playwright scenarios.

Use reliable readiness checks instead of arbitrary delays.

Report the complete final execution results.

If rate limiting affects fixture setup, isolate fixture traffic without weakening application security.

---

## 39. Performance and bundle budget

Preserve the Angular initial bundle warning budget of 500 kB.

Previous baseline:

429.63 kB.

Remaining baseline margin:

70.37 kB.

Lazy-load lifecycle-related components where appropriate.

Reuse shared forms and dialogs.

Do not eagerly load additional calendar packages.

Avoid N+1 queries for lifecycle history and reservation action eligibility.

Use appropriate bounded or paginated history queries if history can grow without limit.

Do not unnecessarily expand the existing calendar feed with complete lifecycle history or guest contact details.

Measure representative lifecycle endpoint durations and calendar refresh behavior locally.

Compare the existing calendar performance against Checkpoint 6.3.

Report significant regressions and their causes.

Do not invent production performance guarantees.

---

## 40. Security requirements

Preserve all existing security controls.

Verify:

- Authentication.
- Active membership.
- Role authorization.
- Tenant isolation.
- Resource authorization.
- Rowversion validation.
- Server-side transition validation.
- Input validation.
- Date validation.
- Financial snapshot protection.
- Closed-period protection.
- Audit completeness.
- Duplicate action protection.
- Safe error messages.
- Rate limiting.
- Secure refresh sessions.
- MFA requirements.

Do not log:

- Passwords.
- Access tokens.
- Refresh tokens.
- MFA secrets.
- Recovery codes.
- Unnecessary guest personal information.

Do not cache sensitive reservation responses in the PWA service worker.

Do not introduce sensitive offline lifecycle actions.

Do not weaken existing private file storage or quarantine controls.

---

## 41. Documentation deliverables

Create or update appropriate documentation, preferably:

- docs/RESERVATION_LIFECYCLE.md
- docs/CHECK_IN_CHECK_OUT.md
- docs/STAY_MODIFICATIONS.md
- docs/RESERVATION_LIFECYCLE_API.md
- docs/RESERVATION_LIFECYCLE_UI.md

Update:

- BUSINESS_RULES.md
- DATABASE_DESIGN.md
- IMPLEMENTATION_PLAN.md
- docs/PHASE_06_SPEC.md
- docs/PHASE_06_CHECKPOINTS.md
- docs/PHASE_06_RECOVERY.md
- docs/RESERVATION_BUSINESS_RULES.md
- docs/RESERVATION_CONCURRENCY_DESIGN.md
- docs/RESERVATION_MANAGEMENT.md
- docs/AVAILABILITY_ENGINE.md
- docs/CALENDAR_MANAGEMENT.md
- docs/CALENDAR_API.md
- docs/DATABASE.md
- docs/ERD.md
- docs/SECURITY.md
- docs/PROGRESS.md
- README.md

Document:

- Approved state machine.
- Fourteen approved business decisions.
- Action eligibility.
- Date and timestamp rules.
- Availability release rules.
- Commission preservation.
- Warning acknowledgement.
- Concurrency design.
- Authorization matrix.
- API contracts.
- Error codes.
- Lifecycle history.
- Future cleaning integration.
- Deferred correction policy.
- Remaining financial decisions.
- Test results.
- Known limitations.

Do not duplicate large sections unnecessarily.

Keep authoritative business rules consistent.

---

## 42. Recovery and interruption protection

Previous implementation sessions were interrupted by usage limits.

Maintain a durable checkpoint recovery record.

Update docs/PHASE_06_RECOVERY.md after each internal milestone.

Record:

- Last completed milestone.
- Current milestone.
- Implemented functionality.
- Modified files.
- Database migration status.
- Tests executed.
- Actual test results.
- Failed tests.
- Pending verification.
- Outstanding business decisions.
- Exact next implementation step.

Create docs/PHASE_06_4_SPEC.md containing the approved checkpoint specification if no equivalent durable specification exists.

Do not rely exclusively on the current agent conversation.

A new agent must be able to resume from the repository without repeating completed work.

Do not commit or push automatically unless separately authorized.

---

## 43. Required screenshots

Capture screenshots using synthetic data only.

Suggested evidence:

- phase64-pending-confirmation.png
- phase64-pending-expiration.png
- phase64-check-in.png
- phase64-cleaning-warning.png
- phase64-check-out.png
- phase64-unpaid-balance-warning.png
- phase64-no-show.png
- phase64-stay-extension.png
- phase64-early-checkout.png
- phase64-lifecycle-history.png
- phase64-calendar-actions.png
- phase64-mobile-arabic-rtl.png
- phase64-dark-theme.png

Use the existing documentation screenshot directory.

Do not expose real guest information, credentials or private documents.

Verify screenshot links.

---

## 44. Final acceptance verification

Run the complete final verification suite:

### Backend

- Locked .NET restore.
- Backend build.
- Complete SQL Server integration tests.
- Migration replay when applicable.
- Existing development database migration-history verification.
- EF Core pending-model-change verification.
- NuGet production vulnerability audit.

### Frontend

- Locked dependency installation using the approved Node version.
- Angular production build.
- Complete Angular unit tests.
- Complete Playwright Edge regression suite.
- npm production vulnerability audit.

### Runtime

- API liveness.
- API readiness.
- Angular proxy liveness.
- Angular proxy readiness.
- Local database connectivity.

### Repository

- Git diff --check.
- Documentation link verification.
- Migration and snapshot consistency.
- Review of newly introduced dependencies.
- Review of sensitive data exposure.
- Review of generated artifacts and ignored files.

Do not increase the Angular warning budget.

Do not disable rate limiting.

Do not skip existing tests.

Do not claim unexecuted tests passed.

Document any environment limitations separately from application defects.

---

## 45. Explicitly excluded functionality

Do not implement:

- General Confirmed reservation cancellation.
- Complete reservation payment management.
- Refund processing.
- Cancellation fees.
- Financial cancellation settlement.
- Automatic payment collection.
- Monthly financial closure.
- Owner payout management.
- Financial adjustment engine.
- Automatic cleaning task creation.
- Cleaning checklist management.
- Maintenance workflow.
- Complete Owner reservation portal.
- Airbnb API integration.
- Booking.com API integration.
- iCal synchronization.
- Automatic external calendar updates.
- New background job scheduling.
- Production Azure deployment.
- Unapproved lifecycle correction workflows.

These belong to later checkpoints or phases.

---

## 46. Unresolved business decisions

The fourteen business decisions provided in this specification are approved.

Do not request approval again for those same decisions.

However, request clarification before implementing genuinely unresolved cases, particularly:

1. Check-in for existing reservations on properties marked Maintenance, Unavailable, Inactive or Archived.
2. Exact date-boundary rules for release of NoShow and early-checkout nights.
3. Physical occupancy and bookability behavior for overdue CheckedIn reservations.
4. External-platform and direct-net extension pricing when the existing pricing model is insufficient.
5. Extensions involving historical closed financial periods.
6. Corrections to previously recorded lifecycle actions.
7. Same-day arrival before the suggested check-in time if additional restrictions are proposed.
8. NoShow declarations after the contractual stay has ended.

Present focused options with a recommended safe default.

Do not silently introduce new financial or operational policies.

Continue independent approved work when possible while waiting for a decision.

---

## 47. Final acceptance report

At completion, return a detailed report containing:

1. Executive summary.
2. Approved starting Git baseline.
3. Milestone status for 6.4-A through 6.4-G.
4. Implemented lifecycle transitions.
5. Implemented confirmation behavior.
6. Implemented Pending expiration behavior.
7. Implemented check-in and check-out behavior.
8. Implemented NoShow behavior.
9. Implemented availability release behavior.
10. Implemented stay extension behavior.
11. Implemented early checkout behavior.
12. Lifecycle history and audit implementation.
13. Calendar integration.
14. Authorization and tenant isolation verification.
15. Concurrency verification.
16. Database changes.
17. Migration status.
18. Backend build and test results.
19. Angular build and unit test results.
20. Playwright results.
21. Angular initial bundle size.
22. Performance observations.
23. Dependency audit results.
24. API and proxy health results.
25. Documentation changes.
26. Screenshot evidence.
27. Modified and untracked files.
28. Git status.
29. Remaining limitations.
30. Decisions requested and approved during implementation.
31. Readiness for Checkpoint 6.5.

Clearly distinguish:

- Implemented and verified.
- Implemented but not verified.
- Deferred.
- Blocked.
- Not applicable.

Do not declare Checkpoint 6.4 complete unless all mandatory acceptance requirements have passed.

---

## 48. Final execution instruction

Begin with milestone 6.4-A.

Inspect the approved baseline and existing lifecycle-related infrastructure.

Reuse the existing availability, pricing, commission, authorization, audit and calendar implementations.

Implement the checkpoint incrementally.

Preserve financial correctness, historical integrity and tenant isolation.

Keep the implementation simple, maintainable and consistent with the existing HostGrid architecture.

Update the recovery documentation continuously.

Do not start Checkpoint 6.5.

Do not push changes to the remote repository.

After completing the final acceptance report, stop and wait for explicit approval.
## Approved continuation decisions

A Manager may retain the hold or release NoShow and early-departure nights starting today in Casablanca or on a later eligible date before contractual checkout. The recorded effective boundary is authoritative immediately and requires no job. Preserve elapsed nights, dates, actual timestamps and all financial history. A NoShow after contractual checkout requires a reason and has no release.

Extensions involving closed periods are only supported when new open-period nights can be appended while preserving all protected amounts and allocations. Otherwise reject with a typed business conflict. Existing closed-period protections and the original commission rate remain authoritative. See [business rules](../BUSINESS_RULES.md).
