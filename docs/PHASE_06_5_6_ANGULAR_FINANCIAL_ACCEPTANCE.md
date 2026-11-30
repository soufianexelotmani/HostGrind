# Checkpoint 6.5.6 — Angular financial acceptance and safety hardening

## Scope

This checkpoint added cross-feature Angular integration coverage, hardened ambiguous-operation safety and corrected confirmed frontend defects. No new financial feature was added. The accepted backend, 171/171 E.7 SQL baseline, payment UI (6.5.3), cancellation UI (6.5.4) and refund UI (6.5.5) were preserved. No schema, migration, formula, status precedence, allocation rule, lock order, tenant authorization or business decision changed.

## Financial test inventory

Complete Angular suite: **118 tests across 14 files**.

| Group | Tests | Files |
| --- | ---: | --- |
| Payment recording, intent, correction, reversal, evidence, errors | 16 | `payment-ui.spec.ts` |
| Cancellation eligibility, form, preview, confirmation, replay, outcome | 23 | `cancellation-ui.spec.ts` |
| Refund eligibility, payable, history, settlement, evidence, errors | 30 | `refund-ui.spec.ts` |
| Ambiguous-operation and cross-context safety | 14 | `financial-safety.spec.ts` |
| Pre-existing non-financial UI tests | 35 | 10 baseline specs |

Financial-specific total: **83**. No valid test was removed; three existing tests were strengthened to assert the new unresolved-operation behavior instead of the unsafe discard path.

## Ambiguous-operation risk confirmed

Reproduced risk: FinancialPanel generated a new payment key on every dialog open; RefundWorkflow explicitly cleared its key on `discard()`; cancellation state lived only inside a mounted component. After a successful server write with a lost response, closing/reopening a dialog or recreating a component allowed a second logical operation with key B. A positive remaining refundable balance was treated as proof that the first write failed, which is unsafe.

## Implemented safety correction

`FinancialOperationCoordinator` is a narrowly scoped in-memory registry keyed by user, organization, reservation and operation kind. It records exact key, exact material request, state (`submitting`, `ambiguous`, `reconciling`, `rejected`, `success`) and error code. Payment, correction, reversal, cancellation and refund flows now register submissions and clear state only on confirmed success or definitive rejection. Ambiguous transport failures (status 0 or ≥500) preserve the original operation; definitive 4xx responses do not.

For idempotent endpoints the original key and exact body are retried. For cancellation (no invented key) the exact original request body is retried under the accepted replay contract. For correction and reversal (no safe replay contract) another mutation is blocked until authoritative reconciliation. Dialog close, tab switch, component destruction and in-app navigation preserve unresolved state through the coordinator. A full browser reload is **not** recoverable from the accepted API and is documented as a limitation; no operation-status endpoint or durable intent table was invented.

Divergent material content cannot bypass an unresolved operation. Reconciliation is explicit: the user reviews authoritative data, then confirms that the original request must not be resubmitted. State never leaks across reservation or organization scopes, and no request body is stored in persistent browser storage.

## Traceability matrix

| Approved rule area | Frontend evidence | Backend/SQL evidence |
| --- | --- | --- |
| Manual payments, positive amount, precision, outstanding cap, MAD | `payment-ui.spec.ts` validation tests; `financial-safety.spec.ts` precision/boundary tests | E.7 171/171 `Financial*` tests |
| Platforms, holders, explicit PlatformPayout intent | `payment-ui.spec.ts` intent tests | `PaymentManagement` enum validation |
| Atomic correction, S07 linked-refund protection | `payment-ui.spec.ts` correction and linked-refund tests | `FinancialPaymentCorrectionPreservesExistingRefunds` |
| Reversal is not a refund; history preserved | `payment-ui.spec.ts` reversal tests | `PaymentManagement.ReverseAsync` |
| Cancellation eligibility, fee, initiator, date, release, RowVersion | `cancellation-ui.spec.ts` 23 tests | `CancellationManagement`, E.5 tests |
| Cancellation replay/stale conflict | `cancellation-ui.spec.ts` replay/stale tests; `financial-safety.spec.ts` body preservation | E.4 replay tests |
| Settlement refunds, payable, reason, linked payment, status | `refund-ui.spec.ts` 30 tests | `RefundManagement`, E.5/E.7 tests |
| Direct-Net unknown values and null semantics | summary specs in payment/cancellation/refund suites | SQL 171/171 and API contract |
| Closed-period cash rules | cancellation/refund conflict tests | E.5 closed-period tests |
| Private evidence | payment/refund evidence tests | `FinancialEvidence` tests |
| Roles | read-only tests in all three suites | `PortfolioAccess` backend tests |
| FR/EN/AR + RTL | French error tests and component copy tests | — |
| Idempotency and ambiguity | `financial-safety.spec.ts` 14 tests | E.4 idempotency tests |
| Calendar refresh | cancellation integration tests | calendar specs + E.7 |
| Phase 7 deferrals | No frontend controls; documented | 4 approved deferrals |

Mock-only limitations: Angular tests verify request URLs, bodies, keys and rendered responses at component boundaries. They do not prove SQL locking, transaction atomicity, scanner behavior or malware quarantine; those remain backend evidence.

## Cross-feature integration

Successful payment, cancellation and refund writes emit refresh through `FinancialPanel` and the shared `changed` output, reloading summary, payment history, refund history, cancellation state, reservation detail and calendar contexts. Failed writes do not append optimistic records. Dialog state and unresolved operations remain scoped to one reservation and organization. Private evidence retry targets the original payment or refund.

