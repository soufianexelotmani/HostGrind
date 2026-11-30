# 6.5.6-R.0 · Durable financial reconciliation design

The project owner approved D01–D06 and authorized R.1 persistence. The following decisions govern later checkpoints. See the [technical audit](PHASE_06_5_6_R_TECHNICAL_AUDIT.md), [acceptance plan](PHASE_06_5_6_R_ACCEPTANCE_PLAN.md) and [R.1 persistence record](PHASE_06_5_6_R1_DURABLE_REGISTRY_PERSISTENCE.md).

| Decision | Approved scope |
| --- | --- |
| D01 | Dedicated durable registry using Prepare, Execute and Recover |
| D02 | Preserve authorized historical legacy replays, then require durable preparation for new financial writes |
| D03 | A second authorized Manager may detect a blocker and abandon only after the server proves safety. Cross-Manager execution is excluded |
| D04 | Retain minimal typed intent while Prepared and remove redundant intent at terminal resolution |
| D05 | Retain durable identities and minimal results without automatic expiration |
| D06 | Payment correction returns typed original and replacement payment IDs |

## Alternatives

| Criterion | A · Extend movement keys and cancellation replay | B · Registry written with the movement in one request | C · Durable prepare, execute and recover |
| --- | --- | --- | --- |
| Full reload | Needs original key or inference from history | Completed results discoverable | Prepared and completed results discoverable |
| Lost preparation response | No preparation | No preparation | Discover by reservation or repeat the same preparation |
| Lost execution response | Existing keyed replay or cancellation content | Discover committed result | Discover outcome or explicitly resume the same operation |
| Tabs/devices | No shared unresolved state | Shared committed history | Shared active slot and committed history |
| Different keys | Independent | Can serialize writes, eventual second key still valid | One active slot, stale preparation context rejected |
| Cross-kind blocking | Requires separate mechanism | Only while transaction executes | SQL slot persists between requests |
| Correction/reversal | Additional identities and provenance per mutation | Unified replay | Unified replay with approved intent discoverable first |
| SQL atomicity | Existing writes/audits, expanded per kind | Registry result co-commits | Preparation commits separately, execution and result co-commit |
| Crash recovery | Domain-specific | Transaction rollback can erase the only intent | Rollback preserves preparation, committed success is durable |
| Authorization | Existing endpoints | Endpoint and result authorization | Fresh scope checks for each action, scoped discovery |
| Data minimization | Lowest additional storage | Fingerprint and results sufficient | Temporarily stores bounded typed intent |
| Migration | Several domain-specific changes if extended | One registry plus result relationships | Registry, result relationships and filtered unique index |
| Legacy APIs | Closest fit | Straightforward adapters | Guarded transition and explicit cutover required |
| Operations | Low server cost, difficult ambiguity resolution | Moderate | Moderate, with unresolved intents requiring authorized decisions |
| Monolith fit | Yes | Yes | Yes, reuses scoped EF context and transaction-owned locks |

Choose C. A movement row cannot represent a confirmed intent before execution. B makes a committed movement easier to find but loses the pending intent on rollback. C uses SQL Server and the existing modular monolith. No additional infrastructure or dependency is needed.

## SQL persistence

Proposed `finance.FinancialOperation`. Columns are required unless marked nullable.

| Field | SQL type | Purpose |
| --- | --- | --- |
| Id | uniqueidentifier | Server-generated PK, stable across server retries |
| CreationOrder | bigint IDENTITY | Monotonic creation order allocated under the reservation lock, indexed with reservation scope for context lookup |
| OrganizationId, ReservationId | uniqueidentifier | Composite FK to booking.Reservation (OrganizationId, Id), NO ACTION |
| ClientRequestId | uniqueidentifier | Nonempty client-generated preparation identity, scoped across kinds and users by reservation |
| Kind, State | tinyint | Enumerated kinds 1 payment, 2 refund, 3 cancellation, 4 correction, 5 reversal. States below |
| InitiatedBy, ResolvedBy | uniqueidentifier, latter nullable | Identity user FKs, NO ACTION. Resolver is actual executor or abandoner |
| Fingerprint, FingerprintVersion | binary(32), smallint | SHA-256 over versioned canonical content, version starts at 1 |
| PreparedIntent | nvarchar(max) | Nullable. Bounded versioned serialization of validated typed fields, ISJSON and DATALENGTH <= 16384 checks when present |
| CreatedAt, CompletedAt | datetime2(7), latter nullable | UTC. No separate UpdatedAt with one transition per row |
| OriginalPaymentId, ResultPaymentId, ResultRefundId, ResultCancellationId | uniqueidentifier, nullable | Typed booking references described below |
| ResultCode | varchar(80), nullable | Stable allowlisted outcome or domain rejection code |
| RowVersion | rowversion | Concurrency check and opaque context token input |

