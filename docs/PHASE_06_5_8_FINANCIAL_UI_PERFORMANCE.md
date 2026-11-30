# 6.5.8 · Financial UI quality, documentation and performance

## Baseline and environment

Repository verified on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` with 14 migrations. Runtime used the actual Angular dev server on `http://127.0.0.1:4200`, the actual API on `http://localhost:5025`, a disposable LocalDB catalog, synthetic data, MFA and rate limiting. HostGridDb was not touched. Node 24.15.0 was used for Playwright. No application source was changed in 6.5.8.

## Visual acceptance matrix

| Check | Result |
| --- | --- |
| 1440 px desktop summary, history and forms | VERIFIED_VISUAL (screenshots 01, 02, 04, 07, 10) |
| 1024 px compact desktop | VERIFIED_VISUAL (viewport-1024) |
| 768 px tablet | VERIFIED_VISUAL (viewport-768) |
| 390 px mobile | VERIFIED_VISUAL (viewport-390) |
| 360 px small mobile | VERIFIED_VISUAL (viewport-360) |
| Light/dark themes | VERIFIED_VISUAL (dark-theme screenshot; light baseline in desktop screenshots) |
| Arabic RTL mobile | VERIFIED_VISUAL (phase658-13, `ARABIC_DIR=rtl`) |
| Discovery failure blocks writes | VERIFIED_VISUAL (phase658-discovery-unavailable) |
| Prepared recovery panel | VERIFIED_VISUAL (phase658-15) |
| Recovered successful operation | VERIFIED_VISUAL (phase658-16) |
| Correction/reversal dialogs | RUNTIME_NOT_VERIFIED (buttons not present in the captured reservation state) |
| Partial refund form | RUNTIME_NOT_VERIFIED (form did not open in the captured run) |
| Cancellation outcome | RUNTIME_NOT_VERIFIED (target not captured) |
| Fully paid reservation | RUNTIME_NOT_VERIFIED (target not captured) |
| Closed-period conflict | RUNTIME_NOT_VERIFIED (no closed-period fixture was exercised) |
| Cancellation from calendar | RUNTIME_NOT_VERIFIED (not captured) |

No unintended horizontal overflow, unreadable MAD amounts or obvious layout breakage was observed in the captured screenshots. Keyboard/accessibility and focus behavior were reviewed statically from the existing components; no confirmed visual defect was found.

## Screenshot inventory

1. `docs/screenshots/phase658-01-financial-summary-desktop.png`
2. `docs/screenshots/phase658-02-payment-history-desktop.png`
3. `docs/screenshots/phase658-04-payment-recording-form.png`
4. `docs/screenshots/phase658-07-cancellation-confirmation.png`
5. `docs/screenshots/phase658-10-completed-refund-history.png`
6. `docs/screenshots/phase658-discovery-unavailable.png`
7. `docs/screenshots/phase658-15-prepared-recovery-panel.png`
8. `docs/screenshots/phase658-16-recovered-successful-operation.png`
9. `docs/screenshots/phase658-viewport-1024.png`
10. `docs/screenshots/phase658-viewport-768.png`
11. `docs/screenshots/phase658-viewport-390.png`
12. `docs/screenshots/phase658-viewport-360.png`
13. `docs/screenshots/phase658-14-dark-theme-financial-interface.png`
14. `docs/screenshots/phase658-13-arabic-rtl-mobile-financial-interface.png`

Missing targets were documented rather than fabricated: correction dialog, reversal confirmation, partial refund form, cancellation outcome, fully paid reservation, closed-period conflict and cancellation from calendar.

## Localization review

- English, French and Arabic dictionaries contain the recovery and cutover keys.
- Dynamic language switching is implemented through existing preferences; the Arabic mobile capture rendered RTL (`dir="rtl"`).
- User-entered notes and references are not translated.
- No raw backend code is used as the primary message in the updated error paths.
- Full side-by-side French/Arabic visual review of every dialog was not completed; this remains **RUNTIME_NOT_VERIFIED**.

## Browser recovery results

- Discovery failure was reproduced in the browser: the financial-operations request was aborted, the panel showed the unavailable state and writes were blocked while the summary remained visible.
- Prepared and Succeeded recovery panels were captured after authoritative API commits and reload.
- Actual browser reload with a lost response, multiple tabs, session switching and second-Manager redaction were **not** executed in 6.5.8; the API-level evidence from 6.5.7 remains the runtime proof for those scenarios.
- No automatic execution after reload was observed in the captured discovery flow.

## Performance measurements

Environment: LocalDB, single local process, no warm-up beyond one request for reads; supported Node 24.15.0. Median/max are milliseconds; payload size is response bytes.

| Endpoint | n | Median | Max | Payload |
| --- | ---: | ---: | ---: | ---: |
| Financial summary | 5 | 10.84 | 13.26 | 486 |
| Payment history page 1 | 5 | 10.53 | 12.04 | 1,146 |
| Refund history page 1 | 5 | 9.78 | 22.45 | 2 |
| Financial operation discovery | 5 | 18.34 | 21.23 | 1,749 |
| Preparation (3 distinct) | 3 | 41.79 | 41.87 | n/a |
| Execution (3 distinct) | 3 | 8.88 | 9.60 | n/a |
| Post-mutation summary refresh | 1 | 12.66 | 12.66 | 486 |
| Lifecycle/calendar refresh | 5 | 11.71 | 14.34 | 170 |

These are local development measurements only and are not production performance claims.

## Bundle comparison

Production build under Node 24.15.0: initial bundle **430.25 kB raw / 115.04 kB transfer**, financial panel lazy chunk **109.04 kB raw / 19.16 kB transfer**. The initial bundle remains below the 500 kB warning budget. No application source changed in 6.5.8.

## Confirmed defects and corrections

No product defect was confirmed. Issues encountered were harness-only (Playwright recovery-code expiry, Arabic login selector, and a stale dev-server process) and were corrected in `.local-tools` only. No source, schema or business rule changed.

## Build and migration results

No application source changed in 6.5.8. The previous R.6 verified build remains authoritative: backend 0 errors (one NU1900 warning), Angular zero errors. Migration inventory remains 14 with latest `20261130133547_DurableFinancialOperationRegistry`; no migration or database command was issued for acceptance. `git diff --check` passed; 549 documentation links verified with zero broken links.

## Remaining verification debt

The 42 intermediate frontend failures and full durable regression remain unverified. Browser-level lost-response interception, reload, multiple tabs, session/tenant switching and visual French/Arabic review remain incomplete. Production readiness is not established.

## Readiness for 6.5.9

Visual, localization, discovery-failure and performance evidence is recorded. 6.5.9 may continue with browser-level recovery, final documentation and closure under the approved lightweight policy. 6.5.9, 6.6, 6.7 and Phase 7 were not started.
