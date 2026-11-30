import { HttpErrorResponse } from '@angular/common/http';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Component, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { Modal } from '../../shared/components/modal';
import { CancellationView } from './cancellation-models';
import { paymentText } from './payment-copy';
import { FinancialSummaryView, holderKey, methodKey, PaymentView } from './payment-models';
import { FileView } from './payment-models';
import { FinancialOperationCoordinator } from './financial-operation-coordinator';
import { DurableFinancialFlow } from './durable-financial-flow';
import { FinancialOperationContext, RefundOperationIntent } from './financial-operations-api';
import { registerRefundCopy, refundText } from './refund-copy';
import { RefundApi } from './refund-api';
import { RefundRecordForm } from './refund-record-form';
import { RefundView, RefundWrite } from './refund-models';

@Component({
  selector: 'hg-refund-workflow',
  imports: [Modal, RefundRecordForm, ReactiveFormsModule],
  styles: [`
    :host { display: block; }
    .row { display: flex; justify-content: space-between; gap: .6rem; padding: .2rem 0; }
    .hint { font-size: .9rem; color: var(--muted-text); }
    .actions { display: flex; flex-wrap: wrap; gap: .5rem; }
  `],
  template: `
    <section class="dashboard-panel grid gap-3" [attr.aria-label]="rt('refundSummary')">
      @if (!canManage()) { <p role="status">{{ rt('noPayable') }}</p> }
      @else if (refundPayable() === null) { <p role="status">{{ rt('unknownPayable') }}</p> }
      @else if (refundPayable() === 0) { <p role="status">{{ rt('noPayable') }}</p> }
      @else {
        @if (!pendingUnresolved()) {
          <hg-refund-record-form [refundPayable]="refundPayable()" [payments]="payments()"
            [idempotencyKey]="idempotencyKey()" (reviewed)="review($event)"/>
        }
        @if (draft()) {
          <p class="hint">{{ rt('doesNotReduceRevenue') }} {{ rt('noEdit') }}</p>
        }
        @if (error()) { <p role="alert">{{ rt(error()) }}</p> }
        @if (result()) { <p role="status">{{ rt(result()) }}</p> }
        @if (pendingUnresolved()) {
          <p role="alert">{{ rt('unresolved') }}</p>
          <div class="actions">
            <button type="button" class="hg-secondary" [disabled]="busy()" (click)="retryOriginal()">{{ rt('retry') }}</button>
            <button type="button" class="hg-secondary" [disabled]="busy()" (click)="requestReconciliation()">{{ rt('reconcile') }}</button>
          </div>
          <label><input type="checkbox" (change)="confirmReconciled()"> {{ rt('reconciled') }}</label>
        }
      }
    </section>

    <hg-modal [title]="rt('confirmTitle')" [(open)]="confirmOpen">
      @if (draft(); as write) {
        <div class="row"><span>{{ rt('amount') }}</span><bdi>{{ money(write.amount) }} {{ write.currency }}</bdi></div>
        <div class="row"><span>{{ rt('method') }}</span><span>{{ methodLabel(write.method) }}</span></div>
        <div class="row"><span>{{ rt('payer') }}</span><span>{{ holderLabel(write.payer) }}</span></div>
        <div class="row"><span>{{ rt('refundedOn') }}</span><span>{{ write.refundedOn }}</span></div>
        <div class="row"><span>{{ rt('reason') }}</span><span>{{ write.reason }}</span></div>
        @if (write.paymentId) { <div class="row"><span>{{ rt('linkedPayment') }}</span><span>{{ short(write.paymentId) }}</span></div> }
        <div class="row"><span>{{ rt('refundPayable') }}</span><bdi>{{ money(refundPayable()) }}</bdi></div>
        <p class="hint">{{ rt('recordedExternally') }}</p>
        <p class="hint">{{ rt('doesNotReduceRevenue') }}</p>
        <p class="hint">{{ rt('noEdit') }}</p>
        <label><input type="checkbox" [formControl]="confirmControl"> {{ rt('confirm') }}</label>
        <div class="actions">
          <button type="button" class="hg-secondary" (click)="confirmOpen.set(false)">{{ rt('cancel') }}</button>
          <button type="button" class="portfolio-button" [disabled]="busy() || !confirmControl.value" (click)="submit()">{{ rt('submit') }}</button>
        </div>
        @if (error()) { <p role="alert">{{ rt(error()) }}</p> }
      }
    </hg-modal>`,
})
export class RefundWorkflow {
  readonly organization = input.required<string>();
  readonly reservationId = input.required<string>();
  readonly summary = input<FinancialSummaryView | null>(null);
  readonly payments = input<readonly PaymentView[]>([]);
  readonly cancellation = input<CancellationView | null>(null);
  readonly canManage = input(true);
  readonly observedContext = input<FinancialOperationContext | null>(null);
  readonly discoveryBlocked = input(false);
  readonly success = output<void>();
  readonly cancelled = output<void>();
  readonly reconcile = output<void>();

  private readonly api = inject(RefundApi);
  private readonly operations = inject(FinancialOperationCoordinator);
  private readonly flow = inject(DurableFinancialFlow);
  private readonly prefs = inject(Preferences);
  private readonly translator = inject(TranslocoService);
  private readonly form = viewChild(RefundRecordForm);

