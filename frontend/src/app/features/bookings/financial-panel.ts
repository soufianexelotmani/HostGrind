import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FinancialOperationCoordinator } from './financial-operation-coordinator';
import { ReactiveFormsModule } from '@angular/forms';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { Modal } from '../../shared/components/modal';
import { PortfolioApi } from '../properties/portfolio-api';
import { PortfolioContext } from '../properties/portfolio-context';
import { PaymentApi } from './payment-api';
import { PAYMENT_COPY, paymentText, registerPaymentCopy } from './payment-copy';
import { PaymentCorrectionForm } from './payment-correction-form';
import { PaymentEvidenceActions } from './payment-evidence-actions';
import { FileView, FinancialSummaryView, PaymentCorrectionWrite, PaymentView, PaymentWrite } from './payment-models';
import { PaymentRecordForm, PaymentSubmission } from './payment-record-form';
import { PaymentReversalDialog } from './payment-reversal-dialog';
import { PaymentSummary } from './payment-summary';
import { PaymentHistory } from './payment-history';
import { CancellationWorkflow } from './cancellation-workflow';
import { CancellationApi } from './cancellation-api';
import { cancellationText } from './cancellation-copy';
import { CancellationView, LifecycleState } from './cancellation-models';
import { Reservation } from './booking-models';
import { RefundApi } from './refund-api';
import { REFUND_COPY, refundText } from './refund-copy';
import { RefundEvidenceActions } from './refund-evidence-actions';
import { RefundHistory } from './refund-history';
import { RefundSummary } from './refund-summary';
import { RefundView } from './refund-models';
import { RefundWorkflow } from './refund-workflow';
import { DurableFinancialFlow, localKind } from './durable-financial-flow';
import {
  FinancialOperationContext, FinancialOperationDiscoveryResponse, FinancialOperationStatusResponse,
  CorrectionOperationIntent, PaymentOperationIntent, ReversalOperationIntent,
} from './financial-operations-api';

@Component({
  selector: 'hg-financial-panel',
  imports: [Modal, ReactiveFormsModule, PaymentSummary, PaymentHistory, PaymentRecordForm,
    PaymentCorrectionForm, PaymentReversalDialog, PaymentEvidenceActions, CancellationWorkflow,
    RefundSummary, RefundHistory, RefundWorkflow, RefundEvidenceActions],
  templateUrl: './financial-panel.html',
})
export class FinancialPanel {
  readonly organization = input.required<string>();
  readonly reservationId = input.required<string>();
  readonly changed = output<void>();

  private readonly paymentsApi = inject(PaymentApi);
  private readonly refundsApi = inject(RefundApi);
  private readonly cancellationsApi = inject(CancellationApi);
  private readonly operations = inject(FinancialOperationCoordinator);
  private readonly flow = inject(DurableFinancialFlow);
  private readonly portfolioApi = inject(PortfolioApi);
  private readonly context = inject(PortfolioContext);
  private readonly translator = inject(TranslocoService);
  private readonly prefs = inject(Preferences);

