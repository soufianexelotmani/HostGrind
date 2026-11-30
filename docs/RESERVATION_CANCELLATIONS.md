# Cancellation management UI — Checkpoint 6.5.4

## Scope

This checkpoint completed the **cancellation management interface** using the accepted financial backend. No backend formula, eligibility rule, lock order, replay semantic, authorization rule, schema or migration changed; the E.7 baseline of 171/171 SQL tests remains the accepted backend result. The refund interface and all payment behavior from 6.5.3 are unchanged.

HostGrid records an externally executed cancellation; it does not pay a guest. Cancellation alone never records or executes a refund.

## Shared workflow architecture

One shared standalone component, `CancellationWorkflow` (`frontend/src/app/features/bookings/cancellation-workflow.ts`), owns eligibility, form, preview, confirmation, submission, outcome and history rendering. Supporting files are `cancellation-api.ts`, `cancellation-models.ts` and FR/EN/AR `cancellation-copy.ts`.

The same workflow is rendered from:

- the reservation lifecycle panel when the backend lists the `cancel` action;
- the financial panel when `GET .../lifecycle` and reservation detail show an eligible status;
- the calendar preview through the existing lifecycle panel, without a second implementation.

The previous inline cancellation fields were removed from the lifecycle panel. Its `changed` output continues to refresh reservation detail and calendar data. No new dependency or state-management library was introduced.

## Actual API contract

`CancellationApi` uses only accepted routes:

| Operation | Route |
| --- | --- |
| Submit | `POST /api/v1/organizations/{org}/reservations/{id}/cancel` |
| Details | `GET .../cancellation` |
| Financial context | `GET .../financial-summary` |
| Reservation/version | `GET .../reservations/{id}` |
| Eligibility | `GET .../lifecycle` |

The submitted body uses exact backend fields: `version`, `reason`, `initiator`, `retainedFee`, `actualPlatformFees`, `releaseRemainingNights`, `releaseDate` and `acknowledgedWarnings`. `CancellationInitiator` values are Guest 0, Manager 1, Owner 2, Platform 3 and Other 4. No preview endpoint, idempotency header or extra field was invented. `RowVersion` comes from authoritative reservation detail and is never silently refreshed or replayed with changed material content.

## Eligibility

Ordinary cancellation is offered only when the backend lifecycle action list contains `cancel` and the reservation status is Pending or Confirmed. CheckedIn, CheckedOut, NoShow, Cancelled and terminal reservations show a localized explanation. Dedicated expiration, NoShow, early-departure, checkout and historical-correction workflows remain separate. Frontend eligibility is advisory; backend authorization and validation are authoritative.

## Form and financial presentation

The typed reactive form requires a reason and an explicit initiator. Retained fee and actual platform fees are non-negative, at most two decimals, and platform fees cannot exceed the retained fee; invalid input is never clamped. Historical nullable fields remain null in the DTO.

The form shows authoritative current context: original gross and net revenue when known, effective payments/refunds/net cash, captured commission rate and known outstanding balance. Because no accepted cancellation preview endpoint exists, entered fee and platform fees are presented with a local net/commission/owner-share **estimate** labelled as an estimate; the captured rate is used, never the current property rate. After success, only authoritative `CancellationView` values are rendered: net cancellation revenue, commission, owner share before charges derived from those two authoritative values, outstanding balance, refund payable and availability release date. Owner share before charges is never called final owner profit.

Approved reference verification: gross 5,000 MAD, payments 3,000 MAD, captured rate 20 %, current rate 25 %, retained fee 1,000 MAD and platform fees 100 MAD produce net cancellation revenue 900 MAD, commission 180 MAD, owner share before charges 720 MAD, net cash 3,000 MAD, refund payable 2,000 MAD and outstanding 0 MAD. The payment status is rendered from the backend response.

## Direct-Net and availability

Unknown gross, platform fees, entitlement and balances remain “Unknown”; net economic revenue is never substituted for guest entitlement and no balance is calculated in Angular. A cancellation may establish a new authoritative entitlement from a retained fee; original unknown information remains visibly distinct.

Ordinary cancellation sets `releaseRemainingNights: true` with no client-selected release date. The server releases eligible remaining nights using Africa/Casablanca business-date rules, preserves historical nights and accepted prices, and returns the effective release date. No retain-hold option, arbitrary delayed release, browser-clock inference or optimistic calendar mutation was added.

## Confirmation, replay and outcome

A confirmation step lists the reservation reference, property, dates, status change, availability consequence, preserved history and the explicit statement that no refund is executed. Duplicate submission is disabled while pending. On an ambiguous failure the exact original body is retained for an explicit retry; stale RowVersion, divergent replay, lock timeout and authorization failures are shown as localized messages and require review. Equivalent replay returns the original record; no second ordinary cancellation is offered for an already cancelled reservation.

Authorized outcomes show reason, initiator, cancellation and recorded dates, recorded actor where supported, retained fee, platform fees, net revenue, commission, owner share before charges, refund payable, payment status, and availability release information. A remaining refund payable is shown as read-only information; refund recording belongs to 6.5.5.

## Roles, localization and design

Managers within authorized scope can submit and view cancellations. Owners have read-only presentation with no cancellation controls; Super Admin follows the existing explicit scoped policy. All labels, statuses, initiators, validation, confirmation, outcome, errors and accessibility strings exist in FR/EN/AR through Transloco, with RTL, MAD formatting and Casablanca date semantics. Existing theme tokens, typography, PrimeNG dialogs, Lucide icons, skeletons and error/empty states are reused; responsive widths 360–1440 px, dark theme and keyboard navigation were exercised.

## Verification and screenshots

Targeted Vitest: **23/23** cancellation tests; complete Angular suite **74/74** across 12 files. Existing Edge regression **13/13** with rate limiting enabled. Production build **430.31 kB initial / 115.21 kB transfer**, lazy `financial-panel` chunk about 76.25 kB raw / 15.53 kB transfer, under the 500 kB budget. Production npm audit 0; full audit 16 moderate development advisories.

Use a disposable LocalDB catalog, Mailpit and fictitious accounts for manual verification. Eleven screenshots are stored in `docs/screenshots/` with the `phase654-` prefix: cancellation form, financial consequence, confirmation dialog, successful outcome, refund payable, calendar before/after, closed-period conflict, Direct-Net outcome, Arabic RTL mobile and dark theme.

## Limitations

No cancellation preview endpoint exists, so the pre-submit financial consequence is explicitly an estimate. No cancellation editing, reversal, automatic refund, refund reassignment, transfer ledger, closure generation, payouts, expenses, adjustment engine or Phase 7 behavior was added. Checkpoint 6.5.6 completed comprehensive Angular financial acceptance and preserved the exact original cancellation body across component recreation. Final closure kept ambiguity after replay 401/403/conflict and required explicit reconciliation; see [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md). Financial Playwright acceptance is 6.5.7 and Owner portal acceptance is 6.6.

Checkpoint 6.5.6-R.4 migrated fresh cancellations to durable prepare/execute using the existing version, fees, release and confirmation rules; recovery refreshes lifecycle, financial and calendar data. Mandatory preparation cutover was not activated. See [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md).

R.4.1 subsequently activated mandatory preparation; R.6 records final implementation acceptance and the outstanding runtime verification. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).