  protected readonly confirmOpen = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly result = signal('');
  protected readonly localKey = signal<string>(this.newKey());
  protected readonly draft = signal<RefundWrite | null>(null);
  protected readonly confirmControl = new FormControl(false);
  protected readonly pendingUnresolved = computed(() => {
    this.operations.snapshot();
    return this.operations.isUnresolved(this.organization(), this.reservationId(), 'refund');
  });

  private lastFile: File | null = null;
  private lastRequestId: string | null = null;

  constructor() {
    registerRefundCopy(this.translator);
  }

  protected idempotencyKey(): string {
    const record = this.operations.get<RefundWrite>(this.organization(), this.reservationId(), 'refund');
    return record?.key ?? this.localKey();
  }

  protected rt(key: string): string { return refundText(this.prefs.language(), key); }
  protected refundPayable(): number | null { return this.summary()?.refundPayable ?? null; }
  protected money(value: number | null): string {
    const formatted = value === null ? null : new Intl.NumberFormat(this.prefs.locale(), {
      style: 'currency', currency: 'MAD',
    }).format(value);
    return formatted ?? paymentText(this.prefs.language(), 'unknown');
  }
  protected methodLabel(method: number): string { return paymentText(this.prefs.language(), methodKey(method)); }
  protected holderLabel(holder: number): string { return paymentText(this.prefs.language(), holderKey(holder)); }
  protected short(id: string): string { return id.slice(0, 8); }

  protected review(write: RefundWrite): void {
    if (this.discoveryBlocked() || this.pendingUnresolved() || !this.operations.canMutate(this.organization(), this.reservationId(), 'refund')) {
      this.error.set(this.discoveryBlocked() ? 'discovery_unavailable' : 'unresolved');
      return;
    }
    this.error.set('');
    this.draft.set(write);
    this.confirmControl.setValue(false);
    this.confirmOpen.set(true);
  }

  protected async submit(): Promise<void> {
    const write = this.draft();
    if (!write || this.busy() || this.pendingUnresolved()) return;
    this.lastFile = this.form()?.takeFile() ?? null;
    await this.send(write, this.lastFile);
  }

  protected async retryOriginal(): Promise<void> {
    const record = this.operations.get<RefundWrite>(this.organization(), this.reservationId(), 'refund');
    if (!record || this.busy()) return;
    this.operations.reconciling(this.organization(), this.reservationId(), 'refund');
    await this.send(record.request, this.lastFile, true);
  }

  protected requestReconciliation(): void {
    this.operations.reconciling(this.organization(), this.reservationId(), 'refund');
    this.error.set('unresolved');
    this.reconcile.emit();
  }

  protected confirmReconciled(): void {
    // Acknowledgement cannot prove the first write failed; keep the unresolved record.
    this.error.set('unresolved');
    this.draft.set(null);
    this.confirmOpen.set(false);
  }

  private async send(write: RefundWrite, file: File | null, replay = false): Promise<void> {
    const organization = this.organization();
    const reservation = this.reservationId();
    this.busy.set(true);
    this.error.set('');
    this.result.set('');
    const intent: RefundOperationIntent = {
      kind: 'RecordRefund', amount: write.amount, currency: 'MAD', refundedOn: write.refundedOn,
      method: write.method, payer: write.payer, reason: write.reason, reference: write.reference,
      evidenceFileId: write.evidenceFileId, paymentId: write.paymentId,
    };
    const clientRequestId = replay ? this.lastRequestId ?? this.localKey() : this.newKey();
    this.lastRequestId = clientRequestId;
    try {
      const executed = await this.flow.run(organization, reservation,
        { clientRequestId, observedContext: this.observedContext() ?? { reservationVersion: '' }, kind: 'RecordRefund', intent },
        this.observedContext());
      const refundId = executed.status.result?.refundId ?? null;
      if (file && refundId) {
        try { await firstValueFrom(this.api.uploadEvidence(organization, reservation, refundId, file)); }
        catch { this.result.set('partialSuccess'); }
      } else {
        this.result.set('saved');
      }
      this.lastFile = null;
      this.draft.set(null);
      this.confirmOpen.set(false);
      this.success.emit();
    } catch (error) {
      this.setError(error);
      this.confirmOpen.set(false);
    } finally {
      this.busy.set(false);
    }
  }

  protected errorCode(error: unknown): string | null {
    const http = error instanceof HttpErrorResponse ? error : null;
    const code = http?.error && typeof http.error === 'object' ? (http.error as { code?: unknown }).code : null;
    return typeof code === 'string' ? code : null;
  }

  protected isAmbiguous(error: unknown): boolean {
    return error instanceof HttpErrorResponse && (error.status === 0 || error.status >= 500);
  }

  protected statusOf(error: unknown): number {
    return error instanceof HttpErrorResponse ? error.status : 0;
  }

  private setError(error: unknown): void {
    const http = error instanceof HttpErrorResponse ? error : null;
    const code = http?.error && typeof http.error === 'object' ? (http.error as { code?: unknown }).code : null;
    this.error.set(typeof code === 'string' ? code : (http && ({
      400: 'http400', 401: 'http401', 403: 'http403', 404: 'http404', 409: 'http409',
      413: 'http413', 415: 'http415', 422: 'http422', 503: 'http503',
    } as Record<number, string>)[http.status]) || 'fallback');
  }

  private newKey(): string {
    return globalThis.crypto?.randomUUID?.() ?? `refund-${Date.now()}-${Math.random().toString(16).slice(2)}`;
  }

}