Unique indexes on (OrganizationId, ReservationId, ClientRequestId) and filtered (OrganizationId, ReservationId) WHERE State = 1. Index (OrganizationId, ReservationId, CompletedAt DESC, Id DESC) supports terminal discovery with deterministic cursor. Add or reuse alternate keys (OrganizationId, Id, ReservationId) on booking payments, refunds and cancellations for the typed composite FKs (NO ACTION). Reversal returns OriginalPaymentId. Correction returns OriginalPaymentId and ResultPaymentId, which must differ. Payment, refund and cancellation each have their own result column. Only successful rows carry typed references. Check constraints enforce allowed states/kinds, state/payload/timestamp/actor/code consistency, CompletedAt >= CreatedAt and required/excluded result columns by kind. Result-to-original correction linkage is verified in the same transaction against existing domain relations. Current tenant membership is authorization, so historical actor FKs target identity users and do not require live membership rows. Resolve PropertyId through Reservation and reauthorize under lock. The operation ID is the durable audit join value in structured audit metadata, alongside the existing per-request trace ID. No duplicate correlation column or polymorphic FK.

```mermaid
erDiagram
    RESERVATION ||--o{ FINANCIAL_OPERATION : scopes
    APP_USER ||--o{ FINANCIAL_OPERATION : initiates
    APP_USER o|--o{ FINANCIAL_OPERATION : resolves
    RESERVATION_PAYMENT o|--o{ FINANCIAL_OPERATION : original
    RESERVATION_PAYMENT o|--o{ FINANCIAL_OPERATION : result
    RESERVATION_REFUND o|--o{ FINANCIAL_OPERATION : result
    RESERVATION_CANCELLATION o|--o{ FINANCIAL_OPERATION : result
```

## States and proof of outcome

| State | Persisted data | Transition and actor | Lock and execution | Recovery and blocking |
| --- | --- | --- | --- | --- |
| 1 Prepared | Identity, actor, fingerprint, typed intent and creation time | Created by Manager. Execute requires the currently authorized initiator. A currently authorized Manager may explicitly abandon after the server proves safety | Reservation-financial lock for every state change. Cancellation execution also takes availability first. Execute allowed only here | Blocks incompatible operations. Client exit preserves the slot. Server exit/pre-commit SQL rollback leaves an existing preparation intact. A rolled-back preparation insert creates no row |
| 2 Succeeded | Identity, fingerprint, typed result refs, actor, code and completion time | Execute commits from Prepared | Terminal. Replay reads original result under serialization | Discovered after client/server exit, including after commit-before-response. A rollback cannot leave this row. Frees slot |
| 3 DefinitivelyRejected | Identity, fingerprint, allowlisted rejection, actor and completion time | Explicit execution, deterministic domain rejection proven before writes or after verified rollback to savepoint | Terminal. Same-state replay returns same error. Uncertain outcomes cannot enter this state | Durable once committed. Rejection transaction rollback leaves Prepared. Frees slot |
| 4 AbandonedBeforeExecution | Identity, fingerprint, abandoner, code and completion time | Explicit abandon under lock when still Prepared | Terminal. Atomically prevents any future execution, including one already waiting | Durable once committed. Abandonment rollback leaves Prepared. Frees slot |

Prepared can include a rolled-back prior attempt. Abandonment proves absence of a **committed** mutation and prevents later commits. The transaction-owned lock serves as the execution-in-progress signal. Another writer must wait or retry on timeout. No separately committed Executing or ambiguous Failed state. Discovery may show the last committed Prepared snapshot while execution is in flight. Refresh, dismissal, acknowledgement, logout and elapsed time never clear it.

