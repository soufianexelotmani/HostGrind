# Phase 6 recovery

## Checkpoint 6.1 · Availability and concurrency · 2026-11-27

The repository had no standalone root specifications. The companion pack held the only copies, including the 6.0 amendments. Imported the eight source specifications and added 6.1 decisions to the repository copies. Use the root files for subsequent changes.

Implemented scoped GET availability, server-side overlap queries, transaction-owned property locks, booking admission and release primitives, Pending move support, and shared protection for property status/capacity writes. Added SQL Server acceptance cases against production services and a real bearer-token HTTP test. See [the engine](AVAILABILITY_ENGINE.md) and [progress](PROGRESS.md).

Initial backend build and locked restore succeeded with NU1900 from the restricted advisory endpoint. Generated `20261127133709_BookingAvailabilityFoundation` and reviewed the forward SQL. Local preflight confirmed five applied migrations and zero existing reservations. Forward SQL keeps the existing commission values and precision, adds nullable release data, and issues no data update or delete. Continue with isolated migration replay, SQL acceptance and full regression before accepting 6.1.

The isolated replay preserved a seeded nonzero rate and amount. The migration was then applied to HostGridDb. EF and SQL both showed six entries, trusted release constraint and no model drift. Angular build and **26 of 26** unit tests passed at **420.71 kB**. The first complete Edge run passed **9 of 9** with direct and proxied health checks. Added forced tenant/property range seeks after observing cross-property contention from a sparse-table scan, and normalized SQL driver's cancellation result. The full backend run also exposed a Phase 5 compatibility issue in authorization ordering. Scoped property-write denial continues to return the established 404.

## Files changed by 6.1

- Root specifications added are `AGENTS.md`, `ARCHITECTURE.md`, `AZURE_DEPLOYMENT.md`, `BUSINESS_RULES.md`, `DATABASE_DESIGN.md`, `DESIGN_SYSTEM.md`, `IMPLEMENTATION_PLAN.md` and `MASTER_PROMPT.md`.
- New backend files are `DTOs/Booking/AvailabilityModels.cs`, `Options/AvailabilityOptions.cs`, `Repositories/AvailabilityRepository.cs`, `Services/AvailabilityTransactions.cs`, `Services/PropertyAvailability.cs`, and the `BookingAvailabilityFoundation` migration and designer. Updated `Program.cs`, `Controllers/PropertiesController.cs`, `Data/Configurations/BookingConfigurations.cs`, the EF snapshot, `Entities/Booking/BookingEntities.cs`, both security exception files, and `Services/PortfolioAccess.cs`, `PortfolioAudit.cs` and `PropertyPortfolioService.cs`.
- Added `tests/HostGrid.Persistence.Tests/AvailabilityTests.cs`. Extended the existing test factory and SQL fixture in `AuthenticationTests.cs` and `SqlServerFixture.cs`. The migration-preservation case replays the upgrade in a separate test catalog starting at the previous migration.
- Added this file and [AVAILABILITY_ENGINE.md](AVAILABILITY_ENGINE.md). Updated [PROGRESS.md](PROGRESS.md), [DATABASE.md](DATABASE.md), [ERD.md](ERD.md), [RESERVATION_BUSINESS_RULES.md](RESERVATION_BUSINESS_RULES.md), [RESERVATION_CONCURRENCY_DESIGN.md](RESERVATION_CONCURRENCY_DESIGN.md), [PHASE_06_SPEC.md](PHASE_06_SPEC.md), [PHASE_06_CHECKPOINTS.md](PHASE_06_CHECKPOINTS.md) and [PHASE_06_TECHNICAL_AUDIT.md](PHASE_06_TECHNICAL_AUDIT.md).

No frontend, lockfile, or earlier migration changes were needed for this checkpoint. The existing production malware scanning and operator-assisted MFA recovery blockers remain. The installed SDK is 11.0.100 and the app targets .NET 10. A matching SDK is still a toolchain prerequisite.

## Final backend verification

`dotnet restore --locked-mode` and `dotnet build --no-restore` passed. The advisory endpoint remained inaccessible (NU1900). `dotnet test --no-build --no-restore` passed **64 of 64** in 2 minutes 7 seconds with zero skipped. This includes the two previously failing Owner HTTP denial cases. The 22 added cases cover range boundaries, realistic status and release history, all three overlap pairings, concurrent revisions and moves, property changes, separate properties, cancellation, timeout, retry and tenant-scoped reads. See [concurrency evidence](RESERVATION_CONCURRENCY_DESIGN.md).

## Final browser verification and handoff

All nine Edge scenarios passed against the final backend build using fictitious fixtures and a separate LocalDB catalog. Direct API and Angular-proxied liveness and readiness returned HTTP 200. The Angular production bundle is 420.71 kB under the unmodified 500 kB warning budget, and all 26 unit tests passed.

Checkpoint 6.1 is complete. Checkpoint 6.2 can wire authorized guest and normal booking management to this service after approval. The complete historical entry workflow, edits to existing nightly history, manual Pending expiry, confirmation and lifecycle endpoints, and exceptional early release rules remain listed in [reservation business rules](RESERVATION_BUSINESS_RULES.md).

## Checkpoint 6.2 · Guests and reservations · 2026-11-27

The project owner approved 6.1, the ten 6.2 decisions and the allocation, commission rounding and historical evidence rules. The existing 6.1 coordinator is used by normal and historical reservation writes. The new migration is `20261127142833_GuestReservationManagement`. Read-only local preflight found zero booking and guest rows, six migrations and no new-uniqueness collisions. Do not advance to 6.3 before explicit approval.

Milestones 6.2-A through D passed five focused SQL tests, including isolated migration replay and concurrent route writes. The local migration was applied and verified with seven recorded migrations and no model drift. 6.2-E built at 421.72 kB. 6.2-F is rerunning full SQL, Angular and Edge acceptance. Earlier failures were limited to migration-fixture schema selection, Angular test translations and a browser locator that initially selected a column-visibility checkbox. See [progress](PROGRESS.md).

The full SQL Server run passed 69 of 69 and the Angular unit suite passed 30 of 30. The first Edge run preserved all nine previous scenarios. The new scenario is being rerun after improving its navigation selector. A later successful locked restore reached the NuGet feed. The explicit direct and transitive API audit and the npm production audit reported zero findings.

### Files changed in 6.2

