# Phase 6 checkpoint 6.6.4 · Owner portal acceptance and closure

## Scope and status

**IMPLEMENTED** · **VERIFIED_BUILD** · **VERIFIED_STATIC** · **RUNTIME_NOT_VERIFIED** (matrices A–O, browser journey, privacy, financial presentation, session isolation, responsive/localization and screenshot capture were not executed; no live fixture was provisioned in this checkpoint). **UNRESOLVED: no blocking source defect introduced by 6.6.4.** **BLOCKED_ENVIRONMENT: none.** **DECISION_REQUIRED: none.** No `VERIFIED_RUNTIME`, no `VERIFIED_VISUAL`, no fabricated screenshots, no new `docs/screenshots`. No `DEFECT_FIXED`. TD-023, TD-026, TD-027, TD-028, TD-029 remain open/reconciled as applicable; TD-024/TD-025 remain resolved. No 6.7 or Phase 7 work; no migration; no schema change; no `HostGridDb` access/reset; no staging, commit, push or deploy.

This checkpoint is acceptance, focused defect correction and documentation only. No new business feature was introduced. Existing Manager/SuperAdmin behavior, approved financial rules, authorization, Owner DTOs, evidence authorization, calendar contracts, `FinancialSummaryView`, `OwnerPaymentView`, `OwnerRefundView`, `OwnerCancellationView`, `OwnerLifecycle*`, `CalendarView`, `CalendarSummary`, half-open `[start,end)`, O01–O04, TD-027 resolution and 6.6.3 implementation are preserved.

## Final Owner functionality inventory

- `/owner`: dashboard shell and authorized navigation.
- `/owner/properties`, `/owner/properties/{id}`: read-only portfolio and property details.
- `/owner/reservations`, `/owner/reservations/{id}`: read-only reservation list/detail, stay/property, `FinancialSummaryView`, `OwnerCancellationView`, `OwnerLifecycle*`.
- `/owner/calendar`, `/owner/calendar/{propertyId}`: read-only portfolio calendar, `GET .../calendar`, `GET .../calendar/summary`, authorized `GET .../properties`, server holds and summary, responsive/RTL.
- Owner financial reads: `GET O/{id}/financial-summary`, `GET O/{id}/payments`, `GET O/{id}/refunds`, `GET O/{id}/cancellation`, `GET .../payments/{paymentId}/evidence`, `GET .../refunds/{refundId}/evidence`.
- `OwnerPaymentView`, `OwnerRefundView`, `OwnerCancellationView`, `Page`, `hasEvidence`, safe Blob download, no `PaymentView`/`RefundView`, no mutation, no upload, no `evidenceFileId`, no `PreparedIntent`, no `PaymentIntent`.
- FR/EN/AR, RTL, `MAD`, `Intl`, `unknown`, `notAvailable`, light/dark/system, no private browser persistence, no PWA private cache.

## Existing test failure triage

No complete suites were rerun in 6.6.4.

Existing available evidence:

- Backend: **117 passed / 64 failed / 181 total / 0 skipped**.
- Frontend: **89 passed / 43 failed / 132 total**.
- `owner-pages`: **5 passed**.

Backend failure groups:

A. Legacy financial mutation contract incompatibility after mandatory durable preparation: 63 failures. Representative tests: `FinancialPaymentCorrectionAtomicRollback`, `FinancialPaymentReversalAndCorrectionPreserveHistory`, `FinancialEvidenceAuthorizationEnforced`, `FinancialEvidenceValidationEnforced`, `FinancialOwnerReadOnlyEnforced`, `FinancialCrossTenantAccessRejected`, `FinancialCrossReservationReferencesRejected`, `FinancialConcurrentDuplicatePaymentReversal`, `FinancialPaymentIdempotencyContentConflict`, `FinancialRefundIdempotencyContentConflict`, `FinancialCancellationRetrySafe`, `FinancialCancellationReleasesAvailability`, `FinancialPaymentOverpaymentRejected`, `FinancialDirectNetUnknownGuestEntitlement`, `FinancialTerminalCancellationAndPaymentEligibility`, `ClosedPeriodPaymentAllowedAppendOnly`, `ClosedPeriodSettlementRefundAllowedAppendOnly`, `FinancialPendingCancellationRequiresCommissionSnapshotForFee`, `FinancialPlatformPayoutRequiresExplicitIntent`. Observed: expected `Created`/`OK`/`BadRequest`/`InternalServerError` or business code, actual `Conflict` with `financial_preparation_required`, because fresh legacy mutations now require durable preparation. This matches R.4.1 and is not a confirmed Owner portal defect.