## Identity and recoverable intent

Canonicalize a versioned, fixed-order typed encoding on the server. Include kind, preserve null versus empty and decimal value equality, encode MAD and enums according to existing validation, use ISO calendar dates and stable GUID representations. Reuse accepted trimming and ordinal text comparisons. Enforce input ranges and bounds before hashing or serialization, without silently truncating. UUID identity, context token, trace ID and HTTP transport headers are outside the fingerprint. A repeated UUID is compared before context freshness checks using the original canonicalization version. Different kind or material fields produce 409. A different Manager resolves via operation ID and current authorization.

| Kind | Approved request content bound to the operation |
| --- | --- |
| Payment | amount, currency, paidOn, method, receiver, reference, notes, evidenceFileId, normalized intent |
| Refund | amount, currency, refundedOn, method, payer, reason, reference, evidenceFileId, optional linked paymentId |
| Cancellation | reason, initiator, retainedFee, actualPlatformFees with null preserved, releaseRemainingNights, normalized release intent and sorted/distinct trimmed case-sensitive warnings |
| Correction | Original paymentId, reason, replacement payment material fields, including replacement evidence and intent. Existing domain rules still generate the replacement notes. A newly approved correction DTO omits replacement notes because the current service ignores them |
| Reversal | Original paymentId and trimmed reason |

For durable PlatformPayout preparation require NewGuestReceipt on new receipts/replacements and retain it while Prepared. Transfers remain rejected. Preserve legacy replay rules for historical keys and absent intent. Capture cancellation version as an eight-byte precondition in PreparedIntent, outside material equality. A repeat never updates the stored version. Store the effective release day at preparation and the original normalized release policy needed to compare retries. Use the original business date/stay boundaries for equivalent comparison. Retain the minimal non-sensitive original cancellation normalization context for terminal prepare replays (see below). At execution, evaluate the approved effective date under current rules and reject for renewed review if an implicit date now changes the outcome. Preserve accepted cancellation replay of historical records with the original version. A freshly reviewed change requires a new UUID.

**Cancellation replay context.** Add nullable `CancellationBasis` `binary(12)` holding three fixed-width encoded DateOnly day numbers for original check-in, check-out and preparation business date. Required for cancellation, null otherwise. Fingerprint the release flag and effective date computed against that basis. Keep the requested release date in PreparedIntent for execution drift checks. Normalize with the existing boundaries. For disabled release, ignore release date. Domain behavior still uses the actual execution business clock for recorded timestamps.

PreparedIntent temporarily holds the listed typed fields so the Manager can inspect and resume exactly after reload. Amounts, dates, parties and links identify the movement. Reference, notes and reasons are needed to preserve the confirmed request and domain audit semantics. Warnings, cancellation version, release details and intent preserve informed confirmation. No existing entry can substitute before execution. Use scoped SQL access, deployment-standard database and backup protections, no body logging, and the existing evidence authorization by ID. Clear the payload in the terminal transaction. Successful receipts use authorized domain projections, without stored response bodies. No credentials, file bytes or paths. Reversal reason remains subject to existing audit policy and is excluded from operational logs.

## Proposed API

Base route `/api/v1/organizations/{organizationId}/reservations/{reservationId}/financial-operations`. Every response, including errors, uses `Cache-Control: no-store`. The kind discriminator selects a dedicated validated DTO with exactly the fields above, using existing wire names and enum conventions. No body tenant or actor.

| Method and suffix | Request | Success |
| --- | --- | --- |
| POST base | `{clientRequestId, observedContext, kind, intent}`. Cancellation intent includes version and releaseDate | 201 and Location on new preparation, 200 on equivalent repeat, including terminal state |
| POST /{operationId}/execute | Empty body. Explicit deliberate confirmation in client | 200 with durable receipt. Repeat returns same result IDs, no duplicate entry/audit |
| GET /{operationId} | Optional `includeIntent=true` for initiator | 200 with status and authorized details |
| GET base | Optional `limit` default 20, max 50, and opaque `before` cursor | 200 with `{active, recent, nextCursor, observedContext}`. Active always included. Recent terminal records in descending completion/ID order, proposed 90-day default discovery window |
| POST /{operationId}/abandon | Empty body. Explicit authorized confirmation | 200 for transition or repeated abandonment. 409 for succeeded or rejected |