  protected readonly canManage = computed(() => this.context.manage === true);
  protected readonly discoveryBlocked = computed(() => {
    this.operations.snapshot();
    return this.discoveryError() || this.operations.unresolvedFor(this.organization(), this.reservationId()).length > 0;
  });
  protected readonly paymentUnresolved = computed(() => {
    this.operations.snapshot();
    return this.operations.isUnresolved(this.organization(), this.reservationId(), 'payment');
  });
  protected readonly correctionUnresolved = computed(() => {
    this.operations.snapshot();
    return this.operations.isUnresolved(this.organization(), this.reservationId(), 'correction');
  });
  protected readonly reversalUnresolved = computed(() => {
    this.operations.snapshot();
    return this.operations.isUnresolved(this.organization(), this.reservationId(), 'reversal');
  });
  protected readonly summary = signal<FinancialSummaryView | null>(null);
  protected readonly cancellation = signal<CancellationView | null>(null);
  protected readonly payments = signal<PaymentView[]>([]);
  protected readonly refunds = signal<RefundView[]>([]);
  protected readonly selectedRefund = signal<RefundView | null>(null);
  protected readonly refundProgress = signal(0);
  protected readonly refundPage = signal(1);
  protected readonly hasMoreRefunds = signal(false);
  protected readonly loadingSummary = signal(false);
  protected readonly loadingPayments = signal(false);
  protected readonly summaryError = signal('');
  protected readonly historyError = signal('');
  protected readonly error = signal('');
  protected readonly result = signal('');
  protected readonly busy = signal(false);
  protected readonly open = signal(false);
  protected readonly action = signal('');
  protected readonly selected = signal<PaymentView | null>(null);
  protected readonly idempotencyKey = signal<string | null>(null);
  protected readonly progress = signal(0);
  protected readonly page = signal(1);
  protected readonly hasMore = signal(false);
  protected readonly cancelEligible = signal(false);
  protected readonly recovery = signal<FinancialOperationStatusResponse | null>(null);
  protected readonly recentOperations = signal<FinancialOperationStatusResponse[]>([]);
  protected readonly observedContext = signal<FinancialOperationContext | null>(null);
  protected readonly discoveryError = signal(false);
  protected readonly recoveryBusy = signal(false);
  protected readonly recoveryVerified = signal(false);
  protected readonly recoveryOwned = signal(false);

  private summaryGeneration = 0;
  private paymentsGeneration = 0;
  private discoveryGeneration = 0;
  private recoveryGeneration = 0;
  private readonly pageSize = 20;

  constructor() {
    registerPaymentCopy(this.translator);
    effect(() => {
      const organization = this.organization();
      const reservation = this.reservationId();
      if (organization && reservation) void this.load(organization, reservation);
    });
  }

  protected pt(key: string): string { return paymentText(this.prefs.language(), key); }
  protected cancellationTitle(): string { return cancellationText(this.prefs.language(), 'cancel'); }
  protected refundTitle(): string { return refundText(this.prefs.language(), 'recordRefund'); }
  protected title(): string {
    if (this.action() === 'cancellation') return cancellationText(this.prefs.language(), 'cancel');
    if (this.action() === 'refund') return refundText(this.prefs.language(), 'recordRefund');
    if (this.action() === 'refund-evidence') return refundText(this.prefs.language(), 'evidence');
    const keys: Record<string, string> = {
      payment: 'recordPayment', correction: 'correctPayment', reversal: 'reversePayment', evidence: 'evidence',
    };
    return this.pt(keys[this.action()] ?? 'payments');
  }
  protected money(value: number | null): string {
    const formatted = value === null ? null : new Intl.NumberFormat(this.prefs.locale(), {
      style: 'currency', currency: 'MAD',
    }).format(value);
    return formatted ?? this.pt('unknown');
  }

  protected async load(organization: string, reservation: string): Promise<void> {
    this.page.set(1);
    this.refundPage.set(1);
    await Promise.all([
      this.loadSummary(organization, reservation),
      this.loadPayments(organization, reservation, 1),
      this.loadRefunds(organization, reservation),
      this.loadCancellationEligibility(organization, reservation),
      this.loadCancellationDetails(organization, reservation),
    ]);
    await this.loadDiscovery(organization, reservation);
  }

  /** Authoritative durable discovery for the current reservation scope. */
  private async loadDiscovery(organization: string, reservation: string): Promise<void> {
    const generation = ++this.discoveryGeneration;
    ++this.recoveryGeneration;
    this.discoveryError.set(false);
    try {
      const found: FinancialOperationDiscoveryResponse = await this.flow.discover(organization, reservation);
      if (generation !== this.discoveryGeneration || this.organization() !== organization || this.reservationId() !== reservation) return;
      this.observedContext.set(found.observedContext ?? null);
      this.recentOperations.set(found.recent ?? []);
      const active = found.active?.[0] ?? null;
      this.recovery.set(active);
      this.recoveryVerified.set(false);
      this.recoveryOwned.set(false);
      if (active) this.operations.adopt(organization, reservation, localKind(active.kind), active);
    } catch {
      if (generation !== this.discoveryGeneration || this.organization() !== organization || this.reservationId() !== reservation) return;
      this.discoveryError.set(true);
      this.recovery.set(null);
    }
  }