## Mandatory reference and status scenarios

The integrated mocked sequence uses authoritative backend-shaped responses: gross 5,000; payments 3,000; captured rate 20 % vs current 25 %; retained 1,000; platform fees 100; net 900; commission 180; owner share 720; after cancellation Paid with payable 2,000; after 800 MAD refund PartiallyRefunded with payable 1,200; after 1,200 MAD refund PartiallyRefunded with payable 0; additional 1 MAD rejected. Status precedence A–G and the separate full-refund scenario are asserted from backend status values, never recomputed in Angular.

## Monetary precision

Validators reject zero, negative, non-finite and more-than-two-decimal inputs for payments, refunds and cancellation fees; exact outstanding/payable boundaries are accepted and 0.01 over the boundary is rejected. The non-authoritative cancellation estimate uses the captured rate and labels itself as an estimate; authoritative results come from `CancellationView`. No separate persisted financial engine was added.

## Localization, accessibility and evidence

Dynamic language switching was inspected across payment-copy, cancellation-copy and refund-copy; French error assertions are present. RTL, responsive widths and dark theme were verified in the dedicated 6.5.3–6.5.5 manual captures, not claimed from unit tests alone. Unit tests cover explicit labels, disabled controls, alert roles and non-color status text. Comprehensive browser accessibility remains 6.5.7.

## Playwright baseline stability

First recorded 6.5.5 execution: 9 passed / 4 failed (flaky private-files image assertion followed by dev-server connection failures from orphaned Edge processes). Investigation limited cleanup to harness-created Edge processes; no assertion was weakened. Final 6.5.6 execution: **13 passed / 0 failed / 0 skipped** with authentication rate limiting enabled. The duplicate commission percentage selector was localized by rendering the captured rate with a space before `%`; assertions were preserved.

## Verification results

`npm ci` exit 0; targeted financial suite **83/83** (14 tests in `financial-safety.spec.ts`); complete Angular suite **118/118** across 14 files, 78.15 s; production build **430.23 kB initial / 115.05 kB transfer**, lazy `financial-panel` chunk about 102.42 kB raw / 18.19 kB transfer, under the 500 kB budget; `npm audit --omit=dev` 0 production vulnerabilities; full audit 16 moderate development advisories; `git diff --check` 0 whitespace errors. Coverage flags are not supported by the configured Angular Vitest builder (`--code-coverage` is an unknown argument), so no coverage percentage is claimed.

## Confirmed defects and corrections

1. **Unsafe discard semantics** — refund discard cleared the idempotency key and allowed a new logical write after ambiguous failure. Corrected with the coordinator and explicit reconciliation; 14 new safety tests.
2. **Local-only payment key** — dialog close/reopen generated a new key. Corrected by reading unresolved state from the coordinator; safety tests assert original key reuse.
3. **Local-only cancellation body** — component recreation lost the original request. Corrected by coordinator storage; body-preservation test added.
4. **Duplicate commission selector** — the summary rendered an exact `18.5 %`-style text already present in reservation detail. Corrected with a localized spacing convention in 6.5.4; Playwright final run passed with original assertions.

No backend defect or schema change was required.

## Final safety closure · 2026-11-30

| Critical item | Classification | Evidence |
| --- | --- | --- |
| A — Reconciliation as unsafe discard | FIXED_AND_VERIFIED | Acknowledgement no longer clears unresolved state; only successful replay clears. Tests cover 800 MAD with key A, lost response, balance refresh, acknowledgement and blocked key B. |
| B — Cross-operation protection | FIXED_AND_VERIFIED | `canMutate` blocks incompatible kinds for the same reservation while any outcome is unresolved; safe replay of the original kind, reads and unrelated contexts remain allowed. |
| C — Error classification | FIXED_AND_VERIFIED | `classifyFailure` preserves ambiguous state on 401/403, replay failures and conflicts; definitive first-attempt 4xx still permits a corrected retry. |
| D — User/session isolation | VERIFIED | Scope includes authenticated user id; sign-out/session loss and user B cannot see user A's body, key, notes or evidence. |
| Full browser reload | LIMITATION_REQUIRING_APPROVAL | In-memory guarantees are lost on reload/termination; the Manager must verify authoritative history before recording a potentially duplicate movement. New keys cannot be deduplicated. Reliable reconciliation would require a durable registry/status endpoint and separate approval. |
| Secondary A — Rounding | VERIFIED | Estimate uses captured rate and normalized decimal midpoint rounding away from zero; midpoint and binary-floating edge tests pass. |
| Secondary B — Dynamic localization | FIXED_AND_VERIFIED | PaymentSummary and PaymentHistory were changed from unreliable Transloco pipe reads to `paymentText(prefs.language())`; EN→FR→AR→EN tests pass on mounted components. |
| Secondary C — Test evidence | VERIFIED | Traceability distinguishes component integration, coordinator unit, mocked HTTP, SQL, browser evidence and unverified limitations. Coverage flags remain unavailable. |

## Limitations and deferrals

Full browser reload cannot be reconciled with the accepted API; unresolved state is in-memory only. Frontend tests do not prove SQL concurrency, transaction atomicity or file scanning. Refund reversal, reassignment, revenue-affecting refunds, transfer ledger, external reconciliation, closure generation, owner payouts, expenses and adjustment engine remain approved Phase 7 deferrals. Dedicated financial Playwright acceptance is 6.5.7.