Status/receipt fields are `{operationId, kind, state, createdAt, completedAt, resultCode, result}`. Result is null unless succeeded, with typed `paymentId`, `refundId`, `cancellationId` or `originalPaymentId` as applicable. Correction includes both original and replacement payment ID. Reversal returns original payment ID and `payment_reversed`. Other success codes are `payment_recorded`, `refund_recorded`, `reservation_cancelled`, `payment_corrected`. Discovery uses a redacted projection. Prepared intent is returned only to the initiator. Terminal status stays queryable by ID independently of the discovery window.

The opaque observedContext binds scope, reservation rowversion and latest operation rowversion by CreationOrder, including terminal rows outside the discovery window. Obtain these together using a short transaction with the reservation-financial lock, then compare under the same lock at prepare. The token is an equality precondition and grants no authority. Bind the terminal cursor to reservation scope and the first page's terminal upper bound so a later page cannot skip active checks or introduce recent writes halfway through review. An existing UUID is resolved first. An active incompatible operation returns 409 `financial_operation_pending`. A stale context returns 409 `financial_context_stale`. To prepare B after A, refresh/review A and authoritative balances, then explicitly confirm B using the fresh context. One absent active entry is an observation, not permission to skip the atomic prepare check. A delayed initial request still competes using its original context.

Errors use typed ProblemDetails. 400 `financial_operation_invalid` for malformed kind, intent, context or identity, plus existing validation codes where applicable. 401 unauthenticated/revoked, 403 role/scope denial, 404 hidden reservation/operation mismatch. 409 `idempotency_conflict`, `financial_operation_pending`, `financial_context_stale`, `financial_operation_terminal`, or existing domain codes such as `availability_stale`, `financial_period_closed`, `financial_entitlement_unknown` and `payment_linked_to_refund`. Definitive rejection replays its original allowlisted 400/404/409 semantics by a version-stable code mapping. 503 existing lock/busy codes or `financial_commit_unknown`. Authorization/transport failures leave the row unchanged. Conflict responses do not disclose another user's intent.

## Transactions, concurrency and recovery

Resolve authorized scope and pre-read property, then acquire locks inside the transaction. Preserve existing ordering where applicable: sorted availability locks, property configuration lock where already needed, then reservation-financial lock. Cancellation needs availability then financial. Cash operations, prepare and abandon need only financial. A financial-only holder never acquires either higher lock. Reload/recheck reservation, property scope, operation state and preconditions under lock before effects. Evidence uses configuration then financial and, for attachment to a reservation with an active operation, checks the same guard before linking. Clean up staged upload on a proven rollback; resolve commit uncertainty before deleting a potentially referenced file.

Guard all five financial writers, reservation update/reprice/property move, confirm, expire, extend, and lifecycle check-in, checkout, early checkout, no-show and release (status, version, availability or eligibility). Add financial lock to lifecycle actions missing it, after availability. New reservation/historical create has a new identity and no prior slot. Read-only preview and views remain allowed. Calendar blocks retain property serialization and existing overlap validation. Commission configuration respects current locks and captured rates. Existing closure checks remain authoritative at execute; any future closure writer must coordinate with relevant property and cash/stay protection before release.

Refactor payment/refund/correction/reversal into reusable transaction-participating work beneath existing wrappers. Cancellation must expose a callback/core inside AvailabilityTransactions so the result and cancellation audit join the same DbContext transaction. Its current post-commit read cannot be the registration point. Preserve correction's intermediate SaveChanges within the enclosing transaction and keep both linked changes, recomputed status, audit and result on one commit. Existing write audits include operation ID and actual executor. Add prepare/abandon/rejection audit events with safe fields. Retries generate no additional financial audit. For deterministic rejection after intermediate SQL writes, use a verified rollback to a savepoint and clear/reload tracking before storing rejection under the same lock. If savepoint support or rollback cannot be proven, roll back the whole transaction, retain Prepared, and re-evaluate under lock. Prefer all definitive business validation before mutation.