  protected retryDiscovery(): void { void this.loadDiscovery(this.organization(), this.reservationId()); }

  private currentScope(organization: string, reservation: string, generation: number): boolean {
    return generation === this.recoveryGeneration && this.organization() === organization && this.reservationId() === reservation;
  }

  protected async verifyRecovery(): Promise<void> {
    const active = this.recovery();
    const organization = this.organization();
    const reservation = this.reservationId();
    if (!active || this.recoveryBusy()) return;
    const generation = ++this.recoveryGeneration;
    this.recoveryBusy.set(true);
    try {
      const status = await this.flow.verify(organization, reservation, active.operationId,
        active.kind, active.state === 'Prepared');
      if (!this.currentScope(organization, reservation, generation)) return;
      this.recoveryVerified.set(true);
      // The server exposes the prepared intent only to the initiating authorized Manager.
      this.recoveryOwned.set(status.intent != null);
      this.recovery.set(status.state === 'Prepared' ? status : null);
      if (status.state !== 'Prepared') void this.reload();
    } finally {
      this.recoveryBusy.set(false);
    }
  }

  /** Explicit resume of the exact prepared identity. No automatic execution on reload or acknowledgement. */
  protected async resumeRecovery(): Promise<void> {
    const active = this.recovery();
    const organization = this.organization();
    const reservation = this.reservationId();
    if (!active || active.state !== 'Prepared' || !this.recoveryOwned() || this.recoveryBusy()) return;
    const generation = ++this.recoveryGeneration;
    this.recoveryBusy.set(true);
    try {
      const status = await this.flow.execute(organization, reservation, active);
      if (!this.currentScope(organization, reservation, generation)) return;
      this.recovery.set(null);
      this.result.set('saved');
      this.changed.emit();
      void this.reload();
    } catch (error) {
      if (this.currentScope(organization, reservation, generation)) this.setError(error);
    } finally {
      this.recoveryBusy.set(false);
    }
  }

  protected async abandonRecovery(): Promise<void> {
    const active = this.recovery();
    const organization = this.organization();
    const reservation = this.reservationId();
    if (!active || active.state !== 'Prepared' || this.recoveryBusy()) return;
    const generation = ++this.recoveryGeneration;
    this.recoveryBusy.set(true);
    try {
      await this.flow.abandon(organization, reservation, active.operationId, active.kind);
      if (!this.currentScope(organization, reservation, generation)) return;
      this.recovery.set(null);
      void this.reload();
    } catch (error) {
      if (this.currentScope(organization, reservation, generation)) this.setError(error);
    } finally {
      this.recoveryBusy.set(false);
    }
  }

  private async loadCancellationEligibility(organization: string, reservation: string): Promise<void> {
    try {
      const [state, row] = await Promise.all([
        firstValueFrom(this.portfolioApi.get<LifecycleState>(organization, this.path('/lifecycle'))),
        firstValueFrom(this.portfolioApi.get<Reservation>(organization, this.path())),
      ]);
      this.cancelEligible.set(state.actions.includes('cancel') && ![2, 3, 4, 5].includes(row.summary.status));
    } catch {
      this.cancelEligible.set(false);
    }
  }

