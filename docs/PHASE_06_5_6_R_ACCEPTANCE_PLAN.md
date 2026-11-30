# 6.5.6-R · Acceptance plan and implementation gates

The R.0 audit established source evidence and the owner approved D01–D06. See the [audit](PHASE_06_5_6_R_TECHNICAL_AUDIT.md), [design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md) and [R.1 verification record](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md). The runtime acceptance scenarios below remain planned.

R.1 native LocalDB evidence is available. Windows Code Integrity still blocks the targeted xUnit assembly before discovery. Complete the targeted and unfiltered backend suites, in that order, on an approved SQL Server test host before accepting R.1. [Acceptance recovery and coverage review](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md#acceptance-recovery--2026-11-30)

## Mandatory reference journey

Use fictitious data in an isolated SQL Server catalog and a live API. Seed a confirmed reservation with 5,000 MAD original gross, 3,000 MAD effective payments, captured 20% commission and current property commission 25%. Cancel with 1,000 MAD retained fee and 100 MAD actual platform fees. Assert 900 MAD cancellation net revenue, 180 MAD commission, 720 MAD Owner share before charges and 2,000 MAD refund payable. Preserve captured rate, original amounts, release semantics and rounding.

1. In a real browser, prepare refund A for 800 MAD. Execute against the live API. Use a test transport boundary that forwards the request, waits for committed success, then drops the response to the browser. Confirm from a separate scoped request or SQL connection that the commit happened.
2. Destroy the Angular application and close the original browser context. In a separate storage context, authenticate and open the same reservation without copying A's ID, request or key. Discover A by reservation and show its successful receipt. Assert exactly one 800 MAD refund, 2,200 MAD net cash, 1,200 MAD refund payable.
3. Explicitly replay A through the executor as an authorized caller. Assert the same refund ID, no second audit movement and exactly one original refund.
4. Explicitly prepare distinct refund B for 1,200 MAD after reviewing A and refreshing the context. Execute B. Assert total refunds 2,000 MAD, net cash 1,000 MAD, zero refund payable and PartiallyRefunded. Assert commission 180 MAD, owner share 720 MAD, and reject another 1 MAD refund with `refund_exceeds_eligible`. Verify no additional financial movement or audit for that rejection.

## Failure and concurrency matrix

| Scenario | Layer | Acceptance |
| --- | --- | --- |
| Lost preparation response | SQL/API + real Edge | Request is forwarded, Prepared commits, response drops. No movement. New context discovers by reservation. Original request UUID replays the same ID, divergent/different UUID cannot bypass. Explicit resume only |
| Payment/refund/cancellation/correction/reversal success response loss | SQL/API + real Edge for each kind | Forward and drop after committed result. New context reads original ID and outcome. Correction has one reversed original and one replacement, reversal has no refund and returns original payment ID. Same-ID replay adds zero movement audits |
| Delayed prepare, concurrent tabs and concurrent authorized Managers | SQL/API + two independent Edge contexts | Different keys with same observation yield at most one slot. If the winner completes quickly, the other still gets stale context. After explicit review and a fresh context, a new compatible operation can proceed |
| Divergent material replay | SQL/API parameterized + canonicalization unit | Vary financial fields, kind or original target. Conflict even after completion. Test decimal equality, null vs empty, ordinal trim, warning-set normalization, cancellation release day and version metadata |
| Prepared and untouched | SQL/API + Edge | Restart API and SPA. No automatic execution, no balance or audit movement change. Logout, navigation, acknowledgement and elapsed time preserve server state |
| Abandon vs execute | SQL/API with independent connections and barriers | Exercise both winners. If abandon wins, pending and future executions cannot commit. If execute wins, abandon conflicts. Repeat abandonment returns same result |
| Same ID executed concurrently | SQL/API | One effect and one financial audit. Both authorized executions return original receipt once committed |
| Cross-kind and non-financial guard | SQL/API | Payment vs refund, cancellation vs payment/extend, entitlement revision/property move, confirm/expire and each remaining lifecycle mutation wait or conflict as specified. Evidence attachment checks the guard. Other reservations remain independently writable |
| Tenant and role matrix | SQL/API + mocked Angular | Foreign organization, unrelated Owner, scoped Owner, scoped Super Admin without Manager membership, disabled account, revoked/expired session, same-org different Manager, original Manager reauthenticated. Assert scoped denial, read-only projections, actual actor attribution and no leaks |
| Definitive rejection | SQL/API | Domain rejection makes no financial changes, returns reproducible typed problem and frees slot. Malformed or unauthorized input cannot mark an unrelated operation as rejected |
| Rollback and termination before commit | SQL/API failure injection | Fail after early correction/reversal SaveChanges and after inserting movement audit/result before commit. Rollback leaves Prepared, original and replacement consistent. Safe retry succeeds once |
| Termination after commit and uncertain acknowledgement | SQL/API with proxy or controlled commit boundary + live restart | Lose commit acknowledgement or kill API immediately after commit. Fresh attempt consults persisted state under lock. No rejection, duplicated effects or missing registry receipt |
| Lock timeout, deadlock and retry | SQL/API with independent transactions | Force timeout/deadlock or injected transient SQL failure. Typed retryable result, no false rejection and no partial effects. Fresh context and full transaction retry preserve ID and lock order |
| Unknown Direct-Net, closed periods and linked refunds | SQL/API | Preserve null entitlement and allowed non-increasing actions, enforce cash/stay closure guards and linked-refund protection. Successful historical replay remains possible after closure |
| PlatformPayout intent | SQL/API | New guest receipt proceeds only if eligible, missing/invalid rejected, transfer denied. Historical equivalent replay with accepted absent intent semantics remains |
| Legacy payment/refund and cancellation | SQL/API with old DB fixtures | Existing scoped equivalent replay returns original 201/200 and ID. Divergent input conflicts. Historical missing metadata remains uninferred. Fresh calls conflict while Prepared, and post-cutover require preparation |
| Audit atomicity and actor identity | SQL/API | Registry/result, domain writes and required audits commit once together. Prepare/abandon/reject remain distinguishable from movement events. Audit correlation and actual executor survive round-trip |
| Evidence partial success | SQL/API + live Edge | Movement commits, upload fails independently, new context shows movement and offers upload retry. No extra movement. Inject uncertain attachment commit and ensure referenced file is retained |

Use actual HTTP with SQL Server for atomicity, lock, deduplication and scope tests. Use Edge with API/SQL running and a selective forwarding proxy or equivalent test-only response drop for the network journeys. A browser-side synthetic error before forwarding cannot prove outcome recovery. Mocked Angular unit tests cover rehydration state, fail-closed display, stale-response rejection across identity changes, explicit user action, typed error copy, and no private persistence. Add browser checks for FR/EN/AR, RTL, dark mode, responsive screens and keyboard/screen-reader behavior.

## Migration and delivery sequence

Use additive EF migration, restrictive tenant-qualified relationship constraints and prepared-slot index. Preserve all 13 migrations and original movement keys. A fresh and a legacy catalog must reach the same schema with zero synthetic registry records. Validate SQL model/snapshot, filtered uniqueness and execution plans on representative data. Test rollback of a disposable pre-traffic migration. Once operations are recorded, application rollback must keep identity history and the guarded write boundary, or disable affected writes until repaired. The migration may never be removed as a shortcut to unblock a reservation.

| Checkpoint | Expected files and dependencies | Acceptance and required tests | Migration, security and stop gate |
| --- | --- | --- | --- |
| R.0 | Three R.0 docs and three journals. Project owner authorization and inspected baseline | Source audit, document links and whitespace check | No migration. Stop after documentation. Explicit design approval before R.1 |
| R.1 | FinancialOperation entity, finance configuration, DbContext, generated migration/snapshot and MigrationReplayTests. Depends on approved schema and SQL Server scratch catalog | Build, fresh and upgrade replay, wrong-tenant and wrong-reservation FK tests, active-slot, identity uniqueness and enum/state checks | Additive empty registry. Verify typed refs and no backfill. Stop after persistence verification |
| R.2 | Financial services, transaction coordinator, reservation revision/lifecycle, evidence and PortfolioAudit, SQL integration tests. Depends on R.1 | All five transactional executions and replay, SQL failure injection, audit/guard checks including all alternate writers | Uses R.1 schema. Prove locking and no unguarded mutation. Stop before exposing recovery API |
| R.3 | Financial operation controller, explicit DTOs/validators, scoped discovery/execute/abandon service and API tests. Depends on R.2 and compatibility decision | Routes, typed problems, read authorization, explanation of guarded legacy window, no-store on all statuses, replay and cursor tests | No expected migration. Verify auth/session, minimized projections and no request logging. Stop before UI cutover |
| R.4 | Angular coordinator, financial operations client, booking/lifecycle/calendar views, FR/EN/AR dictionaries and targeted specs. Depends on R.3 contract | Unit tests, npm build and deterministic session/context/reload UX checks | No migration or browser persistence. Fail closed, explicit resume, no accidental execution. Stop before claiming browser acceptance |
| R.5 | SQL failure/concurrency fixtures, isolated live API/Edge harness and targeted browser specs. Depends on R.4 and isolated test infrastructure | Run matrix and full 800/1,200 MAD journey. Preserve exactly one effect per ID under contention or uncertainty | Exercise fresh/legacy catalogs using fictitious data only. Stop with unresolved failures recorded |
| R.6 | Acceptance record, progress/recovery/checkpoint updates, any in-scope fixes. Depends on R.5 pass | Locked restore/build/full SQL suite, supported Node 24.15.0 npm ci/build/full Angular tests, existing plus new Edge tests with auth rate limiting, 500 kB budget, EF model/migration and diff checks | Verify cutover under approved compatibility plan. Stop for explicit R.6 acceptance. Only then can 6.5.7 be authorized |

At each gate, record files, commands, durations, results, migration effects, open decisions and next authorized work in [progress](PROGRESS.md) and [recovery](PHASE_06_RECOVERY.md). Keep current financial rules frozen, including rounding, commission, availability release, cash limits and status precedence. Test closed periods and unknown entitlement with real domain records. External settlement and reconciliation remain outside acceptance.


## Final R.1 evidence gate · 2026-11-30

The owner reported an approved-host run. The test reports and tested worktree provenance are still required to verify the results and accept R.1. [Final evidence review](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md#final-acceptance-evidence-review--2026-11-30)


## R.2 verification disposition

The owner accepted R.1 by explicit exception based on compilation and native SQL Server verification. The xUnit execution evidence remains unverified. R.2 used the owner's lightweight compilation, EF and static verification scope. Real financial integration, concurrency and crash scenarios remain subject to runtime acceptance. [R.2 integration](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md)

## R.3 verification disposition

The owner approved the Recovery & Reconciliation API implementation after the R.2 internal integration, under the approved lightweight verification policy. The public controller, explicit DTOs/validators and scoped discovery/execute/abandon service additions are implemented over the existing R.2 internal protocol; the backend solution build completed with zero errors, static authorization/DTO/redaction/replay/cursor review passed, no migration resulted, and repository hygiene checks passed. Automated runtime verification remains outstanding; real API execution, concurrency and crash scenarios remain subject to runtime acceptance. R.4 Angular recovery and the mandatory preparation cutover remain blocked pending explicit owner approval. [R.3 recovery API](PHASE_06_5_6_R3_RECOVERY_API.md)

## R.4 verification disposition under the lightweight policy

The owner authorized the Angular durable recovery client and waived mandatory automated test execution. R.4 migrated all five production mutation entry points to the R.3 prepare/execute protocol, added authoritative discovery, a durable/local state split, contextual recovery states and FR/EN/AR copy. The Angular production build and template compilation passed under Node 24.15.0; static API-contract, isolation, stale-response and legacy-caller reviews passed. Runtime recovery scenarios remain unverified, and the pre-existing financial specs still assert legacy routes and lack durable discovery fixtures; those fixtures were deliberately left untouched rather than weakened. The mandatory preparation cutover was not activated at R.4. [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md)

## R.4.1 cutover disposition

The owner explicitly approved mandatory preparation. Fresh legacy financial mutations now fail with HTTP 409 `financial_preparation_required` at the shared mutation-service boundary; historical equivalent replays, internal durable execution, reads, evidence and lifecycle paths are unchanged. Backend and Angular builds passed under the lightweight policy. Runtime behavior is unverified and the 42 intermediate frontend failures remain unresolved verification debt. See [R.4.1 cutover](PHASE_06_5_6_R4_1_MANDATORY_PREPARATION_CUTOVER.md).

## R.5 acceptance disposition

The owner approved R.5 as a focused static hardening checkpoint. Concurrency, lock order, state transitions, uncertain outcomes, Angular recovery, cutover, security, evidence and the financial reference case were reviewed statically; two confirmed defects were corrected (discovery cursor duplication and stale recovery responses) and both builds pass. No runtime scenario was executed and no test fixture was repaired. See [R.5 hardening](PHASE_06_5_6_R5_CONCURRENCY_FAILURE_HARDENING.md).

R.6 closed the implementation under the lightweight policy with a consolidated matrix, risk register and handoff. Implementation acceptance is recorded; runtime acceptance and production readiness remain outstanding. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).

6.5.7 executed focused runtime checks against a disposable catalog: all five durable mutations, mandatory preparation, the reference journey, API-level lost-prepare/lost-execute recovery, historical replay, second-Manager protections and evidence behavior. Results are recorded in [6.5.7 functional acceptance](PHASE_06_5_7_FINANCIAL_FUNCTIONAL_ACCEPTANCE.md); browser-level recovery and full regression remain unverified.

6.5.8 added browser visual/performance evidence. Browser-level lost-response/multi-tab/session checks remain incomplete. See [6.5.8 UI/performance](PHASE_06_5_8_FINANCIAL_UI_PERFORMANCE.md).

6.5.9 final financial acceptance consolidated implementation, actual evidence, missing verification and production blockers without claiming full regression. See [6.5.9 final acceptance](PHASE_06_5_9_FINAL_FINANCIAL_ACCEPTANCE.md) and [technical debt](TECHNICAL_DEBT.md).
