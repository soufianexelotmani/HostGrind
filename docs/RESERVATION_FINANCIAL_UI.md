# Financial UI implementation record

## Checkpoint 6.5.3 — Payment management UI

The reservation detail lazy route now hosts a focused payment interface. `FinancialPanel` owns state and server communication; presentation is split into `PaymentSummary`, `PaymentHistory`, `PaymentRecordForm`, `PaymentCorrectionForm`, `PaymentReversalDialog` and `PaymentEvidenceActions`. Types, enums and translations live in `payment-models.ts` and `payment-copy.ts`. The existing `PortfolioApi`, interceptors, auth guards, `Modal`, `FormField`, status, loading, empty and error components are reused.

### Visual and accessibility contract

- Terracotta `#B45338`, sand `#E8C49C`, cream `#FAF7F2` and dark brown `#30251F` are consumed through existing theme variables; components do not hardcode palette values.
- Manrope and Tajawal, light/dark/system themes, desktop sidebar, mobile navigation and existing layout are preserved.
- Payment status always combines text with a tone; reversed, replacement and original rows are distinguishable without relying on colour.
- Dialogs use `hg-modal` with accessible titles, Escape handling and focusable controls. Form fields use explicit `for`/`id`, inline errors and `role="alert"` where appropriate.
- Responsive verification covered 360, 390, 768, 1024 and 1440 px through the existing viewport fixtures and the targeted manual harness. Tables switch to cards below 768 px and scroll within their own region on desktop. Arabic RTL and dark theme were exercised with fictitious sessions.

### Localization

`payment-copy.ts` provides FR, EN and AR entries for summary labels, statuses, methods, holders, intents, forms, validation, correction, reversal, evidence, loading/empty states, notifications, accessibility labels and every accepted error identifier. `registerPaymentCopy` merges the namespace for all three languages; no payment text is hardcoded in templates. User-entered references and notes are never translated. Dates use the locale with the accepted business-date semantics, and money uses the shared MAD formatter; null values render as a localized unknown indicator rather than zero.

### Screenshot inventory

Twelve synthetic captures are stored in `docs/screenshots/` and referenced by the checkpoint record:

1. `phase653-financial-summary.png` — desktop financial summary.
2. `phase653-partial-payment-form.png` — partial payment form.
3. `phase653-fully-paid-reservation.png` — fully paid reservation.
4. `phase653-payment-history-holders.png` — multiple holders in history.
5. `phase653-payment-correction-dialog.png` — correction dialog.
6. `phase653-payment-reversal-confirmation.png` — reversal confirmation.
7. `phase653-platform-payout-intent.png` — PlatformPayout intent selection.
8. `phase653-private-payment-evidence.png` — private evidence action.
9. `phase653-unknown-direct-net-values.png` — unknown Direct-Net values.
10. `phase653-financial-conflict-message.png` — localized typed conflict.
11. `phase653-arabic-rtl-mobile.png` — Arabic RTL mobile view.
12. `phase653-dark-theme.png` — dark theme.

All fixtures used fictitious organizations, owners, guests and a disposable LocalDB catalog. No real guest information or private evidence was captured or committed.

### Scope boundaries

### Checkpoint 6.5.4 — Cancellation management UI

A single shared `CancellationWorkflow` now serves the lifecycle panel, financial panel and calendar preview. It uses the accepted `/cancel` and `/cancellation` routes, requires reason and explicit initiator, validates fee precision, presents backend financial context plus a clearly labelled estimate, requires explicit confirmation, retains the original body for ambiguous retry, and renders authoritative outcome fields. FR/EN/AR copy, RTL, responsive layouts and dark theme were verified. Its eleven `phase654-*.png` captures are listed in [cancellation management](RESERVATION_CANCELLATIONS.md). Payment behavior from 6.5.3 was preserved.

### Checkpoint 6.5.5 — Refund management UI

The inline refund form was replaced by focused `RefundSummary`, `RefundHistory`, `RefundWorkflow`, `RefundRecordForm` and `RefundEvidenceActions` components using a typed `RefundApi`. The workflow covers authoritative payable eligibility, linked-payment selection, confirmation, idempotent retry with unresolved-request reconciliation, partial evidence failure handling, and FR/EN/AR financial errors. Thirteen `phase655-*.png` captures are listed in [refund management](RESERVATION_REFUNDS.md). Payment and cancellation behavior was preserved.

Comprehensive Angular financial tests are 6.5.6, financial Playwright acceptance is 6.5.7, final documentation/performance is 6.5.8 and final acceptance is 6.5.9. No payment processing, transfer ledger, reconciliation, refund reassignment, closure generation, owner payouts, expense management, adjustment engine or Phase 7 feature was introduced.

Checkpoint 6.5.6 added the shared `FinancialOperationCoordinator` for ambiguous payment, correction, reversal, cancellation and refund operations. Unresolved state, exact keys and exact request bodies survive dialog close, tab switch and in-app component recreation; a full browser reload remains a documented limitation. Final closure corrected unsafe acknowledgement, cross-operation bypasses, replay error classification and dynamic localization of PaymentSummary/PaymentHistory. Cross-feature integration, precision and safety evidence is recorded in [Angular financial acceptance](PHASE_06_5_6_ANGULAR_FINANCIAL_ACCEPTANCE.md).

See [payment management](RESERVATION_PAYMENTS.md), [cancellation management](RESERVATION_CANCELLATIONS.md) and [refund management](RESERVATION_REFUNDS.md) for API integration, workflows and verification detail.