  private async loadRefunds(organization: string, reservation: string, page = 1): Promise<void> {
    try {
      const refunds = await firstValueFrom(this.refundsApi.list(organization, reservation, page, this.pageSize));
      this.refunds.set(refunds);
      this.hasMoreRefunds.set(refunds.length === this.pageSize);
      this.refundPage.set(page);
    } catch {
      this.refunds.set([]);
      this.hasMoreRefunds.set(false);
    }
  }
  private async loadCancellationDetails(organization: string, reservation: string): Promise<void> {
    try {
      this.cancellation.set(await firstValueFrom(this.cancellationsApi.details(organization, reservation)));
    } catch {
      this.cancellation.set(null);
    }
  }

  protected reload(): void { void this.load(this.organization(), this.reservationId()); }

  private async loadSummary(organization: string, reservation: string): Promise<void> {
    const generation = ++this.summaryGeneration;
    this.loadingSummary.set(true);
    this.summaryError.set('');
    try {
      const summary = await firstValueFrom(this.paymentsApi.summary(organization, reservation));
      if (generation === this.summaryGeneration) this.summary.set(summary);
    } catch {
      if (generation === this.summaryGeneration) this.summaryError.set(this.pt('error'));
    } finally {
      if (generation === this.summaryGeneration) this.loadingSummary.set(false);
    }
  }

  private async loadPayments(organization: string, reservation: string, page: number): Promise<void> {
    const generation = ++this.paymentsGeneration;
    this.loadingPayments.set(true);
    this.historyError.set('');
    try {
      const rows = await firstValueFrom(this.paymentsApi.list(organization, reservation, page, this.pageSize));
      if (generation !== this.paymentsGeneration) return;
      this.payments.set(rows);
      this.hasMore.set(rows.length === this.pageSize);
      this.page.set(page);
    } catch {
      if (generation === this.paymentsGeneration) this.historyError.set(this.pt('error'));
    } finally {
      if (generation === this.paymentsGeneration) this.loadingPayments.set(false);
    }
  }

  protected nextPage(): void {
    if (this.hasMore()) void this.loadPayments(this.organization(), this.reservationId(), this.page() + 1);
  }
  protected previousPage(): void {
    if (this.page() > 1) void this.loadPayments(this.organization(), this.reservationId(), this.page() - 1);
  }

  protected startPayment(): void {
    if (this.discoveryBlocked() || !this.operations.canMutate(this.organization(), this.reservationId(), 'payment')) {
      this.error.set(this.discoveryError() ? 'discovery_unavailable' : 'unresolved');
      return;
    }
    this.selected.set(null);
    const unresolved = this.operations.get(this.organization(), this.reservationId(), 'payment');
    this.idempotencyKey.set(unresolved?.key ?? this.newKey());
    this.error.set(unresolved ? 'unresolved' : '');
    this.openDialog('payment');
  }

  protected openCancellation(): void {
    this.selected.set(null);
    this.openDialog('cancellation');
  }

  protected onCancellationSuccess(): void {
    this.result.set('saved');
    this.changed.emit();
    this.reload();
  }
  protected openDialog(action: string, payment: PaymentView | null = null): void {
    this.action.set(action);
    this.selected.set(payment);
    this.error.set('');
    this.result.set('');
    this.progress.set(0);
    this.open.set(true);
  }
  protected cancelDialog(): void {
    this.open.set(false);
    this.selected.set(null);
    // Success notifications are set by the caller and must survive closing the dialog.
  }

  protected async submitPayment(submission: PaymentSubmission): Promise<void> {
    if (this.busy() || this.paymentUnresolved()) {
      if (this.paymentUnresolved()) this.error.set('unresolved');
      return;
    }
    await this.performPayment(submission.write, submission.file);
  }