- Backend controllers `GuestsController.cs` and `ReservationsController.cs`; booking DTOs `GuestModels.cs` and `ReservationModels.cs`; `GuestMapper.cs`, `ReservationMapper.cs`, `GuestRepository.cs`, `ReservationRepository.cs`, `GuestValidation.cs` and `ReservationValidation.cs`.
- New services `GuestManagement.cs`, `ReservationManagement.cs`, `ReservationConfirmation.cs`, `ReservationPricing.cs` and `ReservationEvidence.cs`. Reused and updated `PortfolioAccess.cs`, `PortfolioAudit.cs`, `PropertyAvailability.cs`, `PropertyPricing.cs` and API registration in `Program.cs`.
- Updated `BookingEntities.cs` and `BookingConfigurations.cs`; added the incremental `GuestReservationManagement` migration, designer and EF snapshot changes. Existing six migrations were preserved.
- Angular lazy booking routes, guest and reservation pages, translations, typed models and tests in `frontend/src/app/features/bookings/`. Updated `app.routes.ts`, `core/config/navigation.ts` and `core/config/ui-translations.ts`. Added `frontend/e2e/bookings.spec.ts` and synchronized upload assertions in `frontend/e2e/private-files.spec.ts`.
- Updated `frontend/src/styles.css` so long booking references wrap at narrow widths and in RTL.
- Added `ReservationManagementTests.cs` and adjusted only schema-specific setup or expected table count in the prior `AvailabilityTests.cs` and `PersistenceTests.cs`. Property and guest authorization still uses the existing test factory.
- Added [guest management](GUEST_MANAGEMENT.md), [reservation management](RESERVATION_MANAGEMENT.md), [pricing](RESERVATION_PRICING.md), [historical entry](HISTORICAL_RESERVATIONS.md) and fictitious screenshots. Updated the README, the three root business/database/plan specifications, and the Phase 6, availability, database, ERD and progress guides.

For the live booking scenario, set `HOSTGRID_E2E_BOOKING_MANAGER_RECOVERY_CODE` to an unused recovery code and `HOSTGRID_E2E_BOOKING_PROPERTY` to a fixture property in the Manager's organization. The fixture should be Active with capacity for at least one guest, have a base price and an 18.5% effective commission on the current business date and on 2025-08-30. Use the existing Manager and private-files Owner environment settings. Set `HOSTGRID_BOOKING_SCREENSHOT_DIR` to capture the screens. Run all tests with the application authentication rate limit active and allow one full window between real account provisioning and the browser suite.

Final .NET build passed with zero warnings and errors. The full SQL Server suite passed **70 of 70** with zero skipped in 4 minutes 13 seconds. The six added SQL cases cover the guest workflows and privacy, Pending and Confirmed transactions, legacy replay, simultaneous overlaps and external reference uniqueness, revised and retained night prices, and historical PDF protection. The Angular production rebuild after the heading fix measured **421.78 kB**.

The final Angular run passed **30 of 30**. The new Edge journey passed on the final build in 12.6 seconds and produced all ten [screenshots](RESERVATION_MANAGEMENT.md). The combined Edge run had one existing-scenario failure from HTTP 429. The existing scenarios are being verified separately with a fresh rate-limit window.

The separate baseline run passed **9 of 9** live Edge scenarios in 48.2 seconds. Across the final two runs, all ten scenarios passed on the final build. API liveness and SQL readiness returned 200 both directly and through the Angular proxy. Git diff and documentation link checks passed.

**Checkpoint 6.2 is complete.** Checkpoint 6.3 can build the calendar and manual blocking interface on the existing availability service after approval. Pending-to-Confirmed, stay lifecycle, manual expiry, payments, refunds and the Owner reservation portal remain in their approved later checkpoints. The production malware scanner, operator-assisted MFA recovery and matching .NET 10 SDK remain open.

## Checkpoint 6.3-A · Calendar feed and daily indicators · 2026-11-27

The approved starting commit is `3a6fe1c`. Implemented the no-store, tenant-scoped feed and selected-date summary. Booking and block display filters are independent of the authoritative hold projections. Calendar reads share the existing interval predicates and use scoped, no-tracking SQL projections. The summary counts Confirmed and CheckedIn effective nights and realized historical nights as approved. The three clarified decisions and the twelve approved business decisions are recorded in [the specification](PHASE_06_SPEC.md) and [the root rules](../BUSINESS_RULES.md).

Changed `backend/Controllers/CalendarController.cs`, `backend/DTOs/Booking/CalendarModels.cs`, `backend/Options/CalendarOptions.cs`, `backend/Repositories/{AvailabilityRepository,CalendarRepository}.cs`, `backend/Services/CalendarManagement.cs`, `backend/Program.cs`, and `tests/HostGrid.Persistence.Tests/CalendarTests.cs`. Added the [read contract](CALENDAR_API.md). This milestone required no migration or frontend changes. The locked restore and final build passed. The full SQL suite passed **73 of 73**, with zero skips. Angular production remained **421.78 kB** and **30 of 30** unit tests passed. Continue with 6.3-B and verify block writes, concurrency and migration replay before calendar acceptance.

## Checkpoint 6.3-B · Manual block lifecycle · 2026-11-27

Implemented Manager block create, read, revision and audited cancellation over the existing property transaction coordinator. All future-night changes recheck the shared overlap rules. A revision to an ongoing block preserves the original row and elapsed interval and writes the replacement inside the same transaction. A cancelled ongoing block retains elapsed nights. The API returns the replacement ID when the edit creates one.

Added `CalendarBlocksController`, `CalendarBlockManagement`, `CalendarBlockValidation` and the additive `20261127161858_CalendarBlockLifecycle` migration with designers and snapshot. Updated the booking entity and configuration, calendar DTOs and repository, shared overlap query, availability service, registration and SQL tests. See the [manual lifecycle](CALENDAR_BLOCKS.md) and [HTTP contract](CALENDAR_API.md).

The generated forward SQL adds nullable columns, three restrictive actor relationships and checked category and release boundaries. It does not rewrite legacy blocks. The first isolated replay used the wrong catalog in a test setup and was corrected. The focused SQL run passed **6 of 6** with zero skips after correction. It includes legacy replay, the ongoing revision and cancellation path, stale version rejection and conflicting HTTP write races. The complete regression and the local migration history check are tracked in the final verification entry.

## Checkpoint 6.3-C and 6.3-D · Calendar interfaces · 2026-11-27

Recovered the implemented Manager routes, deferred FullCalendar day/week/month component, Angular 30-day portfolio, filters, indicators, previews, block forms, and reservation prefill. The previously interrupted smoke run reached all three property views and the block lifecycle before stopping on a duplicate language-control locator. The current Edge scenario scopes language and theme controls to the banner and exercises keyboard date selection, French, Arabic RTL, mobile, dark mode, and Owner denial.

The UI changes are under `frontend/src/app/features/calendar/`, with integration in `app.routes.ts`, `core/config/navigation.ts`, the existing reservation form, and property details. The lockfile and installed FullCalendar manifests agree on four MIT Standard packages at `6.1.20`. The Angular adapter declares Angular peers 12 through 21. The resumed production build passed at **429.63 kB** under the existing **500 kB** warning budget. The individual property calendar remains lazy. Angular passed **34 of 34** tests, including cancellation of obsolete feed requests and preservation of hidden holds. See the [UI guide](CALENDAR_UI_GUIDE.md).

