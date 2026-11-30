# 6.5.6-R.1 · Durable registry persistence

The project owner approved D01–D06 and authorized this checkpoint for persistence only. The [approved design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md) records each decision. The full-browser-reload limitation remains open. The original financial compliance record remains 26 verified decisions and 4 approved Phase 7 deferrals. [Business rules compliance](PHASE_06_5_BUSINESS_RULES_COMPLIANCE.md)

## Baseline

Branch `main`, HEAD `1d97e86d0df05c21d341dd4ed7747f96d02cacfc`, direct parent `474cac38fa819dd7fbd2c71fc7ba4693933e4022`. Initial worktree contained the six R.0 documentation changes. Compared the full 127-file Git delta with the expected Phase 6.5 implementation. It contained 30 backend files, 33 Angular files, 10 test files, 53 documentation files including screenshots and the root financial rules. No unrelated change surfaced in that delta. The R.0 work was preserved and updated in place.

## Implemented schema

`finance.FinancialOperation` has one row per durable identity. `FinancialOperation` implements `ITenantEntity`, using the existing EF organization query filter and write validation. Assembly-scanned EF configuration keeps it in the existing scoped DbContext.

| SQL type | Required columns | Nullable columns |
| --- | --- | --- |
| uniqueidentifier | Id, OrganizationId, ReservationId, ClientRequestId, InitiatedBy | ResolvedBy, OriginalPaymentId, ResultPaymentId, ResultRefundId, ResultCancellationId |
| bigint IDENTITY(1,1) | CreationOrder | |
| tinyint | Kind, State | |
| binary(32) | Fingerprint | |
| smallint | FingerprintVersion | |
| nvarchar(max) | | PreparedIntent. The check caps it at 16,384 bytes |
| binary(12) | | CancellationBasis. Required for cancellation only |
| datetime2(7) | CreatedAt | CompletedAt |
| varchar(80) | | ResultCode |
| rowversion | RowVersion | |

- `Id` is the app-assigned PK. `UX_FinancialOperation_ClientIdentity` is unique on (OrganizationId, ReservationId, ClientRequestId) across all users, kinds and states. A terminal row retains its identity and fingerprint.
- `UX_FinancialOperation_PreparedReservation` is filtered unique on (OrganizationId, ReservationId) with SQL predicate `[State] = 1`. Completed discovery uses (OrganizationId, ReservationId, CompletedAt DESC, Id DESC) with `[CompletedAt] IS NOT NULL`. Latest creation lookup uses (OrganizationId, ReservationId, CreationOrder DESC). Six supporting FK indexes cover the two actors and four result references. The PK and scoped client identity cover direct lookup.
- All seven FKs use SQL `NO ACTION`. Reservation uses (OrganizationId, ReservationId) → (OrganizationId, Id). The four result FKs use (OrganizationId, typed ID, ReservationId) → (OrganizationId, Id, ReservationId). Original and replacement have independent payment FKs. Payment reuses its existing alternate key. Refund and cancellation gain one alternate key each on (OrganizationId, Id, ReservationId). No separate PropertyId or generic result ID. Actor FKs reference global Identity users by Id. Account deactivation keeps actors intact. Membership authorization remains a runtime check.

```mermaid
erDiagram
    RESERVATION ||--o{ FINANCIAL_OPERATION : tenant_reservation
    APPLICATION_USER ||--o{ FINANCIAL_OPERATION : initiator
    APPLICATION_USER o|--o{ FINANCIAL_OPERATION : resolver
    RESERVATION_PAYMENT o|--o{ FINANCIAL_OPERATION : original_payment
    RESERVATION_PAYMENT o|--o{ FINANCIAL_OPERATION : result_payment
    RESERVATION_REFUND o|--o{ FINANCIAL_OPERATION : result_refund
    RESERVATION_CANCELLATION o|--o{ FINANCIAL_OPERATION : result_cancellation
```

## State and data boundaries

Kind values are 1 RecordPayment, 2 RecordRefund, 3 CancelReservation, 4 CorrectPayment, 5 ReversePayment. The five SQL checks are `CK_FinancialOperation_Identity` (nonzero IDs and positive fingerprint version), `CK_FinancialOperation_KindState` (enum ranges), `CK_FinancialOperation_CancellationBasis` (kind-dependent presence), `CK_FinancialOperation_StateShape` (bounded JSON, timestamps, resolver and code), and `CK_FinancialOperation_ResultShape` (typed references and result codes).

