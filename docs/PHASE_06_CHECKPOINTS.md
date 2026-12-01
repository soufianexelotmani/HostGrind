# Phase 6 checkpoint plan

Each checkpoint starts by inspecting the worktree and the last recorded evidence. After each build, migration review or test run, record commands, counts, database status, modified files and unresolved decisions in [progress](PROGRESS.md). Keep prior tests, use disposable SQL Server fixtures and fictitious browser data, and get explicit approval before advancing. Endpoint names and future file groupings below are proposals. The tenant route prefix is `/api/v1/organizations/{organizationId}`.

| Checkpoint | Scope, dependencies and expected files | Database and API proposal | Security and acceptance | SQL Server tests | Angular tests | Playwright scenarios |
| --- | --- | --- | --- | --- | --- | --- |
| **6.0 Audit** | Approved Phase 5. Audit model, rules, alternatives and licensing. Five Phase 6 guides and progress. | Read-only catalog inspection. No new API. | Separate approved and unresolved rules, document scope and PII. Verify baseline as permitted. | Run existing fixture suite and read catalog/history. | Run existing build and unit suite. | Preserve the Phase 5 baseline and record any rerun separately. |
| **6.1 Availability** | Approved 6.0 and hold/bookability rules. Adds the booking availability service, targeted repository, SQL lock operation and typed interval response. | Existing interval indexes. Adds nullable release metadata and uncaptured commission fields. Scoped `GET /properties/{id}/availability`. | One protocol for every writer, tenant/property verification, confidential conflict responses and version checks. | All three race pairs, concurrent edits, self-exclusion, adjacency, two-property locking, rollback, timeout, cancellation, retry and isolation. | Preserve baseline. No availability screen in this checkpoint. | Run existing regression. A user-visible conflict journey becomes applicable with 6.2/6.3. |
| **6.2 Guests and bookings** | 6.1 plus approved creation and editing rules. Add guests and reservations controllers, services, repositories, DTOs, validators and mappers. Lazy Manager directory, detail and forms. | `GET/POST /guests`, `GET/PUT /guests/{id}`, `GET/POST /reservations`, `GET/PUT /reservations/{id}`. Reuse nullable pre-confirmation fields. Plan accepted nightly pricing storage. | Manager tenant scope, approved capacity, bounded server-side search, manual sources, no PII on lists beyond operational need. Demonstrate Pending blocks and edit recheck. | Tenant Guest and Property FKs, uniqueness, rowversion, capacity, actual/static pricing and locked overlap rejection. | Form, party count, quote/override, net entry, list filters, validation and conflicts. | Manager creates and edits a booking, conflict is rejected and adjacent stay succeeds. |
| **6.3 Global calendar** | 6.1 and 6.2 read feed. Lazy calendar feature, property view, portfolio filters and block dialog. | `GET /calendar`, `POST /calendar/blocks`, `PUT /calendar/blocks/{id}`, `POST /calendar/blocks/{id}/cancel`. Existing block fields for manual V1. | Date-window limits, privacy-projected feed and scoped block writes. FR/EN/AR, RTL and keyboard navigation, responsive portfolio views. | Both block race types, scoped filters, cancelled-block removal and tenant/property isolation. | Date paging, half-open rendering, filtering and loading/error states, RTL and block validation. | Manager switches portfolio/property and day/week/month views, creates block, sees conflict and cancels. |
| **6.4 Lifecycle** | 6.2 and approved arrival cutoff and exceptional release rules. Add reservation actions, audit and lifecycle controls. Commission uses the Casablanca confirmation date. | `POST /reservations/{id}/{confirm,check-in,check-out,no-show,release}` as explicit action routes. Add confirmation metadata and reuse release metadata. Pending expiry shares the approved cancellation workflow and records `PendingExpired`. | Transactional state validation, immutable rate and completed history, explicit Manager release. Cleaning remains Phase 8. | Valid/invalid transitions, date boundaries, snapshot preserved after edits, audited release, rollback and closed history. | Allowed actions by status, confirmation dialogs, conflict/stale versions, timestamp display. | Confirm, check in/out, then verify a separate NoShow stays blocked until Manager release. |
| **6.5 Recorded cash, cancellations and refunds** | 6.2/6.4 and approved due/cap/fee rules. Add payment and refund services/forms and cancellation action. | `GET/POST /reservations/{id}/payments`, `GET/POST /reservations/{id}/refunds`, `POST /reservations/{id}/cancel`. Candidate idempotency key or equivalent request receipt if required. | Keep cash and revenue independent. Use scoped permissions, explicit reason, transactional totals and protected history. | Partial receipts, verified status and balance basis, duplicate request, over-refund race, payment linkage, cancellation release and closed data preservation. | Partial payment/refund forms, amount validation, actions and history. | Record deposit, another receipt and partial refund, cancel within approved rules and check availability. |
| **6.6 Owner portal** | 6.2–6.5. Add lazy Owner routes and narrow read projections, reuse calendar and status components. | Scoped reservation detail/list and calendar read DTOs. No migration expected. | Owner sees assigned properties only and approved presentation fields. No write controls or endpoints. | Cross-owner, cross-tenant, guest redaction, blocked write and calendar scope. | DTO display, absence of management actions and localized empty states. | Owner accesses own reservation and calendar. Direct navigation to another owner's booking and mutations are rejected. RTL/mobile. |
| **6.7 Acceptance** | Approved functional checkpoints. Update release evidence, API guidance and screenshots, analyze bundle and SQL plans. | Review applied migrations and drift, no new migration unless an approved defect requires it. | Run full regression, advisories, privacy and operational checks. Preserve the 500 kB initial warning budget. | Full suite plus isolated migration replay and representative query plans. | Full suite, production bundle and lazy routes. | Full Edge suite, roles, failure flows, accessibility, responsive and RTL evidence. |

