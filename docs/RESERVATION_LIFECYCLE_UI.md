# Reservation lifecycle UI

This document describes the Angular lifecycle integration from Checkpoint 6.4. The shared component is `features/bookings/lifecycle-panel.ts` with translations in `lifecycle-copy.ts`. It is embedded in reservation detail and both calendar previews.

## Reservation detail

The reservation detail page displays contractual dates and actual timestamps separately, status, payment status, accepted nightly prices, commission snapshot, availability release information, operational warnings and backend-provided available actions. No arbitrary status dropdown is exposed.

Actions by status:

- Pending: Confirm, Expire.
- Confirmed: Check in, Declare NoShow, existing authorized reservation revision.
- CheckedIn: Check out, Extend stay, Early checkout.
- Terminal: read-only details, lifecycle history, existing authorized historical information.

## Shared lifecycle panel

The panel loads eligibility from `GET /lifecycle` and history from `GET /lifecycle/history`. Action buttons are rendered only for backend-provided actions. Forms are reactive and use accessible dialogs. Duplicate submission is disabled while busy. Server validation errors are surfaced inline.

Forms:

- Confirmation: dates, accepted pricing, revenue input mode, commission information, validation warnings.
- Pending expiration: reference, held dates, mandatory reason, release consequence, payment warning.
- Check-in: contractual arrival, actual arrival timestamp, optional justified manual timestamp, property readiness warning and acknowledgement.
- Check-out: actual arrival, contractual departure, actual departure, outstanding balance warning, overstay warning and acknowledgement.
- NoShow: contractual stay, mandatory reason, remaining nights, explicit release decision and validated release date.
- Stay extension: current checkout, proposed checkout, additional nights, availability result, existing and proposed prices, updated preview, original commission rate and explicit pricing acceptance.
- Early checkout: actual departure, contractual checkout, remaining nights, mandatory reason, explicit release decision and selected release boundary, plus the notice that financial amounts are not automatically reduced.

## Calendar integration

Lifecycle actions are available from authorized reservation previews in both the 30-day portfolio grid and the FullCalendar property views. The same reusable forms are opened. After a successful action, reservation detail, calendar feeds, daily indicators and effective availability refresh. The selected property and date range are preserved when practical. On failure, the current UI context is preserved and stale data may be refreshed.

## Localization and design

All new labels, statuses, warnings, confirmations, history labels, empty states and messages are translated in French, English and Arabic. RTL is supported. Monetary values use MAD formatting. Localized date and time formatting is used. Status is not communicated by color alone. Existing HostGrid tokens, themes and Lucide icons are reused.

## Accessibility and responsiveness

Forms support keyboard navigation, focus management, responsive layouts, accessible labels and dialogs. Mobile width around 390 px is supported. Dark theme is supported. No browser alert dialogs are used as the primary confirmation interface.

## Screenshots

- [Pending confirmation](screenshots/phase64-pending-confirmation.png)
- [Check-in](screenshots/phase64-check-in.png)
- [Stay extension](screenshots/phase64-stay-extension.png)
- [Early checkout](screenshots/phase64-early-checkout.png)
- [Lifecycle history](screenshots/phase64-lifecycle-history.png)