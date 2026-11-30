# 6.5.7 · Financial functional acceptance

## Environment and baseline

Repository verified on `main` at `1d97e86d0df05c21d341dd4ed7747f96d02cacfc` with 14 migrations and R.0–R.6 work preserved and uncommitted. No application source was changed in 6.5.7; all harness files are confined to `.local-tools`.

Runtime used the actual `HostGrid.Api.dll` on `http://localhost:5025`, a freshly created disposable LocalDB catalog (`HostGrid_Checkpoint657_Acceptance_*`), Mailpit for invitations, synthetic organizations/users/property/guest/reservations, existing authentication with MFA, and default rate limiting. HostGridDb was not touched. Supported Node 24.15.0 ran the focused harnesses. No production failure-injection endpoints were added.

## Executed scenarios and results

| Scenario | Observed result | Classification |
| --- | --- | --- |
| Reference fixture | gross 5,000 MAD, captured snapshot 20%, original commission 900 MAD | VERIFIED_RUNTIME |
| Fresh legacy payment/refund/cancellation/correction/reversal | all five returned HTTP 409 `financial_preparation_required` | VERIFIED_RUNTIME |
| Lost preparation response (payment) | request committed; client discarded response body; discovery returned the `Prepared` operation | VERIFIED_RUNTIME (API-level response discard, not browser interception) |
| Execute exact prepared identity | `Succeeded`, typed `paymentId`; equivalent replay returned the same ID with one effective payment | VERIFIED_RUNTIME |
| Cancellation | net revenue 900, commission 180, owner share 720, payable 2,000 MAD | VERIFIED_RUNTIME |
| Lost execution response (refund A) | request committed; client discarded response; status returned `Succeeded` with `refundId`; payable 1,200, net cash 2,200, exactly one refund | VERIFIED_RUNTIME (API-level) |
| Historical cancellation replay | legacy replay returned HTTP 200 with the same cancellation ID | VERIFIED_RUNTIME |
| Refund B 1,200 MAD | payable zero, net cash 1,000, commission 180, status PartiallyRefunded | VERIFIED_RUNTIME |
| Additional 1 MAD refund | durable result `DefinitivelyRejected`; refund count and totals unchanged | VERIFIED_RUNTIME |
| Correction | one identity returned original and different replacement IDs; replay returned the same IDs | VERIFIED_RUNTIME |
| Reversal | one identity returned the original replacement ID; no refund created; replay returned the same ID | VERIFIED_RUNTIME |
| Second Manager | discovery/status redacted, execute denied `403 financial_operation_execute_forbidden`, abandonment succeeded, initiator execution then `409 financial_operation_terminal` | VERIFIED_RUNTIME |
| Owner access | financial summary read 200, durable prepare 403 | VERIFIED_RUNTIME |
| Evidence | PDF upload 201 and authorized download 200 on a non-reversed payment; upload to a reversed payment rejected `409 payment_already_reversed` | VERIFIED_RUNTIME |

The two critical lost-response scenarios were reproduced at the API client boundary: the request reached the backend and committed, and the response body was withheld from the client before recovery. A real browser proxy/Playwright interception was not used; that browser-level variant remains `RUNTIME_NOT_VERIFIED`.

## Confirmed defects

No product defect was confirmed in the executed scenarios. Issues encountered were confined to the temporary harness (response parsing of `Healthy`, a reservation nightly-price fixture, a summary field name, and using reversed payments for evidence); each was corrected in the harness only. No application source, schema or business rule was changed.

## Unexecuted scenarios

Browser reload UI behavior, multiple tabs, organization/reservation switching, logout/reauthentication, session expiry, discovery-unavailable UX, stale asynchronous UI responses, closed-period and linked-refund rules, PlatformPayout intent rules, Direct-Net unknown entitlement, uncertain attachment commit, orphaned-file reconciliation, full FR/EN/AR visual/RTL/dark/mobile review, and the complete automated suites were not executed in this checkpoint. These remain `RUNTIME_NOT_VERIFIED` or `VERIFIED_STATIC` from earlier checkpoints, as recorded in the R.6 matrix.

## Verification debt (preserved)

Backend 171 passed before durable reconciliation; R.1 native SQL registry verification passed; R.1/R.2 xUnit runtime blocked or waived; intermediate R.4 frontend 132 passed; a later R.4 intermediate run had 42 failures during the contract transition; the final durable frontend regression remains unverified. No assertion was deleted, skipped or weakened, and the owner has not authorized a full suite repair.

## Readiness

Focused functional acceptance of all five durable operations, mandatory preparation, the reference financial journey, historical replay, lost-response recovery at the API boundary, second-Manager protections and basic evidence behavior is established. Browser-level functional acceptance, failure injection and full regression remain outstanding for 6.5.8 and later runtime acceptance. Nothing was staged, committed, pushed or deployed.