| State | Invariant |
| --- | --- |
| 1 Prepared | Typed intent present. Completion, resolver, code and result references absent. Occupies the reservation slot |
| 2 Succeeded | Intent cleared, completion and initiating actor as resolver. Required movement ID and fixed success code. Correction has distinct original and replacement IDs. Reversal retains the original payment ID |
| 3 DefinitivelyRejected | Intent cleared, completion and initiating actor as resolver. Stable rejection code, no movement references |
| 4 AbandonedBeforeExecution | Intent cleared, completion and actual resolver retained. Fixed abandon code, no movement references |

The entity creates Prepared and only supports transitions from Prepared to a terminal state. The transition clears the typed payload and keeps the fingerprint, identity and attribution. EF maps the rowversion as a generated concurrency token. SQL checks constrain row shape. Historical transition immutability is enforced by the supported entity methods, with no database trigger. Direct privileged SQL is outside those methods. The abandonment transition is a persistence primitive. R.2 must prove under the reservation lock that no prior mutation committed and no execution can subsequently commit. R.2 must also verify actual correction linkage, authorization and rejection allowlisting inside the authoritative transaction.

Prepared intent is versioned JSON in a bounded `v1` envelope, serialized from five fixed types. Payment and refund preserve financial amount, cash date, method, party, text, relevant intent or linked-payment IDs and optional evidence reference. Cancellation retains the precondition, reasons, nullable fees, release choice and normalized-warning input. The cancellation basis is three big-endian DateOnly day numbers for original check-in, check-out and business date. Correction keeps the original payment ID, explicit replacement fields and reason. Reversal keeps the target ID and reason. The codec rejects unsupported representations, duplicate or unknown properties and wrong types. It preserves exact decimal and optional value semantics, including null vs zero and Unicode. It has no fields for evidence content, storage paths, credentials, HTTP bodies or response copies. Fingerprint bytes and version are supplied at creation. Canonicalization, duplicate-request comparison and key recovery remain R.2.

The shared EF context controls commits. R.1 adds no independent writer, auto-expiry, or deletion mechanism. A terminal record retains only the approved result references, cancellation basis when needed, code and operation metadata. Dropping a populated registry would erase replay protection. The generated Down was designed for an empty disposable database before traffic. Once durable identities exist, application rollback must preserve the registry and guarded writes or suspend affected writes.

## Migration inventory

Generated `20261130133547_DurableFinancialOperationRegistry` with EF 10.0.15. Up creates the registry and supporting alternate keys. There is no history backfill or update of existing rows. The prior 13 files are retained verbatim.

1. `20261125223356_InitialHostGrid`
2. `20261125225143_AuthenticationSecurity`
3. `20261125234521_PropertyPortfolio`
4. `20261126165727_ManagementContractArchive`
5. `20261126200005_PropertyInventoryNotes`
6. `20261127133709_BookingAvailabilityFoundation`
7. `20261127142833_GuestReservationManagement`
8. `20261127161858_CalendarBlockLifecycle`
9. `20261127175516_ReservationLifecycleHistory`
10. `20261127225126_ReservationFinancialManagement`
11. `20261128023816_ReservationCancellationReleaseConstraint`
12. `20261128122046_FinancialIdempotencyKey`
13. `20261128131537_FinancialIdempotencyIndex`
14. `20261130133547_DurableFinancialOperationRegistry`

## Test inventory

| Test | Expected evidence |
| --- | --- |
| `FinancialOperationTypedIntentsAndReceiptsRoundTrip` | All five kinds, exact decimal, Unicode, nullable fields, fingerprint and typed terminal result |
| `FinancialOperationTerminalTransitionsReleaseSlotAndRejectStaleWrites` | Rejection and abandonment attribution, retained identities and EF optimistic concurrency |
| `FinancialOperationSqlEnforcesIdentityAndStateShapes` | Invalid enums, identities, payloads and result shape rejected |
| `FinancialOperationActiveSlotIsReservationWideAndTenantFiltered` | Manager/kind/key independence of active slot, separate reservations and organizations, EF query filter |
| `FinancialOperationConcurrentInsertsCommitExactlyOnePreparedRow` | Independent EF contexts and connections, named index rejects loser |
| `FinancialOperationSqlRejectsForeignResultsAndPrincipalDeletion` | Cross-organization and wrong-reservation refs, protected principal deletion |
| `FinancialOperationParticipatesInCallerTransaction` | Registry and related synthetic domain edit roll back or commit together |
| `FinancialOperationIntentCodecRejectsWrongKindsAndUnsupportedPayloads` | Application codec rejects malformed and extra fields |
| `FinancialOperationIntentCodecEnforcesExactPayloadLimit` | Application codec accepts boundary and rejects overflow |
| `FinancialOperationMigrationUpgradesThirteenthMigrationAndReapplies` | Legacy snapshot, empty registry, Down and reapplication |