The resumed live calendar scenario passed, covering all property views, keyboard selection, reservation prefill and refresh, overlap rejection, block revision and cancellation, filtered and cancelled events, French and Arabic RTL, dark theme, mobile layout and Owner denial. It produced [13 synthetic screenshots](CALENDAR_UI_GUIDE.md#synthetic-screenshots) and the [local performance measurements](CALENDAR_MANAGEMENT.md#local-performance-measurements). The same benchmark run exposed a property selection race in the existing booking scenario. The booking test now waits for form readiness and verifies the selected value. The final regression uses the standard synthetic portfolio.

## Checkpoint 6.3-E · Final acceptance · 2026-11-27

Completed milestones 6.3-A through 6.3-E. After recovery, matched the calendar's revision eligibility to the existing reservation form and write service for legacy Confirmed reservations without stored pricing. Added the corresponding Manager read assertion in `CalendarTests.cs`. Refined `frontend/e2e/{bookings,calendar}.spec.ts` for readiness, keyboard selection and localization. Kept the recovered implementation and migration in place.

- The final locked .NET restore and build passed with zero warnings and errors. The full SQL Server suite passed **78 of 78** with zero skips in 4 minutes 22 seconds. Coverage includes replay with legacy blocks, scope and privacy, allowed categories and property states, historical cutoff and audited cancellation, competing writes, and the cancellation race where a waiting reservation uses the newly released night after commit.
- `HostGridDb` contains eight migrations through `20261127161858_CalendarBlockLifecycle`. Both inspected row counts remain zero and EF reported no pending model changes. The final health run returned HTTP 200 for liveness and readiness directly and through the Angular proxy on the existing and isolated catalogs.
- The final Angular production build was **429.63 kB** against the **500 kB** initial warning budget. Angular passed **34 of 34**. The final standard Edge run passed **11 of 11** in about 1 minute 42 seconds with rate limiting enabled. The separate benchmark run passed the calendar scenario and produced measurements and screenshots. It passed 10 of 11 overall before the booking fixture synchronization fix. npm and NuGet production audits reported zero vulnerable packages from their configured sources.
- See the [API](CALENDAR_API.md), [block rules](CALENDAR_BLOCKS.md), [performance evidence](CALENDAR_MANAGEMENT.md#local-performance-measurements), and [UI guide and screenshots](CALENDAR_UI_GUIDE.md#synthetic-screenshots). Git whitespace and local documentation link checks passed. The working baseline is `3a6fe1c` plus the local 6.3 changes. Checkpoint 6.4 awaits explicit approval, and Owner-facing calendar UI remains in 6.6.

## Checkpoint 6.4-A · Lifecycle state machine · 2026-11-27

The approved starting commit is `315c68e`. The [checkpoint specification](PHASE_06_4_SPEC.md) is preserved verbatim. Added `ReservationLifecycleRules.cs` and `ReservationLifecycleRulesTests.cs`, and routed the existing confirmation transition through the rules. Locked restore and the backend build passed with zero warnings or errors. The focused test passed and enumerated every status and action combination. Milestone A needed no database change. Continue with the locked Pending confirmation and expiration actions in 6.4-B.

The project owner clarified three policies. Check-in is blocked for Inactive or Archived properties and for Maintenance or Unavailable operational statuses. An overdue CheckedIn stay receives an operational warning while contractual availability remains authoritative. An external-platform extension with only a booking total or direct-net amount requires an explicitly entered incremental amount and accepted prices for the new nights.

## Checkpoint 6.4 · Migration continuation · 2026-11-27

Fixed `CalendarTests.cs` to seed the legacy reservation with parameterized SQL, explicitly upgrade to the eight-migration baseline, seed status history, payment and a financial night, and then apply the lifecycle migration. Build passed with zero warnings or errors and the disposable replay passed 1 of 1. The replay verified historical block details, reservation commission, tenant/property scope, status history, payment, and nightly commission allocation. Additional accepted-price and closed-ledger replay evidence remains open. Reviewed the forward SQL and applied `20261127175516_ReservationLifecycleHistory` to the existing development database. Verified nine applied migrations and no pending model changes.

The final release and closed-period extension policies are recorded in the [checkpoint specification](PHASE_06_4_SPEC.md#approved-continuation-decisions). Next expand lifecycle SQL acceptance, verify protected extension handling, and complete the shared Angular workflow and final acceptance.

Seven NoShow SQL cases passed, including release today, deferred effective release, retroactive and checkout-boundary rejection, retained holds, and post-stay declaration. The external incremental extension case passed, including a rejected mismatch leaving the rowversion unchanged and successful preservation of prior prices and the commission rate. These are focused results. Normal and late checkout, closed-ledger and race coverage, Angular integration, and full acceptance remain open. The [API notes](RESERVATION_LIFECYCLE_API.md) describe the current protected extension rejection path.

## Checkpoint 6.4-B through 6.4-G · Verification continuation · 2026-11-27

Additional lifecycle coverage was added in `ReservationLifecycleConcurrencyTests.cs`: concurrent check-in/check-out, early-arrival and property-status rejection, retained early-checkout hold release, extension overlap with reservations and calendar blocks, concurrent extensions, extension versus early checkout race, rollback after injected failure, concurrent confirmation/expiration, and calendar summary updates. The race assertion was corrected to account for which action commits. The focused Angular suite is 35/35 and the initial bundle measured 821.82 kB total (8.59 kB lazy property calendar, 308 B lazy lifecycle panel) against the 500 kB initial warning budget; the initial chunk remains under budget. Documentation now includes `RESERVATION_LIFECYCLE.md`, `CHECK_IN_CHECK_OUT.md`, `STAY_MODIFICATIONS.md` and `RESERVATION_LIFECYCLE_UI.md`. The backend full suite result is recorded in `docs/PROGRESS.md`.

## Checkpoint 6.5.2-C.4 · Private financial evidence · 2026-11-28

Implemented optional private evidence for payments and refunds without adding a second storage system or schema change. `ReservationEvidence` now exposes a financial staging path; the new `FinancialEvidence` service validates references, attaches and downloads files, and is injected into `PaymentManagement`, `RefundManagement` and `ReservationsController`. Payment/refund creation and correction reject evidence from another tenant, archived files, unreadable scans and files already attached to another record. Attach is one-time per payment/refund, rejects reversed records and runs under the existing property then `reservation-financial:{id}` locks. Owners can download evidence on their own properties but cannot upload; other Owners receive 404 and foreign tenants are rejected before the handler. Amounts, commission and financial summaries are unchanged by evidence attachment, and reversed/corrected records retain their original evidence. Audit entries: `payment_evidence_attached`, `refund_evidence_attached`.

Tests: added `FinancialEvidenceAuthorizationEnforced` and `FinancialEvidenceValidationEnforced`; strengthened `FinancialCrossTenantAccessRejected`, `FinancialOwnerReadOnlyEnforced` and `FinancialCrossReservationReferencesRejected` with reversal/correction denials, Owner payment/refund history reads, cross-tenant evidence references, reuse rejection and no-side-effect assertions. Backend build 0 warnings/0 errors. Full SQL suite **129/129 passed, 0 skipped** (7 m 4 s). EF reports no pending model changes; 13 migrations remain applied. `git diff --check` passed with only LF/CRLF conversion warnings. No commit, push, deployment or real payment provisioning was performed.

Modified/added files: `backend/Services/FinancialEvidence.cs` (new), `backend/Services/ReservationEvidence.cs`, `backend/Services/PaymentManagement.cs`, `backend/Services/RefundManagement.cs`, `backend/Controllers/ReservationsController.cs`, `backend/Program.cs`, `tests/HostGrid.Persistence.Tests/ReservationFinancialTests.cs`, `tests/HostGrid.Persistence.Tests/AuthenticationTests.cs` (test-only `DocumentBytes` option), `docs/PHASE_06_5_2_FINANCIAL_SECURITY.md`, `docs/FILE_STORAGE.md`, `docs/PHASE_06_RECOVERY.md`, `docs/PROGRESS.md`.

Remaining: Angular financial/evidence UI, Playwright evidence scenarios, screenshots, performance, lock-timeout and independent-reservation concurrency coverage, full migration replay.

## Checkpoint 6.5.2-D · Database migration replay and legacy upgrade verification · 2026-11-28

Checkpoint 6.5.2-D completed the database migration verification opened at Checkpoint 6.5.2-C.4. Added `tests/HostGrid.Persistence.Tests/MigrationReplayTests.cs` with two SQL Server integration tests on disposable catalogs.

- `FinancialMigrationsFreshReplay`: fresh catalog, `MigrateAsync()` from empty, exactly 13 applied migrations ending at `20261128131537_FinancialIdempotencyIndex`, no pending migrations, module schemas, financial tables and columns, foreign keys, check constraints, filtered unique idempotency indexes and closure triggers verified, representative financial writes accepted and rejected (duplicate idempotency 2601/2627, cross-tenant FK 547, invalid amount 547).
- `FinancialMigrationsLegacyUpgrade`: catalog migrated only to baseline `20261127175516_ReservationLifecycleHistory`, legacy rows inserted through raw SQL on baseline-only columns, pre-upgrade values captured, four remaining financial migrations applied, original identifiers/ownership/amounts/commission/nightly/closure values preserved and new metadata initialized per approved defaults.

Final results: backend build 0 warnings/0 errors; full SQL suite **131/131 passed, 0 skipped** (6 m 20 s); EF reports no pending model changes; `git diff --check` passed with only LF/CRLF conversion warnings; no commit, push, deployment or real payment provisioning.

Modified/added files: `tests/HostGrid.Persistence.Tests/MigrationReplayTests.cs` (new), `docs/PHASE_06_5_2_MIGRATION_VERIFICATION.md` (new), `docs/PHASE_06_RECOVERY.md` and `docs/PROGRESS.md`.

Remaining: final backend acceptance, Angular financial/evidence UI, Playwright evidence scenarios, screenshots, performance, lock-timeout and independent-reservation concurrency coverage, final Phase 7 settlement acceptance.

## Checkpoint 6.5.1 · Financial concurrency & idempotency · 2026-11-28 (final targeted correction complete)

Reversal and correction now acquire the reservation-financial lock. Full idempotency validation (all fields) verified. Cancellation retry safety verified. Idempotency index migration (13th). Full suite 112/112. Remaining: closed-period/security verification (6.5.2), Angular UI, E2E, docs, screenshots, performance.

## Checkpoint 6.5.2-B.2 · Refund vs correction & duplicate reversal · 2026-11-28

Added 2 concurrency tests. Full suite 118/118. Backend 0/0.

## Checkpoint 6.5.2-B.4 · Financial locking hardening & atomic rollback · 2026-11-28

Added reservation-financial lock to revision, confirmation, extension. Added FinancialPaymentCorrectionAtomicRollback test. Full suite 121/121.

## Checkpoint 6.5.2-C · Financial security tests · 2026-11-28 (finalized)

Added FinancialCrossReservationReferencesRejected test. Full suite 127/127.

## Checkpoint 6.5.2-C · Financial security tests · 2026-11-28 (complete)

Added FinancialCrossTenantAccessRejected (extended) and FinancialOwnerReadOnlyEnforced tests. Owner read access enabled on financial summary/payments/refunds (read-only). Full suite 126/126.

## Checkpoint 6.5.2-C · Financial security tests · 2026-11-28

Added FinancialCrossTenantAccessRejected test. Full suite 125/125.

## Checkpoint 6.5.2-B.5 · Final concurrency & idempotency verification · 2026-11-28

Added 3 tests (cancellation vs confirmation, cancellation vs check-in, stale rowversion idempotency). Full suite 124/124. Backend 0/0.

## Checkpoint 6.5.2-B.3 · Refund vs cancellation & payment vs revision · 2026-11-28

Added 2 concurrency tests. Full suite 120/120.

## Checkpoint 6.5.2-B · Cross-operation financial concurrency · 2026-11-28

Added FinancialPaymentVersusCancellation test. Full suite 116/116. Backend 0/0.

## Checkpoint 6.5.2-A · Closed-period financial protection tests · 2026-11-28

Added 5 closed-period SQL tests (ClosedPeriodCancellationRejected, OpenPeriodCancellationSucceeds, ClosedPeriodPaymentAllowedAppendOnly, plus 2 more). All pass. Full suite 115/115. Cancellation closed-period guard verified. See PHASE_06_5_2_FINANCIAL_SECURITY.md.

## Checkpoint 6.5.2 · Financial security & closed periods · 2026-11-28

Completed closed-period protection for cancellation (financial_period_closed). Added financial authorization matrix and security documentation. Created PHASE_06_5_2_FINANCIAL_SECURITY.md. Full suite 112/112. Backend build 0/0.

## Checkpoint 6.5.1 · Financial concurrency & idempotency · 2026-11-28 (hotfix complete)

Completed idempotency index migration (13th migration), full idempotency validation (all fields), cancellation retry safety, and two additional SQL tests (concurrent refunds, cancellation retry). Full suite 111/111. See [PHASE_06_5_1_CONCURRENCY.md](PHASE_06_5_1_CONCURRENCY.md).

## Checkpoint 6.5.1 · Financial concurrency & idempotency · 2026-11-28

Completed financial concurrency and idempotency sub-checkpoint. Added reservation-level financial lock to PaymentManagement and RefundManagement. Added IdempotencyKey to ReservationPayment/ReservationRefund with additive migration `FinancialIdempotencyKey` (12th migration). Two new SQL tests pass. Full suite 109/109. See [PHASE_06_5_1_CONCURRENCY.md](PHASE_06_5_1_CONCURRENCY.md).

## Checkpoint 6.5-E · Financial tests and concurrency · 2026-11-28

Added `ReservationFinancialTests.cs` with 7 SQL integration tests: payment partial/full status derivation, reversal, mandatory reference scenario B (cancellation + refunds), availability release, excessive refund rejection, overpayment rejection. Full suite now 107/107. Fixed cancellation check constraint to allow Cancelled status release. Added migration `ReservationCancellationReleaseConstraint` (11th migration). HostGridDb now has 11 migrations.

## Checkpoint 6.5-B/C/D · Backend payment, cancellation, refund · 2026-11-28

Backend financial services (PaymentManagement, CancellationManagement, RefundManagement) implemented with controllers, DTOs, and additive migration `ReservationFinancialManagement` (10th migration). Payment correction (reversal+replacement) added. All 12 unresolved decisions documented with approved wording in RESERVATION_FINANCIAL_AUDIT.md. Angular cancel action integrated into lifecycle panel; financial panel scaffolded (summary, payments, refunds). Backend build 0/0, SQL 101/101, Angular 35/35. Remaining: payment/refund/cancellation Angular forms, integration tests, documentation, screenshots, performance measurements, final acceptance.

## Checkpoint 6.5-B/C/D · Backend payment, cancellation, refund · 2026-11-27

Implemented backend payment management (`PaymentManagement`), cancellation management (`CancellationManagement`) and refund management (`RefundManagement`) services with controllers and DTOs. Added additive migration `ReservationFinancialManagement` (10th migration). Extended `ReservationPayment`, `ReservationCancellation`, `ReservationRefund` entities and `PaymentMethod` enum (PlatformPayout). Added `CancellationInitiator` enum. Wired into Program.cs and ReservationsController. Added cancel action to lifecycle rules and Angular lifecycle panel (initiator, retained fee, platform fees, release decision). All 12 unresolved decisions resolved with recommended defaults. Backend build 0/0, Angular 35/35. Remaining: Angular financial summary/payment/refund UI, integration tests, documentation, screenshots, final acceptance.

## Checkpoint 6.5-A · Technical audit · 2026-11-27

Started from approved commit `474cac38fa819dd7fbd2c71fc7ba4693933e4022`. Created `docs/PHASE_06_5_SPEC.md` (full approved specification) and `docs/RESERVATION_FINANCIAL_AUDIT.md` (audit findings). Inspected existing entities: `ReservationPayment`, `ReservationCancellation`, `ReservationRefund`, `ReservationNight`, `MonthlyClosure`, `FinancialTransaction`, `StoredFile`. Identified gaps: missing recorded timestamp/actor/currency/notes/evidence/reversal linkage on payments; missing initiator/recorded timestamp/acting user/platform fees/net revenue/commission/balance on cancellations; missing method/reason/recorded timestamp/actor/evidence on refunds; `PaymentMethod` lacks `PlatformPayout`. Extended `PaymentMethod`, `ReservationPayment`, `ReservationCancellation`, `ReservationRefund` entities and added `CancellationInitiator` enum. Twelve unresolved business decisions identified and presented for clarification. Implementation of 6.5-B (payment management) is beginning.

## Checkpoint 6.4 final acceptance · 2026-11-27

- Backend: locked restore and build passed with zero warnings/errors. Full SQL suite passed 101/101 with zero skips (6 m 19 s). EF reports no pending model changes. HostGridDb retains nine migrations through `ReservationLifecycleHistory`; no reset performed.
- Angular: `npm test -- --watch=false` passed 35/35. Production build initial chunk 430.15 kB under the 500 kB budget. npm audit found 0 vulnerabilities.
- NuGet audit found 0 vulnerable packages. `git diff --check` passed (only CRLF warnings).
- Playwright Edge (historical Checkpoint 6.4 measurement): all 12 then-active scenarios passed in one run (~1.7 m) with rate limiting enabled, including the lifecycle scenario. Five lifecycle screenshots captured: pending-confirmation, check-in, stay-extension, early-checkout, lifecycle-history. The current suite discovers 13 scenarios; E.7 executed and passed all 13 with a synthetic lifecycle evidence fixture.
- Health: liveness and readiness returned HTTP 200 directly and through the Angular proxy during the run.

## Checkpoint 6.5.2-E recovery

See the [backend acceptance report](PHASE_06_5_2_BACKEND_ACCEPTANCE.md) for the SQL inventory and verified rollback fix. Resume Task 1 with refund versus cancellation and both payment versus entitlement revision orders. Complete the remaining acceptance work before requesting approval for 6.5.3.

## Checkpoint 6.5.2-E.2 financial concurrency acceptance

Both orders of refund versus cancellation and payment versus entitlement revision passed on disposable LocalDB. The [acceptance report](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e2-transaction-order-verification) records the exact HTTP outcomes and persisted state. Targeted regression passed 39/39 with zero skips. The backend build passed with NU1900 and zero errors, EF found no model drift, and the migration files were untouched. Await approval for E.3. The full SQL regression is reserved for E.7.

## Checkpoint 6.5.2-E.3 financial locking and stale version

The [acceptance report](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e3-financial-locking) records the typed financial timeout and retry, independence on shared and separate properties, a genuine stale cancellation and the mutually exclusive cancellation/extension transitions. Targeted LocalDB regression passed 22/22 with zero failures or skips. Backend build succeeded with NU1900 and zero errors, EF detected no drift, and no migration files were changed. Await approval for E.4. The full regression is reserved for E.7.

## Checkpoint 6.5.2-E.4 financial idempotency

The [idempotency acceptance results](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e4-idempotency-acceptance) establish payment and refund replay, conflict, authorization, rollback and scoped uniqueness. The targeted LocalDB suite passed 25/25, without skips. Equivalent cancellation replay is verified. A changed cancellation replay still returns the persisted original without mutation. Resolve the desired response for divergent cancellation content before approving E.5. Full SQL regression remains scheduled for E.7.

## Checkpoint 6.5.2-E.4 cancellation replay finalization · 2026-11-29

The owner approved 409 idempotency_conflict for divergent normalized cancellation replays. Equivalent replays retain 200 even with an obsolete version. A stale first attempt retains 409 availability_stale. Legacy replay preserves recorded facts and does not backfill missing metadata. Final targeted LocalDB regression passed 26/26 without skips. Build and EF checks passed. See the [acceptance report](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#owner-approved-cancellation-replay-finalization--2026-11-29). Await approval for E.5.

## Checkpoint 6.5.2-E.5 closed-period protection · 2026-11-29

E.5 protects actual cash dates for payment, settlement refund, reversal and correction while preserving closed economic history. The targeted LocalDB batch passed 25/25 without skips. See the [closed-period acceptance matrix](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e5-closed-financial-period-protection). Await approval for E.6. Keep the full SQL regression for E.7.

## Checkpoint 6.5.2-E.6 compliance matrix · 2026-11-29

The [compliance matrix](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md) records all thirty rules and the separate E.4 clarification. Exact reference, fund holder/direct-net and Pending cancellation tests passed. Targeted SQL passed 58/58 and Angular passed 35/35 on rerun. Build and EF checks passed. The approved direct-net behavior remains in place. Clarify whether to supersede it and how zero entitlement ranks after a complete refund before approving E.7.

## Checkpoint 6.5.2-E.6 finalization · 2026-11-29

Direct-Net unknown balances and actual full-refund precedence are verified. The final targeted LocalDB suite passed 76/76. Backend build, EF verification and Angular build and unit tests passed. The [matrix](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md) then recorded two remaining approval decisions: linked payment correction policy and explicit PlatformPayout receipt versus transfer intent. **Superseded by the final closure below.**

## Checkpoint 6.5.2-E.6 final closure · 2026-11-29

The owner approved the V1 linked-refund restriction and the explicit PlatformPayout intent. S07 now rejects reversal and replacement of a payment with an active explicitly linked refund with 409 `payment_linked_to_refund`; no replacement, partial reversal, refund reassignment or mutation audit is produced, and the original payment, refund, link, amounts, status and rowversion are preserved. Controlled refund reassignment is a Phase 7 limitation.

`PaymentWrite` now accepts an optional `intent`. A new PlatformPayout requires `NewGuestReceipt`; `ExistingFundsTransfer` returns 409 `financial_transfer_not_supported`, a missing intent returns 400 `payment_intent_required` and an invalid value returns 400 `payment_intent_invalid`. Historical PlatformPayout records remain replayable without a stored intent, and a divergent transfer declaration returns 409 `idempotency_conflict`. Correction and replacement apply the same rule. No schema change or migration was needed; the intent is validated at request time and is not persisted, so it remains a user assertion.

Eight PlatformPayout tests were added and the S07 test was strengthened. The final targeted LocalDB regression passed **96/96 without failures or skips** (6 min 55 s). Backend build passed with zero warnings and errors, EF reported no pending model changes, Angular production build passed at 430.18 kB and unit tests passed 35/35 on Node 24.15.0 with `NODE_OPTIONS=--no-experimental-webstorage`. Git diff check passed with line-ending warnings only. Thirteen migrations remain and `HostGridDb` was not reset. The full 131-test SQL baseline remained the E.7 gate. See the [acceptance report](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e6-final-closure--2026-11-29). E.6 was approved.

## Checkpoint 6.5.2-E.7 final backend acceptance · 2026-11-29

The owner authorized E.7 after approving E.6. The approved baseline `474cac38fa819dd7fbd2c71fc7ba4693933e4022` and all uncommitted 6.5 work were preserved; no code, schema or migration changed in E.7.

Locked restore and complete build passed: `dotnet restore HostGrid.slnx --locked-mode` exit 0, `npm.cmd ci` exit 0, `dotnet build HostGrid.slnx --no-restore` exit 0 with zero warnings and errors. The mandatory full LocalDB suite passed **171/171, zero failed, zero skipped** (11 min 39 s), including all financial reference scenarios, concurrency, idempotency, closed periods, authorization and both migration replay tests. The 131-test figure is a historical checkpoint baseline; it was not incremented arithmetically.

Angular built at 430.18 kB initial / 115.15 kB transfer under the 500 kB budget and passed 35/35 unit tests on Node 24.15.0 without the earlier Node 26 option. The existing Edge Playwright suite passed 13/13 with rate limiting enabled, a disposable LocalDB catalog and Mailpit. Direct and proxied liveness/readiness returned HTTP 200; direct OpenAPI and Scalar returned HTTP 200. NuGet audit found no vulnerable direct or transitive packages; npm production audit found zero vulnerabilities, with 16 moderate development-tooling advisories recorded separately. EF reported no pending model changes, `HostGridDb` retains thirteen applied migrations and was not reset.

Documentation links were checked across 52 Markdown files: 301 relative links, zero broken. Git review found 59 status entries, zero whitespace errors (25 line-ending warnings), no secret-pattern hits and no unintended database, key or environment files. The [final acceptance matrix](PHASE_06_5_2_BACKEND_ACCEPTANCE.md#checkpoint-652-e7-complete-regression-and-final-acceptance--2026-11-29) records E.1–E.7 as accepted, the unchanged 26/0/0/4/0/0 decision classification, production risk-register limitations, and the mandatory 6.5.3–6.5.5 Angular financial UI and FR/EN/AR localization work. E.7 was subsequently accepted and 6.5.3 was authorized.

## Checkpoint 6.5.3 payment management UI · 2026-11-29

The owner authorized 6.5.3 after accepting E.7. No backend source, schema, migration or financial rule changed; the 171/171 E.7 regression remains the accepted backend baseline. The financial panel was split into focused standalone components with a typed `PaymentApi`, exact backend enum constants, shared table/form/modal components and a merged FR/EN/AR Transloco namespace. New payment recording, PlatformPayout intent, atomic correction, confirmed reversal, private PDF evidence and authoritative reloads are implemented; unknown Direct-Net values render as localized unknown rather than zero.

Targeted Vitest coverage added 16 payment UI tests; the complete Angular suite passed **51/51** in 11 files. Production build passed at **430.39 kB initial / 115.18 kB transfer** with a lazy `financial-panel` chunk of about 74.8 kB, below the unchanged 500 kB budget. Existing Edge regression passed **13/13** with rate limiting enabled. A disposable LocalDB, Mailpit and synthetic accounts were used for manual UI verification; twelve screenshots are recorded in `docs/screenshots/phase653-*.png`. Production npm audit reported zero vulnerabilities; 16 moderate development-tooling advisories remain as previously recorded. See the [payment UI guide](RESERVATION_FINANCIAL_UI.md) and [payment contract](RESERVATION_PAYMENTS.md). Cancellation UI was subsequently authorized and completed in 6.5.4; refund UI (6.5.5) has not started.

## Checkpoint 6.5.4 cancellation management UI · 2026-11-29

The owner authorized 6.5.4 after accepting 6.5.3. The accepted backend, payment interface and 171/171 SQL baseline were preserved. A shared `CancellationWorkflow` replaced the inline lifecycle form and serves the lifecycle panel, financial panel and calendar preview. It uses the accepted `/cancel` and `/cancellation` routes with exact fields, requires reason and explicit initiator, validates fees, presents a labelled estimate before submission and authoritative outcome after success, and preserves original request content for ambiguous retry. FR/EN/AR, RTL, responsive layouts and dark theme were verified.

Targeted Vitest coverage added **23/23** tests; the complete Angular suite passed **74/74** in 12 files. Production build passed at **430.31 kB initial / 115.21 kB transfer**, with a lazy `financial-panel` chunk of about 76.25 kB raw / 15.53 kB transfer, below the 500 kB budget. Existing Edge regression passed **13/13** with rate limiting enabled. Manual verification used a disposable LocalDB catalog, Mailpit, fictitious accounts and eleven `phase654-*.png` screenshots. Production npm audit 0; 16 moderate development advisories remain. See [cancellation management](RESERVATION_CANCELLATIONS.md). 6.5.5 was subsequently authorized and completed.

## Checkpoint 6.5.5 refund management UI · 2026-11-30

The owner authorized 6.5.5 after accepting 6.5.4. Accepted backend, payment UI and cancellation UI were preserved. The inline refund form was replaced by focused refund components and a typed client using the exact accepted routes and DTO fields. Eligibility comes from authoritative refund payable, unknown values remain unknown, linked payments are optional and non-reversed, confirmation is explicit, one idempotency key is preserved after ambiguous failure, and evidence upload failure after successful recording is handled as partial success. FR/EN/AR, RTL, responsive widths and dark theme were verified.

Targeted Vitest coverage added **30/30** tests; the complete Angular suite passed **104/104** in 13 files. Production build passed at **430.35 kB initial / 115.22 kB transfer** with a lazy `financial-panel` chunk of about 96.66 kB raw / 17.35 kB transfer, below the 500 kB budget. Existing Edge regression passed **13/13** with rate limiting enabled. Manual verification used a disposable LocalDB catalog, Mailpit and fictitious accounts; thirteen `phase655-*.png` screenshots were captured. Production npm audit 0; 16 moderate development advisories remain. See [refund management](RESERVATION_REFUNDS.md). 6.5.6 was subsequently authorized and completed.

## Checkpoint 6.5.6 Angular financial acceptance · 2026-11-30

Confirmed the unsafe ambiguous-operation risk: discarding a refund form after a lost response allowed a new key and possible duplicate recording. Added a narrowly scoped in-memory `FinancialOperationCoordinator` preserving exact keys, bodies and states across dialog close, tab switch and in-app component recreation for payment, correction, reversal, cancellation and refund operations. Full browser reload remains an accepted limitation; no operation-status endpoint or schema change was added.

Targeted financial suite **83/83**, including 14 new safety tests. Complete Angular suite **118/118** across 14 files in 78.15 s. Production build **430.23 kB initial / 115.05 kB transfer**, lazy `financial-panel` chunk 102.42 kB raw / 18.19 kB transfer. Existing 13-test Edge regression passed on final execution after harness-only cleanup; the earlier 9/4 execution and its causes are recorded in [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md). npm production audit 0; 16 moderate development advisories. 6.5.7 has not started.

### Final safety closure · 2026-11-30

Removed acknowledgement-based clearing, added replay-only success semantics, cross-operation blocking, replay error classification and user/session isolation. Fixed dynamic localization of PaymentSummary and PaymentHistory and added midpoint rounding evidence. Final targeted financial suite **97/97** and complete Angular suite **132/132** across 14 files; production build **430.25 kB initial / 115.04 kB transfer**. Existing Edge regression rerun **13/13**. Full browser reload remains a limitation requiring approval for any durable registry or status endpoint. See [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md#final-safety-closure--2026-11-30).

## Checkpoint 6.5.6-R.0 · 2026-11-30

The project owner approved Option B and authorized the audit and design only. A lost response followed by full browser reload can still leave a Manager without the original key or body. The initial checkout was clean at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` on `main`, with the 127-file delta now committed above the expected earlier HEAD. Source inspection found 13 migrations. Resume by reviewing the approved scope and design decisions with the project owner before R.1. Keep 6.5.7 blocked until R.6 acceptance. [Audit](PHASE_06_5_6_R_TECHNICAL_AUDIT.md) · [Design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md) · [Acceptance plan](PHASE_06_5_6_R_ACCEPTANCE_PLAN.md)

## Checkpoint 6.5.6-R.1 · 2026-11-30

D01–D06 were approved. The registry entity, codec, EF configuration, migration `20261130133547_DurableFinancialOperationRegistry` and SQL/codec tests are in the worktree. Review native verification evidence and resume with the targeted then unfiltered xUnit suites on a host where the runner and generated test assembly are permitted by Windows Application Control. Both runs must use disposable catalogs. Keep R.2 on hold until verification and explicit owner authorization. The browser reload limitation remains open. [R.1 persistence and verification](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md)

The recovery attempt reproduced HRESULT `0x800711C7` and correlated it with Code Integrity events 3077/3033. The targeted test ran for 11.88 s at the command level and discovered zero cases. No approved alternate host was available. Use an approved Windows development environment with disposable SQL Server catalogs to run the targeted and then full suites. [Acceptance recovery](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md#acceptance-recovery--2026-11-30)


The owner subsequently reported running the suites on an approved host. The test output and build provenance were absent from the handoff. Preserve the native SQL checks and the Windows incident record. Resume with the two test reports and the exact R.1 worktree used for the build. [Final evidence review](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md#final-acceptance-evidence-review--2026-11-30)


## Checkpoint 6.5.6-R.2 · 2026-11-30

The owner accepted R.1 by explicit exception. Native SQL Server verification passed and the Windows Code Integrity incident remains recorded. The historical 171 passes are historical. R.2 added internal durable preparation, five atomic mutation paths, reservation guards, safe abandonment and conservative evidence cleanup. No automated suite ran under the R.2 waiver. Resume with approval for R.3. Browser recovery remains open. [R.2 integration and residual risks](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md)

## Checkpoint 6.5.6-R.3 · 2026-11-30

The owner approved the Recovery & Reconciliation API after the R.2 internal integration. R.3 implemented the approved public contract (`POST` base prepare, `POST /{operationId}/execute`, `GET /{operationId}`, `GET` base discovery, `POST /{operationId}/abandon`) over the existing internal durable operations protocol; controllers translate typed requests only and no financial execution logic was duplicated. Build and static verification passed; no migration, schema or financial rule change resulted. Automated runtime verification remains outstanding and R.4 Angular recovery remains pending explicit owner approval. Browser recovery is now API-implemented but not yet browser-accepted; the full browser reload limitation requires the later durable client work. See [R.3 recovery API](PHASE_06_5_6_R3_RECOVERY_API.md).

## Checkpoint 6.5.6-R.4 · 2026-11-30

The owner authorized the Angular durable recovery client after accepting R.3. All five production financial mutations now use prepare/execute through the exact R.3 API; discovery gates writes and fails closed, the coordinator separates durable and local states, and contextual Prepared/Succeeded/Rejected/Abandoned/blocker/unavailable recovery actions were added with FR/EN/AR copy. Build and static verification passed under Node 24.15.0; no backend or migration change was made. Runtime end-to-end recovery remains unverified, the financial spec fixtures still assert legacy routes, and the mandatory preparation cutover was not activated at R.4. Resume only with explicit owner approval for cutover or R.5. See [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md).

## Checkpoint 6.5.6-R.4.1 · 2026-11-30

The owner explicitly approved the mandatory preparation cutover. Fresh payment, refund, cancellation, correction and reversal requests are rejected server-side with 409 `financial_preparation_required`; authorized historical replays and internal durable execution are preserved. Builds and static reviews passed; no migration or database change was made. End-to-end behavior remains unverified, and the 42 intermediate frontend failures stay open. R.5 is the next gate. See [R.4.1 cutover](PHASE_06_5_6_R4_1_MANDATORY_PREPARATION_CUTOVER.md).

## Checkpoint 6.5.6-R.5 · 2026-11-30

R.5 reviewed durable execution, abandonment, state transitions, lock ordering, uncertain outcomes, Angular reload/session recovery, the mandatory cutover, security and evidence statically. Two confirmed defects were corrected: discovery pagination cursor reuse and stale recovery responses after scope change. Backend and Angular builds passed with no migration or database change. No runtime evidence or test-fixture repair was produced; R.6 must supply it. See [R.5 hardening](PHASE_06_5_6_R5_CONCURRENCY_FAILURE_HARDENING.md).

## Checkpoint 6.5.6-R.6 · 2026-11-30

R.6 consolidated final acceptance: D01–D06, five operation kinds, four durable states, recovery mechanisms, mandatory preparation and the two R.5 corrections were confirmed statically; backend and Angular builds passed with no new migration or code change. Implementation is accepted under the lightweight policy; runtime verification and production readiness remain outstanding, and the 42 intermediate frontend failures remain open. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).

## Checkpoint 6.5.7 · 2026-11-30

Focused runtime acceptance executed against a disposable LocalDB catalog and the actual API with synthetic data: all five durable mutations, mandatory preparation rejections, the 5,000/3,000/20%/25% reference journey with refunds A/B, API-level lost prepare/execute recovery, historical cancellation replay, second-Manager redaction/abandonment, Owner read-only access and private evidence upload/download. Browser-level reload, multi-tab, session and visual checks remain unverified. See [6.5.7 functional acceptance](PHASE_06_5_7_FINANCIAL_FUNCTIONAL_ACCEPTANCE.md).

## Checkpoint 6.5.8 · 2026-11-30

Actual browser acceptance captured 14 screenshots across desktop/tablet/mobile, light/dark and Arabic RTL, plus discovery-failure and recovery panels. Practical LocalDB endpoint timings and bundle verification were recorded. No application source changed; no migration or database command was issued. Browser-level lost-response, multi-tab and session checks remain unverified. See [6.5.8 UI/performance](PHASE_06_5_8_FINANCIAL_UI_PERFORMANCE.md).

## Checkpoint 6.5.9 · 2026-11-30

Financial module development closure: consolidated acceptance matrix, actual API/visual/performance evidence, verified reference journey, final locked backend restore/build, Angular production build, migration inventory, security/dependency review, centralized technical debt, Phase 7 deferrals and 6.6 handoff. Full regression, browser-level recovery, production readiness and deployment remain unverified. See [6.5.9 final acceptance](PHASE_06_5_9_FINAL_FINANCIAL_ACCEPTANCE.md) and [technical debt](TECHNICAL_DEBT.md).

## Checkpoint 6.6.1 � 2026-11-30

Owner reservation portal backend foundation: read-only Owner-scoped listing/detail/cancellation/financial/payment/refund projections; reuses PaymentManagement.SummaryAsync, PaymentManagement.ListAsync, RefundManagement.ListAsync, CalendarManagement, FinancialEvidence, PortfolioAccess, PropertyAccessHandler, tenant filters; no Owner mutation; no durable intent; no migration. Build/static verified. Runtime matrix not claimed. Angular not started. See [6.6.1 Owner reservation API](PHASE_06_6_1_OWNER_RESERVATION_API.md).

## Checkpoint 6.6.1-A · 2026-12-01

Owner privacy hardening. `ReservationsController.GET payments/refunds` restricted `SecurityPolicies.TenantManager`; historical `GET evidence` `private,no-store`+`nosniff`. `OwnerReservationPortal*` `OwnerLifecycle*`. `GET /calendar-blocks/{id}` `EnsureBookingManager`; `GET /calendar` `operationalDetails=IsOrganizationManager`. O01–O04 persisted. No financial calc; no migration; no auth redesign; no Angular. Build `dotnet build HostGrid.slnx --no-restore` 0 errors. `RUNTIME_NOT_VERIFIED`. No staging/commit/push/deploy. See [6.6.1-A privacy hardening](PHASE_06_6_1_A_OWNER_PRIVACY_HARDENING.md).

## Checkpoint 6.6.2 · 2026-12-01

`frontend/src/app/features/owners/owner-reservation-list.ts`, `owner-reservation-detail.ts`, `owner-reservation-api.ts`, `owner-reservation-copy.ts`, `app.routes`, navigation, `PortfolioContext`. read-only `/owner/reservations`,`/owner/reservations/:id`. TD-027 Owner projection `OwnerCancellationView.reason`/`OwnerRefundView.reason`/`OwnerPaymentView.reference`/`OwnerRefundView.reference` removed. `dotnet build` 0/0 (one pre-existing xUnit2013 on full rebuild; not weakened). `npm exec ...node@24.15.0 npm run build` 0 warnings 431.54 kB/115.40 kB + `owner-reservation-list`13.82/3.71 + `owner-reservation-detail`18.85/4.27. `npm test` RED 44 failed/88 passed (not ignored; owner-pages 5 passed). No migration. See [6.6.2](PHASE_06_6_2_OWNER_RESERVATION_UI.md).

## Checkpoint 6.6.3 · 2026-12-01

Approved read-only 6.6.3. `/owner/calendar`,`/owner/calendar/:propertyId`,`OwnerCalendarPage`,`CanManage=false`,`readonly=true`,`GET calendar`,`GET calendar/summary`,`PropertyCalendar`, half-open, no Owner writes. `OwnerReservationPortalApi` `financialSummary`,`payments`,`refunds`,`cancellation`,`paymentEvidence`,`refundEvidence`,`Page`,`OwnerPaymentView`,`OwnerRefundView`,`OwnerCancellationView`,`FinancialSummaryView`, no `PaymentView`/`RefundView`, no `evidenceFileId`, no mutation. Authorized evidence `Blob`,safe cleanup,`TD-026`,`TD-027`,`TD-023`. `VERIFIED_BUILD`,`VERIFIED_STATIC`,`RUNTIME_NOT_VERIFIED`, no `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED`, no `DECISION_REQUIRED`. Build 0/0; `dotnet test` RED64/117/181 `TD-028`; Node24.15.0 build0/0 initial431.90/115.49; `owner-pages`5; full `npm test` RED43/89/132 baseline44/88 `TD-029`; no weakening; `git diff --check`. No migration;14; no `HostGridDb`; no staging/commit/push/deploy; no 6.6.4/6.7/Phase7. See [6.6.3](PHASE_06_6_3_OWNER_CALENDAR_FINANCIAL_UI.md).
## Checkpoint 6.6.4 · 2026-12-01

Final acceptance only. No new business feature. `VERIFIED_BUILD`+`VERIFIED_STATIC`+`IMPLEMENTED`,`RUNTIME_NOT_VERIFIED`, no `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED`, no `DECISION_REQUIRED`, no `DEFECT_FIXED`. Backend triage 64: 63 durable-preparation contract mismatch + 1 migration fixture count. Frontend triage 43: legacy financial mutation contract. Static authorization/privacy/financial/session/localization review only. Builds 0/0; initial431.90/115.49; tests RED preserved; no weakening; docs links0; migration14; no `HostGridDb`. TD-001,TD-002,TD-012,TD-023,TD-026,TD-027,TD-028,TD-029 reconciled; TD-024/TD-025 resolved; TD-027 resolved; no TD-030. No 6.7/Phase7. See [6.6.4](PHASE_06_6_4_OWNER_PORTAL_ACCEPTANCE.md).
## Checkpoint 6.7 · 2026-12-01

Consolidation only. No new business feature. `IMPLEMENTATION_COMPLETE_FOR_DEVELOPMENT`, `VERIFIED_BUILD`+`VERIFIED_STATIC`, `RUNTIME_NOT_VERIFIED`, no `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED`, no `DECISION_REQUIRED`, no `DEFECT_FIXED`. Final docs: `PHASE_06_FINAL_ACCEPTANCE.md`, `PHASE_07_HANDOFF.md`. Builds0/0; initial431.90/115.49; tests RED preserved; docs links0; migration14; no `HostGridDb`. TD-001,TD-002,TD-012,TD-023,TD-026,TD-027,TD-028,TD-029 reconciled; TD-024/TD-025 resolved; no TD-030. No Phase7 implementation. See [final acceptance](PHASE_06_FINAL_ACCEPTANCE.md) and [Phase 7 handoff](PHASE_07_HANDOFF.md).