6.4 can implement confirmation and stay actions independently of cancellation accounting. If manual Pending release requires the existing mandatory cancellation record, define the approved fee representation first and share the write transaction with 6.5. Keep the endpoint disabled until that prerequisite is met.

## Internal 6.2 milestones

- **6.2-A** tenant-scoped guest directory, contact matching and reservation history.
- **6.2-B** migration, accepted nightly price and revision tables, external reference constraint and legacy replay.
- **6.2-C** Pending and direct Confirmed creation, captured commission and protected revisions.
- **6.2-D** completed historical entries with private evidence.
- **6.2-E** lazy Manager routes, forms, localized directories and screenshots.
- **6.2-F** SQL, Angular and Edge acceptance, migration and health verification.

The [recovery log](PHASE_06_RECOVERY.md) records verified milestones and rerun state.

## Internal 6.3 milestones

- **6.3-A** tenant-scoped calendar feed and daily indicators.
- **6.3-B** versioned calendar block management, protected history, SQL locking and migration replay.
- **6.3-C** lazy individual property views with FullCalendar Standard and quick actions.
- **6.3-D** Angular 30-day portfolio grid with responsive navigation and filtering.
- **6.3-E** integration, performance measurements, regression and documentation. Owner-facing calendar UI stays in 6.6.

## Internal 6.5.3 milestones

- **6.5.3-A** typed payment API client, exact backend enums and focused summary/history components.
- **6.5.3-B** payment recording with validation, PlatformPayout intent and idempotent submission.
- **6.5.3-C** atomic correction, confirmed reversal and private evidence actions.
- **6.5.3-D** FR/EN/AR payment copy, RTL, responsive and dark-theme verification.
- **6.5.3-E** 16 targeted Angular tests, full 51/51 unit suite, 13/13 Edge regression, 12 synthetic screenshots and documentation.

### Internal 6.5.4 milestones

- **6.5.4-A** shared cancellation workflow, typed client and exact backend DTO fields.
- **6.5.4-B** eligibility, form validation, financial context and labelled estimate.
- **6.5.4-C** explicit confirmation, replay/retry handling and authoritative outcome.
- **6.5.4-D** lifecycle, financial, calendar and role integration with FR/EN/AR, RTL and theme support.
- **6.5.4-E** 23 targeted Angular tests, full 74/74 suite, 13/13 Edge regression, 11 synthetic screenshots and documentation.

### Internal 6.5.5 milestones

- **6.5.5-A** focused refund summary, history, workflow, form, evidence components and typed client.
- **6.5.5-B** authoritative eligibility, optional linked payment, confirmation and exact request DTO.
- **6.5.5-C** idempotent retry, ambiguous-failure reconciliation, evidence partial success and typed errors.
- **6.5.5-D** FR/EN/AR, RTL, responsive and theme verification with 13 synthetic screenshots.
- **6.5.5-E** 30 targeted Angular tests, full 104/104 suite and 13/13 Edge regression.

### Internal 6.5.6 milestones

- **6.5.6-A** financial test inventory and rule-to-test traceability matrix.
- **6.5.6-B** scoped operation coordinator for ambiguous payment, correction, reversal, cancellation and refund operations.
- **6.5.6-C** explicit reconciliation with no durable intent storage and no invented replay for unsafe endpoints.
- **6.5.6-D** 14 safety tests, complete 118/118 Angular suite, 13/13 Playwright baseline and minimal frontend defect corrections.

Financial Playwright acceptance is 6.5.7. See [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md), [refund management](RESERVATION_REFUNDS.md), [cancellation management](RESERVATION_CANCELLATIONS.md), [payment management](RESERVATION_PAYMENTS.md) and the [financial UI record](RESERVATION_FINANCIAL_UI.md).