The existing `FinancialMigrationsFreshReplay` and `FinancialMigrationsLegacyUpgrade` retain their prior assertions and now expect 14 migrations. Fresh replay also checks the registry catalog metadata. Test fixtures use the existing disposable SQL Server harness and synthetic records.

## Verification results and gate

Environment was .NET SDK 11.0.100 targeting net10.0, EF CLI 10.0.15, and LocalDB SQL Server 2025 RTM-CU3 Express 17.0.4025.3. All native migration and SQL verification ran in two generated `HostGrid_R1_Verify_<GUID>` catalogs, cleaned up after use. The development catalog was excluded from the connection targets.

| Classification | Actual evidence |
| --- | --- |
| VERIFIED_SQL | EF replayed all 14 migrations against an empty LocalDB catalog. SQL metadata confirmed the empty registry, five trusted checks, seven trusted noncascading FKs, and the reservation-wide unique filter `[State] = 1`. Final native run took 7.64 s for fresh replay and schema inspection |
| VERIFIED_SQL | Reused the existing legacy financial fixtures, upgraded to migration 13, seeded synthetic payment/refund keys and an audit record, and applied the generated R.1 Up SQL. The full ordered row digest for reservation, payment, refund, cancellation, nights and audit matched before Up, after Up, after empty Down to migration 13, and after reapplication. Final legacy segment took 16.30 s |
| VERIFIED_SQL | Direct SQL rejected null intent, invalid kind, successful fields in Prepared, identity reuse, crossed reservation/tenant references and mismatched correction references. Different reservation and tenant scopes held independent slots. Each terminal state released the slot and preserved a receipt row. A stale rowversion matched zero rows. An insert in a rolled-back transaction left no registry row |
| VERIFIED_SQL | Two independent SQL connections raced within the same reservation. The observer confirmed the second connection waiting on the first. After the first committed, the second returned 2601 naming `UX_FinancialOperation_PreparedReservation`. A fresh query found exactly one Prepared row |
| VERIFIED_APPLICATION | EF CLI `migrations has-pending-model-changes` found no differences. EF generated the migration and the Up/Down SQL inspected for these checks |
| IMPLEMENTED_NOT_VERIFIED | xUnit behavior for typed codec round trips and validation, entity transitions, EF rowversion exception, EF query filters, caller-transaction participation with domain edits and full application regressions. Source and tests build. Managed Application Control blocked the test assembly before discovery |
| DEFERRED_TO_R2 | Canonical fingerprints and comparison, runtime guard/locks, authoritative abandonment proof, atomic integration with financial services and legacy write handling |
| DEFERRED_TO_R3 | Public prepare, execution, recovery and abandonment contracts and authorization tests |
| DEFERRED_TO_R4 | Angular durable rehydration |
| DEFERRED_TO_R5 | Live network, cross-device and failure acceptance |

`dotnet restore HostGrid.slnx --locked-mode` passed, with NU1900 feed-access warnings for both projects. Final `dotnet build HostGrid.slnx --no-restore` passed in 3.52 s with zero errors and three warnings, the two NU1900 warnings and the existing xUnit2013 warning in ReservationFinancialTests. The standalone network-authorized `dotnet list HostGrid.slnx package --vulnerable --include-transitive --no-restore` passed and reported no known vulnerabilities for either project on the listed sources.

The targeted `dotnet test HostGrid.slnx --no-build --filter 'FullyQualifiedName~FinancialOperation|FullyQualifiedName~MigrationReplayTests'` and unfiltered `dotnet test HostGrid.slnx --no-build` both exited 1 before test discovery. Final attempt durations were 7.42 s and 6.44 s respectively. Windows Application Control denied loading `HostGrid.Persistence.Tests.dll` with `0x800711C7` even on an authorized execution outside the sandbox. No test cases were discovered or executed, so there are zero case-level passes, failures and skips. Both commands failed at the runner level. Native SQL evidence above is reported separately. The historical 171/171 backend, 132/132 Angular including 97 financial, 13/13 Edge and 430.25 kB initial bundle results remain historical. Angular and Edge were outside this persistence-only run.

`git diff --check`, `git diff --cached --check` and trailing-whitespace validation of untracked files passed. Git emitted line-ending conversion notices on several modified files. Checked 230 local link targets across eight documentation files. The source comparison found no changes to financial services, controllers, Angular or the business-rule compliance matrix.

