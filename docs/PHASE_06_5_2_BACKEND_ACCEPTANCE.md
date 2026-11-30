# Checkpoint 6.5.2-E — Final financial backend acceptance

The approved 6.5.2-D baseline recorded 131 passing SQL integration tests and 13 applied migrations through `20261128131537_FinancialIdempotencyIndex`. Checkpoint 6.5.2-E.7 completed the final full regression and acceptance evidence recorded below. The 131-test result is a historical baseline; the current complete result is 171/171.

## SQL coverage reconciliation

| Requirement | Existing SQL coverage | Acceptance status |
| --- | --- | --- |
| Refund versus cancellation | `FinancialRefundVersusCancellation` | Both transaction orders verified on LocalDB in E.2. See outcomes below. |
| Atomic payment correction rollback | `FinancialPaymentCorrectionAtomicRollback` | Strengthened. The original test injected failure before the first save. The updated test injects failure after saving correction state and audit inside the transaction, and asserts original record, relationship fields, status, audit, effective totals and successful retry. See verification below. |
| Payment versus entitlement revision | `FinancialPaymentVersusEntitlementRevision` | Both transaction orders and stale version rejection verified on LocalDB in E.2. See outcomes below. |
| Stale conflicting financial mutation | `FinancialStaleRowVersionRejected` | A genuine obsolete-token cancellation and fresh-token retry are verified in E.3. |
| Other financial concurrency | `FinancialConcurrentPaymentsCompeteForBalance`, `FinancialConcurrentRefundsCompeteForBalance`, `FinancialPaymentVersusCancellation`, `FinancialRefundVersusPaymentCorrection`, `FinancialConcurrentDuplicatePaymentReversal`, `FinancialCancellationVersusConfirmation`, `FinancialCancellationVersusCheckIn` | Existing baseline coverage. E.3 covers lock timeout, reservation independence and cancellation versus extension. |
| Payment idempotency | `FinancialIdempotencyPaymentRetryNoDuplicate`, `FinancialIdempotencyPaymentDifferentMethodConflict` | Implemented but insufficiently tested. Sequential payment retries cover amount, method and recipient differences. Concurrent equivalent requests, evidence changes, unauthorized replay, rollback retry, persisted key and audit assertions remain open. |
| Refund idempotency | `FinancialConcurrentRefundsCompeteForBalance` | Missing qualifying tests for equivalent concurrent retries and conflicting request content, including evidence and payment allocation. The existing balance race serves a different purpose. |
| Cancellation idempotency | `FinancialCancellationRetrySafe` | Equivalent sequential replay checks HTTP success only. The owner-approved divergent replay conflict is implemented under authorization and the transaction locks. |
| Closed-period cancellation | `ClosedPeriodCancellationRejected`, `OpenPeriodCancellationSucceeds` | Implemented but insufficiently tested. Closed-period conflict asserted, but boundary dates depend on the current day. Spanning periods and persisted history invariants remain open. |
| Closed-period cash append | `ClosedPeriodPaymentAllowedAppendOnly` | Implemented but insufficiently tested. The fixture does not guarantee that the stay overlaps the closed month while cash is recorded in an open month. Refund settlement, closed-period reversal and correction, and protected record comparisons still need dedicated checks. |
| Revenue-affecting refunds and refund reversal | [Approved additional decisions](RESERVATION_FINANCIAL_AUDIT.md#approved-additional-decisions-resolved-during-65-a) | Explicitly deferred. Phase 6.5 records settlement refunds and has no refund reversal endpoint. |
| Reference cancellation scenario | `FinancialCancellationScenarioB` | Existing smaller-scale fixture. Exact MAD values and unchanged economic metrics after both refunds remain unverified. |

## Checkpoint 6.5.2-E.1 atomic rollback acceptance

**Requirements.** Financial mutation, payment status and audit must commit or roll back atomically; a failure after the first save must leave no partial state and permit a successful same-key retry.

**Implementation and tests.** `PaymentManagement`, `RefundManagement` and `CancellationManagement` share one transaction for the movement, key, status and audit. `FinancialPaymentCorrectionAtomicRollback` injects failure after correction state and audit are saved. `FinancialIdempotencyRetryAfterRollback(refund: False/True)` covers payment and refund rollback after the audit save, and `FailedSaveReleasesLockAndRetryDoesNotDuplicateRows` covers lock release.

**Evidence.** The E.1 targeted run passed 5/5. The E.7 complete regression passed all 171 discovered tests with zero skips. No atomicity defect remains in the approved scope.

**Limitations.** SQL deadlock simulation and client-disconnection simulation remain documented limitations, not executed tests.

**Status.** IMPLEMENTED_AND_VERIFIED.

## Defect corrected

Payment creation, correction, reversal and refund creation recorded audit entries after the final save. The audit insert now participates in the same transaction as the financial state change.

## Verification and recovery

The thirty source rules are in the [approved specification](PHASE_06_5_SPEC.md#eighteen-approved-business-decisions) and [financial audit](RESERVATION_FINANCIAL_AUDIT.md#approved-additional-decisions-resolved-during-65-a). A rule-by-rule implementation and SQL evidence matrix remains open.

The replacement identifier is now assigned before linking it to the original payment. The first real SQL run exposed an empty persisted replacement link. After the fix, the strengthened rollback test passed on LocalDB (1 passed, 0 failed, 0 skipped).

Locked solution restore and full solution build succeeded with NU1900 warnings because the sandbox could not access the NuGet advisory feed. The separate production vulnerability audit, including transitive packages, succeeded with no findings when run with feed access. EF detected no model drift. EF listed 13 source migrations, but the applied inventory could not be confirmed because the design-time database connection string was missing. The full SQL suite and API/database readiness checks remain pending.


## Checkpoint 6.5.2-E.2 transaction order verification

Each theory runs two HTTP requests with separate DbContexts. The first is held after SQL Server acquires the transaction-owned financial lock. The second signals when its command reaches the same lock, then the gate releases the first. The tests do not depend on delays.

| Test and first lock holder | HTTP outcomes | Persisted results (MAD) |
| --- | --- | --- |
| `FinancialRefundVersusCancellation(true)`, refund first | Refund 409 `refund_exceeds_eligible`, cancellation 200 | One cancellation, no refund or refund audit. Payments and cash 3,000, entitlement 1,000, refund payable 2,000. |
| `FinancialRefundVersusCancellation(false)`, cancellation first | Cancellation 200, refund 201 | One cancellation and one 800 refund with one audit each. Payments 3,000, cash 2,200, entitlement 1,000, refund payable 1,200. |
| `FinancialPaymentVersusEntitlementRevision(true)`, payment first | Payment 201, revision 200 | Payments 4,000, revised entitlement 3,500, outstanding zero, refund payable 500, Paid. |
| `FinancialPaymentVersusEntitlementRevision(false)`, revision first | Revision 200, payment 409 `payment_overpayment` | Payments 3,000, revised entitlement 3,500, outstanding 500, refund payable zero, PartiallyPaid. The rejected payment produces no financial or audit row. |

The approved overpayment rule governs new payments against the outstanding balance at acceptance. The approved revision workflow allows accepted pricing changes on the confirmed fixture. A later reduction therefore creates a refund payable on previously valid cash. Both revision cases preserve the 5,000 MAD original price revision and the 20% commission rate snapshot, accept two nights at 1,750 MAD, and persist the revised 700 MAD commission. Each revision advances the rowversion. A further PUT using the original token returns 409 `availability_stale` and creates no additional price or audit revision.

Both cancellation cases retain original gross 5,000 MAD, platform fees 500 MAD, original net 4,500 MAD and original commission 900 MAD at 20%. The cancellation economics persist at 900 MAD net revenue, 180 MAD commission and 720 MAD Owner share before charges in both cases. The original nightly prices are preserved and the released dates can be rebooked. The settlement refund only reduces cash and refund payable.

Revision takes the availability and property locks before the financial lock and validates a reservation fetched after the lock. Cancellation takes the availability property lock, then the financial lock, then loads the reservation for mutation. Payment and refund creation refresh the locked reservation and recheck property access. Refunds are capped at the actual refund payable. The revision refreshes payment status from persisted payments when entitlement changes. Financial mutation audits remain in the same transaction. At E.2, correction and reversal still retained a reservation loaded before acquiring the financial lock. E.3 adds the authoritative reload.

The four transaction orders and `FinancialPaymentCorrectionAtomicRollback` passed together (5 passed, 0 failed, 0 skipped). Backend build passed with one NU1900 advisory feed warning and no errors. EF reported no pending model changes.

The expanded targeted LocalDB regression passed **39/39 with zero skipped** (2 min 46 s). It included both transaction orders for each theory, the correction rollback, refund eligibility, authorization and evidence, closed-period coverage, reservation revisions and both migration replay tests. The previous 131/131 baseline is historical. The full regression for these changes is reserved for E.7. E.2 is ready for review before E.3.

## Checkpoint 6.5.2-E.3 financial locking

| SQL test | Order and expected persisted result |
| --- | --- |
| `FinancialLockTimeoutRejectedWithoutSideEffects` | A separate transaction acquires the real financial lock. The payment returns 503 `financial_lock_timeout` with a 350 ms SQL wait setting. The original payment, audit, balance, status and rowversion are preserved. The rejected request leaves no payment, refund, cancellation or key. After rollback the same keyed request creates one payment and one audit, and a new transaction acquires the lock immediately. |
| `FinancialIndependentReservationsDoNotBlockEachOther` | Reservation B posts a payment while A's lock is still held, on the same and different properties. Payment and audit rows remain scoped, and both reservation keys can be reacquired after their successful commits. On a shared property, holding the real availability property lock yields 503 `availability_lock_timeout` for a competing cancellation and preserves the second reservation. |
| `FinancialStaleRowVersionRejected` | A payment changes the status and reservation rowversion. An otherwise eligible cancellation with the obsolete token returns 409 `availability_stale` before the first cancellation is ever recorded. The current version permits one cancellation with 4,000 MAD payable and one audit record. Existing cancellation replay behavior is unchanged. |
| `FinancialCancellationVersusExtension` | Cancellation requires Pending or Confirmed. Extension requires CheckedIn. Confirmed extension returns 409 `reservation_lifecycle_transition_invalid` and CheckedIn cancellation with a current token returns 409 `reservation_cancellation_not_allowed`. An authorized full payment wins the financial lock over the CheckedIn extension, which then returns 409 `availability_stale`. Dates, original pricing and commission, availability hold, 5,000 MAD entitlement, valid payments and check-in history are preserved with no extension or cancellation record or audit. |

The application lock scope is one reservation. The existing availability and portfolio property locks precede the financial lock when required. The financial SQL wait is configurable through `Availability:FinancialLockTimeoutMilliseconds` and retains the 10-second production default. SQL timeout, lock cancellation and deadlock results map to typed financial availability responses. A cancelled request propagates its cancellation token. The timeout test exercises rollback and commit lock release. It does not simulate a financial deadlock or client disconnect.

Confirmation and extension now acquire property and financial locks before reading the authoritative booking row. Payment correction and reversal reload the reservation after waiting. Evidence attachment locks the original property and reservation before reloading and rechecking authorization, with a stale conflict if the booking moved. Audit writes continue to share the mutation transaction.

The final targeted regression passed **22/22 with zero failures and zero skips** on disposable LocalDB. It included all five E.3 cases, the E.1 atomic correction rollback, all four E.2 transaction orders, and related lifecycle, evidence and locking regressions. Backend build succeeded with one NU1900 advisory-feed warning and zero errors. EF reported no pending model changes. Git diff check passed with line-ending warnings only. E.4 awaits approval and the full SQL regression remains reserved for E.7.

## Checkpoint 6.5.2-E.4 idempotency acceptance

Prior payment tests verified sequential replay plus amount, method and recipient conflicts. The competing-refund tests verified balance contention with distinct requests, leaving equivalent refund replay open. E.1 exercised correction rollback and E.3 exercised retry after lock timeout. Neither exercised a keyed payment or refund rollback after the audit save.

| E.4 test | Coverage |
| --- | --- |
| `FinancialConcurrentEquivalentPaymentRequests` | Separate requests reach the same SQL transaction lock. One payment, key and creation audit, identical returned IDs, balance changes once, original economics preserved. |
| `FinancialPaymentIdempotencyContentConflict` | Every material payment field, normalized text/key replay, evidence attachment after creation, unchanged financial summary. |
| `FinancialConcurrentEquivalentRefundRequests` | Same synchronization, one settlement and creation audit. Cash and payable fall by 800 MAD once. Cancellation economics remain 900 net, 180 commission and 720 Owner share before charges. |
| `FinancialRefundIdempotencyContentConflict` | Every material refund field including linked payment, normalized text/key, later evidence and unchanged financial summary. |
| `FinancialCancellationRetrySafe` | Equivalent replay resolves to the same original record, status transition and audit, despite its obsolete version. |
| `FinancialCancellationConflictingReplayRejected` | Verifies HTTP 409 `idempotency_conflict` for divergent material fields and preservation of the original result and audit. |
| `FinancialCancellationLegacyReplayPreservesOriginal` | A migrated-shape cancellation replays using its original reason and retained fee. Conflicts on those known fields are rejected. Placeholder initiator, unknown fees and missing audit/status history are preserved. |
| `FinancialUnauthorizedIdempotentReplayRejected` | Payment and refund replays receive 403 for a foreign Manager or an Owner, and 404 for a reservation outside the authenticated tenant path. The original authorized records remain single. |
| `FinancialIdempotencyRetryAfterRollback` | Payment and refund failures injected after saving the financial row and audit but before commit. State, version, totals and audit roll back. Same-key retry creates one mutation and one audit. |
| `FinancialMigrationsFreshReplay` and `FinancialMigrationsLegacyUpgrade` | Disposable SQL catalogs verify filtered unique scope, same key reuse across reservations, the typed duplicate refund index conflict, and legacy nullable keys. |

The [financial API contract](RESERVATION_FINANCIAL_API.md) records lookup normalization, authorization order, conflict precedence, and the limitation on legacy evidence attachment provenance. E.3 still does not simulate a financial deadlock or client disconnection.

Targeted LocalDB regression passed **25/25 with zero failures and zero skips** in about 2 min 14 s. It covered E.4, the atomic correction rollback from E.1, both E.2 orderings for both pairs, E.3 timeout and stale version, financial security and fresh and legacy migration replay. Backend build passed with one NU1900 advisory-feed warning and zero errors. EF reported no pending model changes. Git diff check passed with line-ending warnings. The complete regression remains scheduled for E.7. The owner subsequently approved the divergent cancellation replay conflict.

### Owner-approved cancellation replay finalization · 2026-11-29

Final E.4 targeted LocalDB regression passed **26/26, zero failed, zero skipped** (2 min 28 s). The initial run passed 25/26. Its sole failure was fixture setup: EF rejected the unspecified timestamp kind on the legacy sentinel. The rerun used the same sentinel value with UTC kind. Build succeeded with one NU1900 advisory-feed warning and zero errors. EF reported no pending model changes. Git diff check passed with line-ending warnings only. The migration files were not modified. E.4 is ready for review and E.5 awaits explicit approval. Full SQL regression remains reserved for E.7.

## Checkpoint 6.5.2-E.5 closed financial period protection

Before E.5, the stay guard existed for cancellation, but the cancellation and payment fixtures depended on the host date. The payment test did not establish a closed economic month and an open cash month. Cash-date guards and original/replacement payment protection were missing. Existing SQL trigger coverage checked errors, with persisted state verification added here. Revenue-affecting refunds, refund reversal, settlement and adjustment engines are Phase 7 deferrals.

| Test | Boundary and persisted invariant |
| --- | --- |
| `ClosedPeriodCancellationRejected` | Closed January cancellation and entitlement revision return 409 `financial_period_closed`. The financial, availability and audit snapshot is preserved. |
| `OpenPeriodCancellationSucceeds` | The February stay cancels with HTTP 200 while January is closed. Closure and allocation snapshots remain unchanged. |
| `FinancialCancellationAcrossClosedAndOpenPeriodsRejected` | Jan 31 and Feb 1 have accepted prices and allocated economics on either side of the boundary. The entire cancellation is rejected. The snapshot includes dates, hold state, prices, nightly allocations, commission, closures and rowversions, closure lines, payment history, historical financial transactions and audit. |
| `ClosedPeriodPaymentAllowedAppendOnly` | January cash is rejected. February cash succeeds once on a checked-out January stay. The paid date, received amount, balance and status reflect the new cash entry. Economic history and the owner economic share remain unchanged. |
| `ClosedPeriodSettlementRefundAllowedAppendOnly` | January cash is rejected. A February settlement reduces net cash and refund payable by 250 MAD. Excess is rejected, and recognized cancellation net 180 MAD, commission 36 MAD and owner share before charges 144 MAD remain unchanged. |
| `ClosedPeriodPaymentReversalRejected` and `ClosedPeriodPaymentCorrectionRejected` | Protected originals and a closed-month replacement are rejected atomically. Open-month counterparts succeed. An authorized equivalent replay can still retrieve the protected original. Evidence can attach without changing amounts. |
| `ClosedPeriodExtensionPreservesEconomicHistory` | The existing extension path rejects a protected date and leaves the booking, allocations, closures and audit untouched. |
| `ClosedPeriodRejectsUpdatesAndAdditionalLines` | Existing SQL Server triggers reject closure header changes and line insertion. The test reloads the closure and confirms that the rejected line did not persist after rollback. |

The synthetic SQL fixtures explicitly establish closed and open periods with fixed dates. The existing property-then-financial order is preserved where both locks are required. Cash-only writes retain the reservation financial lock and verify the current closure inside the transaction. No monthly closure writer is introduced. Existing SQL triggers cover closure headers and lines. Reservation amounts, allocations and transaction history are protected by the current application paths.

The final targeted SQL batch passed **25/25 with zero failures and zero skips** on disposable LocalDB catalogs (1 min 50 s). It included the E.5 matrix, E.1 correction rollback, both E.2 transaction orders for each scenario, E.3 lock timeout and stale-version tests, E.4 equivalent and conflicting replay, and fresh and legacy migration replay. Earlier fixture attempts failed before the API assertions because draft closure amounts did not satisfy the owner profit check constraint. Fixtures now seed matching net revenue, commission and owner profit. Backend build passed with one NU1900 advisory-feed warning and zero errors. EF showed no model drift. Git diff check passed with line-ending warnings. E.5 is ready for review before E.6. The full SQL regression remains scheduled for E.7.

## Checkpoint 6.5.2-E.6 business-rule traceability

See the [thirty-decision compliance matrix](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md) for the exact approved wording, E.4 clarification, formula checks, status precedence and targeted SQL evidence. Classification is 18 verified, three requiring tests, four partially implemented, four approved Phase 7 deferrals, zero non-compliant and one unresolved policy. Final targeted SQL passed 58/58 without skips. Direct-net wording and zero-entitlement overlap require owner clarification before E.7 acceptance.

### E.6 finalization after owner clarification · 2026-11-29

The superseding Direct-Net and Refunded rules are implemented and verified. The [updated matrix](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md) then had 25 verified, 1 partial and 4 approved Phase 7 deferrals. The targeted SQL result was 76/76 with no skips. Corrections with an active refund link were blocked pending allocation policy, and PlatformPayout still needed a way to distinguish a new receipt from a transfer. **Superseded by the final closure below.**

## Checkpoint 6.5.2-E.6 final closure · 2026-11-29

The owner approved both remaining decisions. The [compliance matrix](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md) now records 26 verified, 0 test-required, 0 partial, 4 approved Phase 7 deferrals, 0 non-compliant and 0 unresolved policy across the thirty original decisions.

### S07 linked-refund protection

`FinancialPaymentCorrectionPreservesExistingRefunds` now explicitly covers A–G for both the linked and unlinked cases. A supported unlinked correction with sufficient remaining receipts succeeds. A correction or reversal that would leave effective receipts below active refunds returns 409 `payment_would_invalidate_refunds`. A correction or reversal of a payment with an active explicitly linked refund returns 409 `payment_linked_to_refund`. Rejected operations leave the original payment unreversed, create no replacement, preserve the refund and its link, keep the payment status and rowversion, and write no correction or reversal audit. Closed-period coverage remains in `ClosedPeriodPaymentCorrectionRejected` and `ClosedPeriodPaymentReversalRejected`; atomic rollback and concurrency coverage remains in `FinancialPaymentCorrectionAtomicRollback` and the financial concurrency tests. Controlled refund reassignment is an approved Phase 7 limitation.

### PlatformPayout intent

`PaymentWrite` now accepts an optional `intent` (`NewGuestReceipt` or `ExistingFundsTransfer`). The smallest compatible change required no schema change and no migration. Validation runs after authorization and the financial lock, before any financial write:

| Request | Result |
| --- | --- |
| New `PlatformPayout` without `intent` | 400 `payment_intent_required` |
| New `PlatformPayout` with an unsupported value | 400 `payment_intent_invalid` |
| New `PlatformPayout` with `ExistingFundsTransfer` | 409 `financial_transfer_not_supported` |
| New `PlatformPayout` with `NewGuestReceipt`, valid amount and known entitlement | 201 |
| `ExistingFundsTransfer` on another method | 409 `financial_transfer_not_supported` |
| Historical replay with no stored intent | 201 with the original record |
| Replay with divergent `ExistingFundsTransfer` | 409 `idempotency_conflict` |
| Replay with divergent amount | 409 `idempotency_conflict` |
| Same key retried after a rejected transfer with `NewGuestReceipt` | 201 |

The intent is validated at request time and is not stored. Historical PlatformPayout records remain replayable; a divergent transfer declaration cannot match them. A failed request does not consume its key. Correction and replacement apply the same validation when the replacement method is `PlatformPayout`. Other methods remain compatible because the field is optional. The declaration is a user assertion; V1 cannot reconcile external platform transactions or detect every misclassified receipt. The transfer ledger and external reconciliation remain Phase 7.

### New and strengthened integration tests

| Test | Coverage |
| --- | --- |
| `FinancialPaymentCorrectionPreservesExistingRefunds` | Strengthened A–G linked/unlinked cases with explicit no-replacement, no-reversal, no-mutation-audit, link, status and rowversion assertions. |
| `FinancialPlatformPayoutRequiresExplicitIntent` | Missing, invalid and transfer intents rejected; no writes; same-key corrected retry succeeds. |
| `FinancialPlatformPayoutNewGuestReceiptAccepted` | 1,500 MAD platform receipt then 3,500 MAD new receipt; 5,000 MAD paid. |
| `FinancialPlatformPayoutExistingFundsTransferRejected` | 5,000 MAD entitlement, 1,500 MAD platform receipt, 3,500 MAD outstanding; transfer rejected with unchanged payments, balance, rowversion, holder, audit and key; a genuine 3,500 MAD receipt settles. |
| `FinancialPlatformPayoutEquivalentReplaySafe` | Explicit and legacy-compatible replay return the original ID; divergent transfer returns 409. |
| `FinancialPlatformPayoutDivergentIntentRejected` | Changed intent and amount return 409; a fresh-key transfer is rejected; one payment and audit remain. |
| `FinancialLegacyPlatformPayoutReplayCompatible` | Directly inserted historical PlatformPayout without intent replays with and without `NewGuestReceipt`; transfer replay returns 409. |
| `FinancialPlatformPayoutCorrectionIntentEnforced` | Missing and transfer intents rejected on correction; explicit receipt replacement succeeds; correcting back to Cash needs no intent. |
| `FinancialPlatformPayoutUnauthorizedReplayRejected` | Foreign Manager and Owner receive 403 and a foreign tenant path receives 404 before replay disclosure. |

The fund holder reference scenario remains `FinancialGrossPaymentHoldersAndDirectNetSemantics`: 2,000 MAD Manager, 1,500 MAD Owner and 1,500 MAD Platform. An additional receipt on the fully settled stay is rejected as `payment_overpayment`, and a declared existing-funds transfer is rejected even though a separate outstanding-balance fixture exists.

### Verification

The updated E.6 targeted LocalDB regression passed **96/96 with zero failed and zero skipped** (6 min 55 s). It covers all financial, closed-period, lifecycle, extension, expiration and migration-replay cases. The mandatory cancellation settlement scenario remains 5,000 MAD contractual gross, 3,000 MAD payments, 2,000 MAD refunds, 1,000 MAD net cash, 900/180/720 MAD cancellation economics and `PartiallyRefunded`. Backend build passed with zero warnings and errors. EF reported no pending model changes. Angular production build passed at 430.18 kB initial, and unit tests passed 35/35 on Node 24.15.0 with `NODE_OPTIONS=--no-experimental-webstorage`. Git diff check passed with line-ending warnings only. Thirteen migrations remain; the latest is `20261128131537_FinancialIdempotencyIndex`. No schema change was required. `HostGridDb` remains at thirteen applied migrations and was not reset. The full 131-test SQL baseline was not rerun; it remained the E.7 gate. E.6 is approved.

## Checkpoint 6.5.2-E.7 complete regression and final acceptance · 2026-11-29

**Requirements.** Execute the locked restore, complete solution build, entire SQL Server LocalDB regression, Angular build and unit suite, existing Playwright regression, security audits, migration and EF checks, health verification, documentation reconciliation and sensitive-file review without changing approved financial rules or adding a migration.

**Implementation references.** No production code or schema changed in E.7. Verified code paths remain `PaymentManagement`, `RefundManagement`, `CancellationManagement`, `FinancialIdempotency`, `FinancialEvidence`, `FinancialPaymentStatus`, `PortfolioRepository`, `PortfolioAccess`, `AuthenticationRepository` lock helpers and `ReservationPayment`/`ReservationRefund` constraints.

**Test references.** Complete suite: all 171 tests in `tests/HostGrid.Persistence.Tests`. Representative named evidence: `FinancialReferenceCancellationSettlementScenario`, `FinancialGrossPaymentHoldersAndDirectNetSemantics`, `FinancialDirectNetUnknownGuestEntitlement`, `FinancialPaymentCorrectionPreservesExistingRefunds`, `FinancialPlatformPayoutRequiresExplicitIntent`, `FinancialPlatformPayoutNewGuestReceiptAccepted`, `FinancialPlatformPayoutExistingFundsTransferRejected`, `FinancialPlatformPayoutEquivalentReplaySafe`, `FinancialPlatformPayoutDivergentIntentRejected`, `FinancialLegacyPlatformPayoutReplayCompatible`, `FinancialPlatformPayoutCorrectionIntentEnforced`, `FinancialPlatformPayoutUnauthorizedReplayRejected`, `FinancialConcurrentPaymentsCompeteForBalance`, `FinancialConcurrentRefundsCompeteForBalance`, `FinancialConcurrentEquivalentPaymentRequests`, `FinancialConcurrentEquivalentRefundRequests`, `FinancialPaymentVersusCancellation`, `FinancialRefundVersusCancellation`, `FinancialRefundVersusPaymentCorrection`, `FinancialPaymentVersusEntitlementRevision`, `FinancialLockTimeoutRejectedWithoutSideEffects`, `FinancialIndependentReservationsDoNotBlockEachOther`, `FinancialStaleRowVersionRejected`, `FinancialPaymentCorrectionAtomicRollback`, `FinancialIdempotencyRetryAfterRollback`, `ClosedPeriodCancellationRejected`, `ClosedPeriodPaymentAllowedAppendOnly`, `ClosedPeriodSettlementRefundAllowedAppendOnly`, `ClosedPeriodPaymentReversalRejected`, `ClosedPeriodPaymentCorrectionRejected`, `FinancialMigrationsFreshReplay` and `FinancialMigrationsLegacyUpgrade`.

**Verification evidence (commands and measured results).**

| Command | Result |
| --- | --- |
| `dotnet restore HostGrid.slnx --locked-mode` | Exit 0; backend and test projects restored; no lockfile drift. |
| `npm.cmd ci` (Node 24.15.0) | Exit 0; 518 packages added, 525 audited; 16 moderate advisories reported, all in development tooling. |
| `dotnet build HostGrid.slnx --no-restore` | Exit 0; 0 warnings, 0 errors; both projects compiled. |
| `dotnet test HostGrid.slnx --no-build` | Exit 0; **171 discovered, 171 executed, 171 passed, 0 failed, 0 skipped**; 11 min 39 s; one test project. |
| `dotnet ef migrations has-pending-model-changes --project backend --no-build` | Exit 0; no pending model changes. |
| `sqlcmd` on `HostGridDb` | 13 applied migrations, latest `20261128131537_FinancialIdempotencyIndex`; no reset. |
| `npm.cmd run build` (Node 24.15.0) | Exit 0; initial total **430.18 kB**, transfer **115.15 kB**, under the unchanged 500 kB budget; 24.694 s. |
| `npm.cmd test -- --watch=false` (Node 24.15.0) | Exit 0; 10 files, **35/35 passed**, 76.84 s. A second run on Node 24 without `NODE_OPTIONS` also passed 35/35 in 71.57 s, so the earlier Node 26 localStorage workaround is not required with the supported toolchain. |
| Approved local browser harness with Edge channel, disposable LocalDB catalog, Mailpit and rate limiting enabled | **13 discovered, 13 executed, 13 passed, 0 failed, 0 skipped** in 1.8 m. An earlier run had one fixture skip because the lifecycle screenshot directory was unset; that disposable fixture was supplied for the final run. |
| `dotnet list HostGrid.slnx package --vulnerable --include-transitive` | Exit 0; no vulnerable direct or transitive packages from the configured sources. |
| `npm.cmd audit --omit=dev --json` | Exit 0; 0 production vulnerabilities. |
| `npm.cmd audit --json` | Exit 1; 16 moderate development-tooling advisories (`@angular/cli`, npm packaging/sigstore/tuf chain); no forced fix or major upgrade applied. |
| Direct and proxied health, OpenAPI and Scalar | Direct `http://localhost:5025/api/v1/health/live` and `/ready`: HTTP 200 `Healthy`; proxied `http://localhost:4200/api/v1/health/live` and `/ready`: HTTP 200 `Healthy`; direct `/openapi/v1.json`: HTTP 200 OpenAPI 3.1.1; direct `/scalar/v1`: HTTP 200 HTML. Proxied OpenAPI is not mapped by the dev proxy and is not required. |
| Relative documentation links | 52 Markdown files scanned, 301 relative links checked, 0 broken. |
| Git review | 59 status entries (27 modified, 32 untracked); tracked diff 682 insertions/42 deletions; `git diff --check` 0 whitespace errors and 25 LF/CRLF conversion warnings; no secret-pattern hits and no database, private-key or local environment files in the worktree status. |

**Mandatory financial invariants.** `FinancialReferenceCancellationSettlementScenario` verifies gross 5,000 MAD, platform fees 500 MAD, original net 4,500 MAD, payments 3,000 MAD, captured rate 20%, current rate 25%, retained fee 1,000 MAD, cancellation platform fees 100 MAD, cancellation net 900 MAD, commission 180 MAD, owner share before charges 720 MAD, refunds 800 then 1,200 MAD, net cash 1,000 MAD, refund payable 0, `PartiallyRefunded`, preserved 5,000 MAD revision and 20% snapshot, and rejection of an additional 1 MAD refund with `refund_exceeds_eligible`. Direct-Net unknown balances remain null, full-refund precedence holds, zero entitlement without movements remains Paid, holder totals remain 2,000/1,500/1,500 MAD, linked active refunds block correction and reversal, and declared existing-funds transfers cannot increase receipts.

**Final acceptance matrix.**

| Checkpoint | Requirements and implementation | Test evidence | Limitations | Status |
| --- | --- | --- | --- | --- |
| E.1 Atomic rollback | Movement, key, status and audit share one transaction in the financial services. | `FinancialPaymentCorrectionAtomicRollback`, `FinancialIdempotencyRetryAfterRollback`, `FailedSaveReleasesLockAndRetryDoesNotDuplicateRows`; included in 171/171. | Deadlock and client-disconnect simulations remain documented limitations. | ACCEPTED |
| E.2 Financial concurrency | Both transaction orders for refund/cancellation and payment/entitlement revision under the reservation financial lock. | `FinancialRefundVersusCancellation`, `FinancialPaymentVersusEntitlementRevision`; included in 171/171. | Synthetic contention uses deterministic gating, not production fault injection. | ACCEPTED |
| E.3 Locks and stale versions | Transaction-owned `sp_getapplock`, property-before-financial order where both apply, authoritative reload, typed timeout and stale conflicts. | `FinancialLockTimeoutRejectedWithoutSideEffects`, `FinancialIndependentReservationsDoNotBlockEachOther`, `FinancialStaleRowVersionRejected`, `FinancialCancellationVersusExtension`; included in 171/171. | No simulated financial deadlock or disconnection. | ACCEPTED |
| E.4 Idempotency | Normalized keys, material content comparison, authorization before disclosure, keyed rollback retry, cancellation replay decisions. | Payment/refund/cancellation replay, conflict, unauthorized and rollback tests; included in 171/171. | Legacy evidence attachment provenance cannot always be reconstructed. | ACCEPTED |
| E.5 Closed-period protection | Stay-date and cash-date guards inside the transaction; append-only eligible cash; preserved economic history. | Closed-period cancellation, mixed-month, payment, refund, reversal, correction and SQL trigger tests; included in 171/171. | No monthly closure generation in 6.5.2. | ACCEPTED |
| E.6 Business-rule compliance | 30 decisions, 26 verified and 4 approved Phase 7 deferrals; S07 linked-refund block and PlatformPayout explicit intent. | E.6 reference scenario, holder, S07 and eight PlatformPayout tests; included in 171/171. | Intent is request-time only; refund reassignment, transfer ledger and reconciliation deferred. | ACCEPTED |
| E.7 Complete regression and final acceptance | Locked restore, full build, complete LocalDB suite, Angular, Playwright, audits, migration, health, docs and Git review. | 171/171 backend, 35/35 Angular, 13/13 Edge, 0 production vulnerabilities, EF/model/migration checks passed. | The Edge run confirms existing navigation, responsive and RTL behavior only, not comprehensive financial UI acceptance; full Angular financial UI and FR/EN/AR localization are mandatory 6.5.3–6.5.5 work and new financial UI acceptance is scheduled for 6.5.7. Production malware scanning/quarantine release and operator-assisted MFA recovery remain risk-register items. | ACCEPTED |

The [thirty-decision matrix](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md) is unchanged: 26 implemented and verified, 0 requiring tests, 0 partially implemented, 4 approved Phase 7 deferrals, 0 non-compliant, 0 unresolved. The separately approved E.4, Direct-Net, Refunded, S07 and PlatformPayout clarifications remain in force. E.7 is complete and awaits explicit project-owner acceptance; checkpoint 6.5.3 has not started.