  private async performPayment(write: PaymentWrite, file: File | null, replay = false): Promise<void> {
    if (this.busy()) return;
    if (this.discoveryBlocked()) { this.error.set('discovery_unavailable'); return; }
    this.busy.set(true);
    this.error.set('');
    this.result.set('');
    const organization = this.organization();
    const reservation = this.reservationId();
    const clientRequestId = replay ? this.operations.get<PaymentWrite>(organization, reservation, 'payment')?.key ?? this.newKey() : this.newKey();
    const intent: PaymentOperationIntent = {
      kind: 'RecordPayment', amount: write.amount, currency: 'MAD', paidOn: write.paidOn,
      method: write.method, receiver: write.receiver, reference: write.reference, notes: write.notes,
      evidenceFileId: write.evidenceFileId, intent: write.intent,
    };
    try {
      const executed = await this.flow.run(organization, reservation,
        { clientRequestId, observedContext: this.observedContext() ?? { reservationVersion: '' }, kind: 'RecordPayment', intent },
        this.observedContext());
      const paymentId = executed.status.result?.paymentId ?? executed.status.result?.replacementPaymentId ?? null;
      if (file && paymentId) {
        try {
          await this.upload(organization, reservation, paymentId, file);
          this.result.set('evidenceAttached');
        } catch {
          this.result.set('partialSuccess');
        }
      } else {
        this.result.set('paymentRecorded');
      }
      this.idempotencyKey.set(null);
      this.cancelDialog();
      this.changed.emit();
      void this.reload();
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async retryOriginalPayment(): Promise<void> {
    const record = this.operations.get<PaymentWrite>(this.organization(), this.reservationId(), 'payment');
    if (!record || this.busy()) return;
    await this.performPayment(record.request, null, true);
  }

  protected async reconcilePayment(): Promise<void> {
    const organization = this.organization();
    const reservation = this.reservationId();
    this.operations.reconciling(organization, reservation, 'payment');
    this.reload();
    this.error.set('unresolved');
  }

  protected confirmPaymentReconciled(): void {
    // Acknowledgement is not proof of failure. The unresolved record remains until a
    // successful replay confirms the original outcome.
    this.error.set('unresolved');
    this.cancelDialog();
  }

  protected async submitCorrection(write: PaymentCorrectionWrite): Promise<void> {
    const organization = this.organization();
    const reservation = this.reservationId();
    if (this.busy() || this.discoveryBlocked() || !this.operations.canMutate(organization, reservation, 'correction')) {
      this.error.set(this.discoveryError() ? 'discovery_unavailable' : 'unresolved');
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const intent: CorrectionOperationIntent = {
      kind: 'CorrectPayment', paymentId: write.paymentId,
      replacement: {
        amount: write.replacement.amount, currency: 'MAD', paidOn: write.replacement.paidOn,
        method: write.replacement.method, receiver: write.replacement.receiver,
        reference: write.replacement.reference, evidenceFileId: write.replacement.evidenceFileId,
        intent: write.replacement.intent,
      },
      reason: write.reason,
    };
    try {
      await this.flow.run(organization, reservation,
        { clientRequestId: this.newKey(), observedContext: this.observedContext() ?? { reservationVersion: '' }, kind: 'CorrectPayment', intent },
        this.observedContext());
      this.cancelDialog();
      this.result.set('paymentCorrected');
      this.changed.emit();
      void this.reload();
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async confirmReversal(reason: string): Promise<void> {
    const payment = this.selected();
    const organization = this.organization();
    const reservation = this.reservationId();
    if (!payment || this.busy() || this.discoveryBlocked() || !this.operations.canMutate(organization, reservation, 'reversal')) {
      this.error.set(this.discoveryError() ? 'discovery_unavailable' : 'unresolved');
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const intent: ReversalOperationIntent = { kind: 'ReversePayment', paymentId: payment.id, reason };
    try {
      await this.flow.run(organization, reservation,
        { clientRequestId: this.newKey(), observedContext: this.observedContext() ?? { reservationVersion: '' }, kind: 'ReversePayment', intent },
        this.observedContext());
      this.cancelDialog();
      this.result.set('paymentReversed');
      this.changed.emit();
      void this.reload();
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async attachEvidence(file: File): Promise<void> {
    const payment = this.selected();
    if (!payment || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.upload(this.organization(), this.reservationId(), payment.id, file);
      this.result.set('evidenceAttached');
      this.cancelDialog();
      this.reload();
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  private async upload(organization: string, reservation: string, paymentId: string, file: File): Promise<FileView> {
    this.progress.set(0);
    const stored = await firstValueFrom(this.paymentsApi.uploadEvidence(organization, reservation, paymentId, file));
    this.progress.set(100);
    return stored;
  }

  protected downloadEvidenceFor(payment: PaymentView): void {
    this.selected.set(payment);
    void this.downloadEvidence();
  }

  protected async downloadEvidence(): Promise<void> {
    const payment = this.selected();
    if (!payment || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const blob = await firstValueFrom(this.paymentsApi.evidence(this.organization(), this.reservationId(), payment.id));
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `payment-${payment.id.slice(0, 8)}.pdf`;
      link.click();
      window.setTimeout(() => URL.revokeObjectURL(url), 0);
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected onRefundReconcile(): void {
    this.reload();
    this.error.set('unresolved');
  }

  protected onRefundSuccess(): void {
    this.cancelDialog();
    this.result.set('saved');
    this.changed.emit();
    this.reload();
  }

  protected openRefundEvidence(refund: RefundView): void {
    this.selectedRefund.set(refund);
    this.refundProgress.set(0);
    this.openDialog('refund-evidence');
  }

  protected async attachRefundEvidence(file: File): Promise<void> {
    const refund = this.selectedRefund();
    if (!refund || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.refundsApi.uploadEvidence(this.organization(), this.reservationId(), refund.id, file));
      this.refundProgress.set(100);
      this.result.set('saved');
      this.cancelDialog();
      this.reload();
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected async downloadRefundEvidence(): Promise<void> {
    const refund = this.selectedRefund();
    if (!refund || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const blob = await firstValueFrom(this.refundsApi.evidence(this.organization(), this.reservationId(), refund.id));
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = `refund-${refund.id.slice(0, 8)}.pdf`;
      link.click();
      window.setTimeout(() => URL.revokeObjectURL(url), 0);
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  protected nextRefundPage(): void {
    if (this.hasMoreRefunds()) void this.loadRefunds(this.organization(), this.reservationId(), this.refundPage() + 1);
  }
  protected previousRefundPage(): void {
    if (this.refundPage() > 1) void this.loadRefunds(this.organization(), this.reservationId(), this.refundPage() - 1);
  }

  protected errorCode(error: unknown): string | null {
    const http = error instanceof HttpErrorResponse ? error : null;
    const code = http?.error && typeof http.error === 'object' ? (http.error as { code?: unknown }).code : null;
    return typeof code === 'string' ? code : null;
  }

  protected isAmbiguous(error: unknown): boolean {
    if (!(error instanceof HttpErrorResponse)) return false;
    return error.status === 0 || error.status >= 500;
  }

  protected statusOf(error: unknown): number {
    return error instanceof HttpErrorResponse ? error.status : 0;
  }

  private setError(error: unknown): void {
    const http = error instanceof HttpErrorResponse ? error : null;
    const code = this.errorCode(error);
    if (typeof code === 'string' && (Object.hasOwn(PAYMENT_COPY.en, code) || Object.hasOwn(REFUND_COPY.en, code))) {
      this.error.set(code);
      return;
    }
    const byStatus: Record<number, string> = {
      400: 'http400', 401: 'http401', 403: 'http403', 404: 'http404', 409: 'http409',
      413: 'http413', 415: 'http415', 422: 'http422', 503: 'http503',
    };
    this.error.set((http && byStatus[http.status]) || 'fallback');
  }

  private newKey(): string {
    return globalThis.crypto?.randomUUID?.() ?? `payment-${Date.now()}-${Math.random().toString(16).slice(2)}`;
  }

  private path(suffix = ''): string { return `reservations/${this.reservationId()}${suffix}`; }
}