B. Outdated migration fixture count: 1 failure. `PersistenceTests.InitialMigrationCreatesAllModuleSchemasAndSeedsReferenceData`: expected 69, actual 70. Fixture/schema-count mismatch, not a source defect.

C. Authentication/authorization fixture problems: none separately confirmed; authorization assertions remain in the failures above.

D. Database setup/environment problems: none separately confirmed beyond the migration fixture count.

E. Confirmed application defects: none confirmed in 6.6.4.

F. Unclassified: none beyond the groups above.

Frontend failure groups:

A. Legacy financial mutation contract transition: 43 failures. Representative tests: `cancellation-ui.spec.ts`, `financial-safety.spec.ts`, `payment-ui.spec.ts`, `refund-ui.spec.ts`. Observed: expected `/payments`, `/refunds`, `/cancel` mutation requests; actual `GET .../financial-operations?limit=20`, because durable prepare/execute now gates mutations. This matches TD-001/TD-002 and is not a confirmed Owner portal defect.

B. Outdated frontend fixtures/HTTP expectations: included in the 43 above.

C. Authentication/authorization fixture problems: none separately confirmed.

D. Database setup/environment problems: none separately confirmed.

E. Confirmed application defects: none confirmed in 6.6.4.

F. Unclassified: none beyond the group above.

No assertion was deleted, skipped or weakened. No test was hidden. No `DEFECT_FIXED` is claimed.

## Actual runtime environment

No live runtime fixture was provisioned in 6.6.4. No `VERIFIED_RUNTIME` is claimed. `RUNTIME_NOT_VERIFIED` remains accurate for A–O. No `BLOCKED_ENVIRONMENT` is claimed because no provisioning command was attempted in this checkpoint. No `VERIFIED_VISUAL`; no screenshots were captured or fabricated.

## Owner browser journey

Not executed. No mocked response is treated as runtime evidence. Journey steps remain `RUNTIME_NOT_VERIFIED`.

## Authorization matrix A–O

Not executed against a live API. Static review only:

- Owner routes are Owner-only through `roleGuard`.
- `OwnerCalendarPage.canManage=false`, `readonly=true`.
- No `ownerId`, `blockReason`, `operationalDetails`, `canEdit`, `canCancel`, `canViewDetails`, guest PII, `ownerName`, `legacyReason`, `description`, `version`, `rowVersion`, Manager operational details.
- No Owner mutation controls, no `POST`/`PUT`/`PATCH`/`DELETE`, no `PaymentApi`/`RefundApi`, no `CalendarBlockManagement`, no `DurableFinancialOperations`, no `FinancialMutationGuard`.
- `OwnerPaymentView` and `OwnerRefundView` exclude `reference`, `notes`, `reason`, `recordedBy`, `rowVersion`, `evidenceFileId`.
- `OwnerCancellationView` excludes `reason`, `recordedBy`, `rowVersion`.
- Evidence is `GET` only, `hasEvidence`, authenticated Blob, no `evidenceFileId`, no upload.
- Legacy Manager `GET .../payments`/`GET .../refunds` are restricted to `TenantManager`.
- `GET .../calendar-blocks/{id}` remains Manager-only.
- `GET .../evidence` historical remains Manager-only.
- `GET .../financial-operations` remains Manager-only.
- Manager reads are unchanged.

## Privacy verification

Static only. O01–O04, TD-027, approved reservation/property references and safe `FinancialSummaryView.verificationNote` are preserved. No guest names, contact details, private guest notes, Manager notes, internal actor IDs, row versions, evidence file IDs, idempotency keys, durable intent, internal storage metadata, removed payment/refund references, removed cancellation/refund reasons. Property addresses are distinguished from prohibited guest addresses. TD-026 remains open; no PDF content sanitization/redaction is claimed.

## Financial reference scenario

Static only. The approved synthetic values remain authoritative backend values: original gross 5,000 MAD, payments 3,000 MAD, captured commission 20%, current property commission 25%, retained fee 1,000 MAD, platform fees 100 MAD, net cancellation revenue 900 MAD, manager commission 180 MAD, owner share before charges 720 MAD, refund A 800 MAD, refund B 1,200 MAD, net cash 1,000 MAD, refund payable zero, payment status PartiallyRefunded. No client-side financial recalculation; unknown Direct-Net values remain null; no automatic refund inference; no double deduction; `ownerShareBeforeCharges` is not final profit or payout.

## Direct-Net and historical payment presentation

Static only. `FinancialSummaryView` preserves original/current/cash distinctions, `commissionRateSnapshot`, `originalCommissionAmount`, `commissionAmount`, `currentNetPlatformRevenue`, `balanceVerified`, `verificationNote`, `PaymentStatus`, `PartiallyRefunded`, `outstandingBalance`, `refundPayable`, `MAD`, null unknown. No `commission` rename.

