# Phase 7 handoff

## Status

Recommendations only. No Phase 7 implementation started. No expense, closure, payout, dashboard or external PMS work was implemented in Phase 6.

## Existing financial foundations

- `FinancialSummaryView`, `PaymentManagement.SummaryAsync`, `PaymentManagement.ListAsync`, `RefundManagement.ListAsync`, `CancellationManagement.GetAsync`.
- Payment recording, correction, reversal, evidence, refund recording, cancellation outcome, durable operation reconciliation, closed-period protections, historical commission snapshots, Direct-Net unknown entitlement, outstanding balance, refund payable, owner share before charges.
- Existing transaction-owned property and reservation-financial locks.
- Owner read-only financial contracts and authorized evidence downloads.

## Existing expense and closure schema

Database schema exists for:

- Expense categories.
- Property expenses.
- Recurring expense templates.
- Expense payments.
- Expense attachments.
- Expense reimbursements.
- Monthly closures.
- Monthly closure lines.
- Commission adjustments.
- Financial adjustments.
- Owner payouts.
- Payout allocations.
- Financial transactions.

Schema existence does not mean full business services or UI are implemented.

## Approved business rules

- Commission is calculated on net platform revenue.
- Property expenses do not reduce the commission base.
- Owner profit equals owner share before charges minus applicable property expenses.
- Manager-paid and Owner-paid expenses remain distinguishable.
- Manager advances and reimbursements are not counted as additional commission.
- Recurring expenses generate drafts requiring confirmation.
- Expense payments may be partial.
- Receipts remain private and authorized.
- Monthly closure is per property.
- Monthly closure requires manual validation.
- Closed financial history remains protected.
- Historical commission rates remain unchanged.
- Owner payouts are distinct from earned profit.
- No automatic bank transfers.

## Missing services and UI

- Expense category management.
- Property expense CRUD and validation.
- Recurring expense generation and confirmation.
- Expense receipt upload/download.
- Expense payment allocation.
- Manager advance and reimbursement workflows.
- Monthly closure draft calculation and lines.
- Closure validation and finalization.
- Owner profit presentation.
- Owner payout recording and allocation.
- Financial adjustments.
- Owner-facing expense, closure and payout UI.
- Reporting and exports for expenses, closures and payouts.

## Dependencies

- Phase 6 financial services and Owner contracts.
- Existing expense/closure entities and configurations.
- Private file storage and scan/quarantine policy.
- Authorization and tenant isolation.
- Localization and responsive UI.
- Financial integrity tests.

## Deferred financial capabilities

- Controlled refund reassignment.
- Platform transfer ledger.
- External financial reconciliation.
- Revenue-affecting refunds.
- Refund reversal.
- Adjustment engine.

## Decisions required before Phase 7

- Expense category taxonomy and customization.
- Recurring expense cadence and draft confirmation policy.
- Manager advance reimbursement rules.
- Partial payment allocation policy.
- Monthly closure calculation details for stays in progress.
- Revenue recognition date for cancellation fees.
- Owner payout allocation policy.
- Adjustment approval and audit requirements.
- Report/export scope and branding.
- Whether Owner expense visibility should be read-only or request-driven.

## Proposed bounded Phase 7 checkpoints

These are recommendations only; implementation has not started.

1. 7.1 — Expense category and property expense foundation.
2. 7.2 — Recurring expense drafts and receipts.
3. 7.3 — Expense payments, advances and reimbursements.
4. 7.4 — Monthly closure calculation and validation.
5. 7.5 — Owner profit and payout allocation.
6. 7.6 — Expense and closure UI.
7. 7.7 — Reporting and exports.
8. 7.8 — Acceptance and technical debt reconciliation.

No implementation should begin without explicit project-owner approval. Awaiting explicit project-owner approval.