### 6.5.6-R · Durable financial reconciliation

The project owner approved Option B to address the full-browser-reload limitation before 6.5.7, then approved D01–D06 and authorized R.1 persistence. The native SQL checks passed. Acceptance recovery confirmed a Windows Code Integrity block before xUnit test discovery. R.1 acceptance remains pending. R.2 atomic integration is implemented and build/static-verified under the owner's test-execution waiver; R.3 recovery API is implemented under the owner's lightweight verification policy and build/static-verified; R.4 Angular, R.5 failure and browser acceptance, and R.6 full regression remain pending. 6.5.7 is blocked until R.6 is accepted. [Audit](PHASE_06_5_6_R_TECHNICAL_AUDIT.md) · [Design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md) · [Acceptance plan](PHASE_06_5_6_R_ACCEPTANCE_PLAN.md) · [R.1 verification](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md) · [R.2 integration](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md) · [R.3 recovery API](PHASE_06_5_6_R3_RECOVERY_API.md)


R.1 final acceptance remains pending verification of the owner-reported approved-host targeted and unfiltered runs against the current worktree. R.2 remains on hold. [Final evidence review](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md#final-acceptance-evidence-review--2026-11-30)


R.1 was accepted by owner exception on compilation and native SQL evidence. R.2 internal integration is implemented and build/static-verified under the owner's test-execution waiver. R.3 recovery API is implemented under the owner's lightweight verification policy and build/static-verified; automated runtime verification remains outstanding. R.4 Angular durable recovery is implemented and build/static-verified under the lightweight policy; the R.4.1 mandatory preparation cutover is implemented at the shared mutation-service boundary. R.5 static hardening is complete with two confirmed defect fixes; R.6 implementation closure is recorded and runtime acceptance remains outstanding. 6.5.9 is complete for development acceptance; 6.6 requires separate owner approval. [R.2 integration](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md) · [R.3 recovery API](PHASE_06_5_6_R3_RECOVERY_API.md) · [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md) · [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md) · [6.5.9 closure](PHASE_06_5_9_FINAL_FINANCIAL_ACCEPTANCE.md) · [R.3 recovery API](PHASE_06_5_6_R3_RECOVERY_API.md) · [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md)

## Checkpoint 6.6.1 Owner reservation portal API

Read-only Owner reservation listing/detail/cancellation/financial reads under `.../owner/reservations`, reusing authoritative services with minimal DTOs; Owner scope re-enforced server-side; no Owner mutation; no migration. Build/static verified; runtime matrix not claimed. Angular not started. See [6.6.1 Owner reservation API](PHASE_06_6_1_OWNER_RESERVATION_API.md).

## Checkpoint 6.6.1-A Owner API privacy hardening

Approved O01–O04. Confirmed legacy bypass `GET .../payments` `PaymentView` + `GET .../refunds` `RefundView` restricted `[Authorize(TenantManager)]`; `GET .../evidence` no-store+nosniff. Owner minimized `/owner/...` + `OwnerLifecycle*`. No raw `recordedBy`/`actorId`/`rowVersion`/`evidenceFileId`/`PreparedIntent`. `GET /calendar-blocks/{id}` Manager; `GET /calendar` Owner-minimized; evidence no-store. No Owner guest PII. No migration. Build/static verified; `RUNTIME_NOT_VERIFIED` A–P. See [6.6.1-A privacy hardening](PHASE_06_6_1_A_OWNER_PRIVACY_HARDENING.md).

## Checkpoint 6.6.2 Owner reservation list & details

Angular read-only `/owner/reservations` + `/owner/reservations/:id`; dedicated `OwnerReservationPortalApi`; list/filter/sort/server pagination; stay/property; `FinancialSummaryView`; `OwnerCancellationView`; `OwnerLifecycle*`; no Manager DTOs; no Owner mutation; no 6.6.3. TD-027 removes Owner `reason`/`reference`. `VERIFIED_BUILD` Node24.15.0; `owner-pages` 5; full `npm test` RED existing 44/88. See [6.6.2 Owner reservation UI](PHASE_06_6_2_OWNER_RESERVATION_UI.md).

## Checkpoint 6.6.3 Owner calendar, payment/refund history, cancellation and evidence

Approved bounded read-only 6.6.3. `/owner/calendar`,`/owner/calendar/:propertyId`,`OwnerCalendarPage`,`CanManage=false`,`readonly=true`,`roleGuard`. Reuse `GET .../calendar`,`GET .../calendar/summary`,`PropertyCalendar`,`CalendarView`,`CalendarSummary`,`CalendarBlockReason`,`CalendarBlockStatus`,`CalendarHold`, authorized `GET .../properties?size=100&archived=false`; no `ownerId`,`blockReason`,`operationalDetails`,`canEdit`,`canCancel`,`canViewDetails`,`ownerName`,`guestName`,`legacyReason`,`description`,`version`,`rowVersion`, no `CalendarBlocks*`, no reservation/availability writes, no `/manager`. half-open `[start,end)`, server holds, `@defer`,`@empty`,`@if`,`@for`,FR/EN/AR RTL responsive, stale `generation`,`switchMap`,`takeUntilDestroyed`,`EMPTY`, clear private. `OwnerReservationPortalApi` adds `GET O/{id}/financial-summary`,`GET O/{id}/payments`,`GET O/{id}/refunds`,`GET O/{id}/cancellation`, evidence `GET .../payments/{paymentId}/evidence`,`GET .../refunds/{refundId}/evidence`; `FinancialSummaryView`,`OwnerPaymentView`,`OwnerRefundView`,`OwnerCancellationView`,`Page`, no `PaymentView`/`RefundView`, no mutation, no `evidenceFileId`, no `PreparedIntent`, no `PaymentIntent`, no `PaymentApi`/`RefundApi`. `OwnerReservationDetailPage` `@empty`, paged history, cancellation, `hasEvidence`, safe `Blob`,`URL.createObjectURL`,`URL.revokeObjectURL`,`a.download`, localized unknown/errors, no auto-refund, no `notes`,`reason`,`reference`,`recordedBy`,`actorId`,`rowVersion`, raw technical IDs, no private persistence, no upload. `MAD`,`Intl`, null unknown, original/current/cash, `commissionRateSnapshot`,`originalCommissionAmount`,`commissionAmount`,`currentNetPlatformRevenue`,`balanceVerified`,`PaymentStatus`,`PartiallyRefunded`, no client financial calc, `ownerShareBeforeCharges` not final profit/payout. **TD-023**, **TD-026**, **TD-027**, **TD-028**, **TD-029**; TD-024/TD-025. `VERIFIED_BUILD`+`VERIFIED_STATIC`+`IMPLEMENTED`,`RUNTIME_NOT_VERIFIED`, no `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED`, no `DECISION_REQUIRED`, no `DEFECT_FIXED`. `dotnet build`0/0; `dotnet test`RED64/117/181; Node24.15.0 build0/0 initial431.90/115.49+500kB; `owner-pages`5; full `npm test`RED43/89/132 baseline44/88 no weakening; `git diff --check`; no `HostGridDb`, no migration14; no staging/commit/push/deploy; no 6.6.4/6.7/Phase7. See [6.6.3](PHASE_06_6_3_OWNER_CALENDAR_FINANCIAL_UI.md).

## Checkpoint 6.6.4 Owner portal acceptance and closure

Final acceptance only. No new business feature. `VERIFIED_BUILD`+`VERIFIED_STATIC`+`IMPLEMENTED`,`RUNTIME_NOT_VERIFIED`, no `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED`, no `DECISION_REQUIRED`, no `DEFECT_FIXED`. Backend triage 64: 63 durable-preparation contract mismatch + 1 migration fixture count. Frontend triage 43: legacy financial mutation contract. Static authorization/privacy/financial/session/localization review only. Builds 0/0; initial431.90/115.49; tests RED preserved; no weakening; docs links0; migration14; no `HostGridDb`. TD-001,TD-002,TD-012,TD-023,TD-026,TD-027,TD-028,TD-029 reconciled; TD-024/TD-025 resolved; TD-027 resolved; no TD-030. No 6.7/Phase7. See [6.6.4](PHASE_06_6_4_OWNER_PORTAL_ACCEPTANCE.md).

## Checkpoint 6.7 Phase 6 final closure and Phase 7 readiness

Consolidation only. No new business feature. `IMPLEMENTATION_COMPLETE_FOR_DEVELOPMENT`, `VERIFIED_BUILD`+`VERIFIED_STATIC`, `RUNTIME_NOT_VERIFIED`, no `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED`, no `DECISION_REQUIRED`, no `DEFECT_FIXED`. Final docs: `PHASE_06_FINAL_ACCEPTANCE.md`, `PHASE_07_HANDOFF.md`. Builds0/0; initial431.90/115.49; tests RED preserved; docs links0; migration14; no `HostGridDb`. TD-001,TD-002,TD-012,TD-023,TD-026,TD-027,TD-028,TD-029 reconciled; TD-024/TD-025 resolved; no TD-030. No Phase7 implementation. See [final acceptance](PHASE_06_FINAL_ACCEPTANCE.md) and [Phase 7 handoff](PHASE_07_HANDOFF.md).