## Evidence download verification

Static only. `GET .../payments/{paymentId}/evidence` and `GET .../refunds/{refundId}/evidence`; `hasEvidence`; authenticated `HttpClient.get(..., { responseType: 'blob' })`; `Blob`; safe object-URL cleanup; safe filename; loading/error. No upload, no `evidenceFileId`, no public/token URL, no private persistence. TD-026 remains open.

## Session isolation

Static only. `clearPrivate`, generation checks, `takeUntilDestroyed`, `switchMap`, `EMPTY`, `catchError`, no stale private delivery, no browser private storage. Pending evidence download cannot be delivered into a changed scope by generation/id checks. Runtime races remain `RUNTIME_NOT_VERIFIED`.

## Localization and responsive verification

Static only. FR/EN/AR, RTL, `MAD`, `Intl`, `unknown`, `notAvailable`, light/dark/system, responsive layouts, `@defer`, `@empty`, `@if`, `@for`, no raw backend error codes as primary UI text. Runtime visual verification remains `RUNTIME_NOT_VERIFIED`.

## Screenshot inventory

None. No fabricated screenshots. Actual screenshot capture remains unverified.

## Confirmed defects and corrections

None confirmed in 6.6.4. No source change was made in 6.6.4. No migration was introduced. No schema change. No financial rule change. No auth redesign. No new dependency.

## Backend and Angular builds

- Backend `dotnet build HostGrid.slnx --no-restore`: **0 errors / 0 warnings**.
- Angular `npm exec --yes --package=node@24.15.0 -- npm run build`: **0 errors / 0 warnings**, Angular 21, Node 24.15.0.
- Initial bundle: **431.90 kB raw / 115.49 kB transfer**.
- Lazy/shared bundles: `owner-calendar-page` **15.20 kB raw + 0.82 kB CSS**, `property-calendar` **239.60 kB raw / 61.28 kB transfer**, `owner-reservation-detail` **29.47 kB raw / 5.84 kB transfer**, `financial-panel` **109.08 kB raw / 19.16 kB transfer**.
- `owner-pages`: **5 passed**.
- Backend tests: **RED 64 failed / 117 passed / 181, 0 skipped**.
- Frontend tests: **RED 43 failed / 89 passed / 132**.
- No exhaustive suites rerun in 6.6.4.

## Bundle results

Initial **431.90 kB raw / 115.49 kB transfer** versus 431.54 kB / 115.40 kB accepted baseline and 500 kB initial warning budget. Budget not exceeded.

## Migration inventory

**14** migrations. Latest `20261130133547_DurableFinancialOperationRegistry`. No migration change. No `HostGridDb` reset.

## Documentation verification

`git diff --check` passed with line-ending warnings only. 75 Markdown files, **0 broken links**. Sensitive-data review passed for Owner code. `docs/PHASE_06_6_4_OWNER_PORTAL_ACCEPTANCE.md`, `docs/OWNER_PORTAL.md`, `docs/PHASE_06_CHECKPOINTS.md`, `docs/PHASE_06_RECOVERY.md`, `docs/PROGRESS.md`, `docs/TECHNICAL_DEBT.md` updated.

## Remaining technical debt

TD-001, TD-002, TD-012, TD-023, TD-026, TD-027, TD-028, TD-029 remain as applicable. TD-024/TD-025 remain resolved. No TD-030. TD-027 is reconciled as resolved in both 6.6.2 and 6.6.3; no Owner `reason`/`reference` remains. Production requirements remain: full regression, financial concurrency/failure injection, browser recovery, PDF content privacy, production malware scanning, retention, monitoring, deployment readiness.

## Final 6.6 acceptance status

6.6.1, 6.6.1-A, 6.6.2, 6.6.3 and 6.6.4 are **IMPLEMENTED**, **VERIFIED_BUILD**, **VERIFIED_STATIC**. No `VERIFIED_RUNTIME` and no `VERIFIED_VISUAL` are claimed for 6.6.4. **RUNTIME_NOT_VERIFIED**, no `BLOCKED_ENVIRONMENT`, no `UNRESOLVED` source defect from 6.6.4, no `DECISION_REQUIRED`, no `DEFECT_FIXED`. The implementation is suitable for continued development only. Production readiness is not claimed.

## Readiness for checkpoint 6.7

Awaiting explicit project-owner approval. No 6.7 or Phase 7 work started. No commit, push or deploy performed. No 6.6.4 business feature introduced. No migration introduced. No `HostGridDb` reset. No Windows security policy change. No test weakened. No assertion removed or skipped. No scope creep. Stop at stable checkpoint.