Use a fresh tracking scope per whole transaction attempt and explicitly verify state through a fresh connection on uncertain commit before any retry makes changes. Read under the same lock to avoid inferring rollback from a stale snapshot. If SQL is unavailable or the lock times out, return recoverable 503 and keep the identity. Retry only the same operation, acquire locks again, then branch on persisted state first. Return saved outcome or rejection after commit. A concurrent abandon that wins fences waiting executes. A winning execute yields Succeeded to a waiting replay and a conflict to abandon. Lock timeouts, deadlocks, pre-commit termination and transient execution-strategy retry do not write rejection. Post-commit termination leaves the receipt. Point status may read the latest committed projection without acquiring an application lock. The locked transaction alone can certify and change the outcome.

```mermaid
sequenceDiagram
    participant M as Manager
    participant API
    participant SQL
    M->>API: Prepare confirmed intent
    API->>SQL: Lock, register Prepared, commit
    API-->>M: Operation ID and Prepared
    M->>API: Explicit Execute by ID
    API->>SQL: Lock, authorize, apply movement and audit, store Succeeded
    SQL-->>API: Commit once
    API-->>M: Durable receipt
```

```mermaid
sequenceDiagram
    participant M as Manager
    participant API
    participant SQL
    M->>API: Execute Prepared ID
    API->>SQL: Lock and attempt financial changes
    SQL-->>API: Pre-commit failure, rollback
    API-->>M: Retryable failure
    M->>API: Discover or explicitly retry same ID
    API->>SQL: Verify Prepared under lock before any retry writes
```

```mermaid
sequenceDiagram
    participant M as Manager
    participant API
    participant SQL
    API->>SQL: Commit Prepared or commit mutation with Succeeded
    API--xM: Response lost
    M->>API: In a new session, discover by reservation
    API->>SQL: Read committed scoped operations
    API-->>M: Prepared with explicit recovery actions, or successful receipt
```

## Compatibility and authorization

Under D02, keep legacy request/response contracts during a bounded transition. Under the same reservation financial lock, first recognize an authorized proven legacy replay (matching payment/refund key, historical cancellation equivalence), return the existing 201/200 projection with no effects. Any legacy new mutation must check the reservation-wide active guard, including correction/reversal. These single-request clients retain their existing response-loss limitation when no durable operation exists. At coordinated cutover, keep replay paths and reads, require preparation for fresh financial writes, and return 409 `financial_preparation_required` with migration guidance. If legacy routes accept an optional operation identifier, they must validate the scoped kind/target and exact fingerprint before calling the same executor, with the established success status for each endpoint. New protocol requests use only the registry identity and do not create synthetic movement keys. Rollout timing remains for later checkpoint approval. Complete durable coverage for fresh writes depends on cutover.

Revalidate current authenticated session, active user, active organization/membership and reservation/property authorization at each action. An authorized Manager in another tenant cannot discover an operation by guessing IDs. Same-organization Managers may see a redacted blocker, kind, time and terminal references accessible by existing financial scopes. Owners keep scoped financial read access and receive no registry details or mutation controls. Unrelated Owners see no resource. An explicitly scoped Super Admin retains existing read policy. Registry participation requires actual authorized Manager membership per current booking rule. Disabled accounts and expired or revoked sessions fail before disclosure. Reauthenticated initiators recover with the same user ID. D03 permits a different authorized Manager to detect a blocker and explicitly abandon after the server proves safety under lock. Return 403 `financial_operation_execute_forbidden` for execution of another user's Prepared row. Keep other users' notes and references out of discovery. Record actual resolver separately from initiator. Avoid any administrator force-unlock.

## Angular and retention

Make discovery authoritative across payment/refund panels, shared cancellation workflow, lifecycle/calendar mutation entry points and reservation edit. Refresh before enabling affected actions after auth restoration, route entry, focus/reconnect and user or reservation changes. Cancel or discard stale responses on context change, and clear client caches on sign-out or session expiry. Detect Prepared after loss of the preparation response, including in a different tab, browser, device or API instance. Keep only optional runtime memory state. No financial bodies, evidence or tokens in browser persistence or private PWA caches. Fail closed for affected writes when discovery is unavailable while offering authorized read-only views. Never execute on reload.