**DECISION_REQUIRED** · R.2 readiness is on hold. Run the targeted and unfiltered xUnit suites on an approved host where Application Control permits the assembly, record the actual results and then seek explicit project-owner authorization. Runtime integration and 6.5.7 remain pending.

## Acceptance recovery · 2026-11-30

**ENVIRONMENT_BLOCKED** · A fresh locked restore and rebuild on the same Windows host reproduced the original failure. The diagnostic command was `dotnet test HostGrid.slnx --no-build --filter 'FullyQualifiedName~FinancialOperation' --logger 'console;verbosity=normal'`. It exited 1 after 11.88 s. Windows rejected `tests/HostGrid.Persistence.Tests/bin/Debug/net10.0/HostGrid.Persistence.Tests.dll` with `System.IO.FileLoadException`, “An Application Control policy has blocked this file” and HRESULT `0x800711C7`. xUnit subsequently reported that its subprocess did not return valid JSON. This is a downstream discovery symptom. The build produced the expected .NET 10 assembly. SDK 11.0.100, .NET runtime 10.0.15, Microsoft.NET.Test.Sdk 18.0.1, xUnit v3 3.2.2 and VSTest adapter 3.1.5 were present.

The Windows Code Integrity Operational log recorded events 3077 and 3033 at the attempt, naming the DLL and the enterprise signing-level check. Event 3077 named `VerifiedAndReputableDesktop` and recorded status `0xC0E90002`. Authenticode reported `NotSigned`. The read-only Verified and Reputable policy state was 1. No matching recent AppLocker executable/DLL event was found. The enforcing control is Windows Code Integrity. The evidence identifies the host policy but does not establish who configured it. An approved alternate test environment was unavailable. No policy settings changed.

| Command | Exit | Elapsed | Discovered / executed / passed / failed / skipped |
| --- | --- | --- | --- |
| Original targeted R.1 plus migration replay | 1 | 7.42 s | 0 / 0 / 0 / 0 / 0 |
| Original complete backend attempt | 1 | 6.44 s | 0 / 0 / 0 / 0 / 0 |
| Recovery targeted R.1 only | 1 | 11.88 s | 0 / 0 / 0 / 0 / 0 |