Show kind, scoped identifier, time, state, allowed actions and approved intent review to eligible Managers. Show terminal receipt and refresh balance/history/lifecycle/calendar without using refreshed values as proof of outcome. Provide explicit Resume, Abandon, Refresh status and Start new after review. Upload evidence after movement success as a separate, resumable action. Localize status/action/error copy in FR/EN/AR using existing tokens, logical RTL layout, responsive and dark modes, keyboard focus and accessible status announcements.

Keep unresolved operations regardless of age. Keep terminal identity, fingerprint/version, scope, minimal state and typed result as long-lived replay records. 90-day discovery is a presentation window. No deletion or identity reuse in this checkpoint. If retention limits require archival, preserve a transactionally consulted tombstone with the same uniqueness and outcome contract, subject to a separate design. Financial audit retention remains independently governed. Deletion from live payload does not immediately remove SQL transaction log or backup copies. Approve retention and database/backup access policy before rollout. Support investigates with scoped IDs, roles, audit correlation and SQL state. Resolve through normal execute or proven-safe abandon; reconcile prolonged incidents with audit inspection. No automated expiry or cleanup.

## Guarantee boundary

At most one committed financial mutation per durable identity, safe replay of that result and durable reservation-scoped discovery. The lock and active slot prevent incompatible operations, and context freshness prevents a stale tab from starting another intent after a fast completion. Authorized Managers can explicitly start another operation after review. An unrelated new intent can still duplicate an external transaction manually. Show recent receipts, references where authorized, and authoritative balances before confirmation. HostGrid records internal financial movements. Bank/platform transaction deduplication, actual transfers, external reconciliation, refund reversal/reassignment and revenue-affecting refunds remain outside this checkpoint.


## R.2 implementation notes

The owner accepted R.1 by exception and authorized the internal R.2 implementation. The observation uses scope and versions for the reservation, latest registry row, and payment/refund ledgers. The ledger versions account for legacy movements that can change cash without changing the reservation rowversion. Public encoding and discovery remain R.3. The compatibility guard is active on applicable writers, and fresh legacy writes are available when there is no prepared operation. [R.2 integration](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md)

## R.3 implementation notes

The owner subsequently approved the Recovery & Reconciliation API. The approved Proposed API table is now implemented by the public controller, explicit DTOs and validator, and service additions over the unchanged R.2 internal protocol; no financial execution logic was duplicated into controllers. Public responses use no-store and the typed redaction contract (intent only for the initiating Manager while Prepared, with explicit `includeIntent`). No migration, schema or financial rule change resulted. Build, static verification, repository hygiene and migration evidence are recorded in [R.3 recovery API](PHASE_06_5_6_R3_RECOVERY_API.md). Runtime verification and the R.4 Angular client remain pending owner approval before proceeding.

## R.4 implementation notes

The owner then authorized the Angular durable recovery client. All five mutations now prepare and execute through the approved R.3 routes using typed intents and the exact observed context; controllers are unchanged and no backend cutover was activated. Discovery gates writes, the coordinator separates durable from local states, and recovery is contextual to the reservation. Build and static contract review passed; runtime acceptance and test-fixture migration remain pending. See [R.4 durable recovery](PHASE_06_5_6_R4_ANGULAR_DURABLE_RECOVERY.md).

## R.4.1 implementation note

The owner then approved the mandatory preparation cutover. Fresh legacy mutations are rejected with HTTP 409 `financial_preparation_required` in the shared mutation-service wrappers, after authorized historical replay resolution and before the locked cores used by internal durable execution. The compatibility window for fresh unprepared writes is closed; authorized equivalent replays, reads, evidence and lifecycle writers are unchanged. Build and static verification passed; runtime behavior remains unverified. See [R.4.1 cutover](PHASE_06_5_6_R4_1_MANDATORY_PREPARATION_CUTOVER.md).

R.6 confirmed D01–D06 with no architectural deviation, all five operation kinds, four durable states and the mandatory cutover. Runtime acceptance and production readiness remain outstanding. See [R.6 final acceptance](PHASE_06_5_6_R6_FINAL_ACCEPTANCE.md).