The roughly 181-test full inventory remains an estimate. The full backend suite was not repeated during recovery because the targeted assembly failed before discovery. The ten registry methods are listed in [test inventory](#test-inventory). Native SQL evidence remains supplementary.

### Build warnings

`dotnet restore HostGrid.slnx --locked-mode` and `dotnet build HostGrid.slnx --no-restore -t:Rebuild` passed. The rebuild took 49.27 s. After the test-only assertion update, the final `dotnet build HostGrid.slnx --no-restore` passed in 9.82 s. Both builds had zero errors and the same three warnings.

| Warning | Cause and history | Impact and resolution |
| --- | --- | --- |
| NU1900 · backend/HostGrid.Api.csproj | Restore could not fetch vulnerability data from the NuGet service index through the restricted connection. Environment-dependent and unrelated to the registry patch. Pre-R.1 occurrence was not established | Compile and registry correctness unaffected. Run auditing with approved NuGet connectivity |
| NU1900 · tests/HostGrid.Persistence.Tests/HostGrid.Persistence.Tests.csproj | Same NuGet service-index access problem on the test project. Pre-R.1 occurrence was not established | Test compilation unaffected. Use the successful standalone audit for current vulnerability evidence |
| xUnit2013 · tests/HostGrid.Persistence.Tests/ReservationFinancialTests.cs:88 | The analyzer recommends `Assert.Single` for a collection count of one, already present at HEAD before R.1 | No registry impact. Replace the equivalent assertion in a separately scoped historical test cleanup |

**VERIFIED_APPLICATION** · The standalone authorized `dotnet list HostGrid.slnx package --vulnerable --include-transitive --no-restore` reported no known vulnerable packages for either project. EF CLI 10.0.15 reported no pending model changes and listed 14 migrations. Git confirmed that the 13 prior migrations and their designers were unchanged.

`git diff --check` and `git diff --cached --check` passed. Verified 177 relative link targets across the five updated documents, including the new recovery anchors.

### Persistence coverage review

| Area | Evidence and status |
| --- | --- |
| Four valid states, invalid shapes, terminal intent removal and identity retention | **VERIFIED_SQL** for the native checks recorded above. The EF assertions for malformed shapes, terminal attribution and state transition restrictions are **IMPLEMENTED_NOT_VERIFIED** |
| Five kinds and typed intent validation | **IMPLEMENTED_NOT_VERIFIED** · round trips, typed payload mismatches, extra properties, unsupported representation and size boundaries |
| Durable identity, reservation slot and concurrent inserts | **VERIFIED_SQL** · native uniqueness checks and independent SQL sessions. The EF concurrency fixture remains **IMPLEMENTED_NOT_VERIFIED** |
| Tenant-qualified and same-reservation references, no cascade | **VERIFIED_SQL** for trusted composite foreign keys, noncascading catalog metadata and the native cross-scope cases. The existing xUnit test now checks same-tenant wrong-reservation refunds and cancellations explicitly, in addition to payment and correction. These cases and EF tenant query isolation are **IMPLEMENTED_NOT_VERIFIED** |
| Correction and reversal result identities | **IMPLEMENTED_NOT_VERIFIED** · typed correction original/replacement and reversal original payment round trips |
| RowVersion and rollback | **VERIFIED_SQL** for token advancement, stale predicate and rollback of a registry insert. The EF concurrency exception and joint commit/rollback with a domain edit remain **IMPLEMENTED_NOT_VERIFIED** |
| Historical migration compatibility | **VERIFIED_SQL** · fresh, legacy, empty Down and reapplication evidence remains applicable because the schema and persistence code are unchanged |
| Transactional guard and preparation/execution integration | **DEFERRED_TO_R2** · separate from R.1 persistence acceptance |

The assertion review found a coverage gap for same-tenant wrong-reservation refund and cancellation results. Both cases were added to the existing FK test without adding test methods or altering production code. Remaining acceptance evidence requires an approved host with real disposable SQL Server catalogs. **DECISION_REQUIRED** · R.1 acceptance remains pending and R.2 remains on hold.

## Files

- Added [registry entity and state methods](../backend/Entities/Finance/FinancialOperation.cs), [typed intent codec](../backend/Entities/Finance/FinancialOperationIntent.cs), [EF configuration](../backend/Data/Configurations/FinancialOperationConfiguration.cs), [migration](../backend/Data/Migrations/20261130133547_DurableFinancialOperationRegistry.cs) and [migration designer](../backend/Data/Migrations/20261130133547_DurableFinancialOperationRegistry.Designer.cs). Updated the [model snapshot](../backend/Data/Migrations/HostGridDbContextModelSnapshot.cs).
- Added [SQL integration](../tests/HostGrid.Persistence.Tests/FinancialOperationPersistenceTests.cs), [codec](../tests/HostGrid.Persistence.Tests/FinancialOperationIntentTests.cs) and [migration](../tests/HostGrid.Persistence.Tests/FinancialOperationMigrationTests.cs) tests. Updated the [existing migration suite](../tests/HostGrid.Persistence.Tests/MigrationReplayTests.cs).
- Updated the [database design](../DATABASE_DESIGN.md), [R.0 design](PHASE_06_5_6_R_DURABLE_RECONCILIATION_DESIGN.md), [audit](PHASE_06_5_6_R_TECHNICAL_AUDIT.md), [acceptance plan](PHASE_06_5_6_R_ACCEPTANCE_PLAN.md), [checkpoint plan](PHASE_06_CHECKPOINTS.md), [recovery](PHASE_06_RECOVERY.md) and [progress](PROGRESS.md).


## Final acceptance evidence review · 2026-11-30

The owner reported running backend tests in an approved development environment. The handoff contained no console output or TRX reports, and none were found in the shared workspace or current attachment set. Targeted and unfiltered results, failures and skips, and the approved build's correspondence to the current worktree remain unverified. The historical Windows Code Integrity incident and native SQL Server evidence above remain on record.

HEAD is still `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` on `main`. A source comparison found no removal of historical tests. The recorded 171-test baseline remains historical. All ten registry methods and both same-tenant wrong-reservation refund and cancellation assertions are present in source. This establishes inventory, while execution requires runner evidence. The migration inventory remains 14 through `20261130133547_DurableFinancialOperationRegistry`, and the local EF check reported no pending model changes.

**DECISION_REQUIRED** · Provide the targeted and unfiltered test outputs or TRX results, including the individual test names and outcomes, and build provenance tied to the current R.1 worktree. HEAD alone cannot identify the tested revision because R.1 changes are uncommitted. R.1 acceptance remains pending. R.2 has not started and requires explicit owner approval.


### Owner decision for R.2

The owner accepted R.1 by explicit exception based on successful compilation and native SQL Server verification. Automated xUnit execution remains unverified. Windows Code Integrity blocked the unsigned test assembly before discovery. The historical 171 passes remain historical. This decision supersedes the earlier pending acceptance entry and authorized R.2. [R.2 integration](PHASE_06_5_6_R2_ATOMIC_FINANCIAL_INTEGRATION.md)
