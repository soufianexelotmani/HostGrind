import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { ErrorState, LoadingSpinner } from '../../shared/components/feedback';
import { FormField } from '../../shared/components/form-elements';
import { Modal } from '../../shared/components/modal';
import { formatMoney } from '../../shared/utils/formatters';
import { PortfolioApi } from '../properties/portfolio-api';
import { Reservation } from './booking-models';
import { CancellationApi } from './cancellation-api';
import { FinancialOperationCoordinator } from './financial-operation-coordinator';
import { DurableFinancialFlow } from './durable-financial-flow';
import { CancellationOperationIntent, FinancialOperationContext } from './financial-operations-api';
import { cancellationText, registerCancellationCopy } from './cancellation-copy';
import {
  CancellationView, CancellationWrite, cancellationInitiators,
  initiatorKey, LifecycleState,
} from './cancellation-models';
import { FinancialSummaryView, statusKey } from './payment-models';
import { paymentText } from './payment-copy';

type Stage = 'form' | 'confirm' | 'outcome';

@Component({
  selector: 'hg-cancellation-workflow',
  imports: [Modal, ReactiveFormsModule, FormField, ErrorState, LoadingSpinner],
  styles: [`
    :host { display: block; }
    .grid-2 { display: grid; grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr)); gap: .75rem; }
    .summary-row { display: flex; justify-content: space-between; gap: .6rem; padding: .2rem 0; }
    .hint { font-size: .9rem; color: var(--muted-text); }
    .field-error { color: var(--error); }
    @media (max-width: 768px) { .grid-2 { grid-template-columns: 1fr; } }
  `],
  template: `
    <section class="dashboard-panel grid gap-3" [attr.aria-label]="ct('cancellation')">
      @if (loading()) { <hg-loading/> }
      @else if (!row() && error()) { <hg-error-state (retry)="reload()"/> }
      @else if (stage() === 'outcome') {
        @if (outcome(); as result) {
          <h3>{{ ct('outcome') }}</h3>
          <p>{{ row()?.summary?.reference || ct('reference') }} · {{ result.reason }}</p>
          <div class="grid-2">
            <div class="summary-row"><span>{{ ct('initiator') }}</span><span>{{ ct(initiatorKey(result.initiator)) }}</span></div>
            <div class="summary-row"><span>{{ ct('cancelledAt') }}</span><span>{{ time(result.cancelledAt) }}</span></div>
            <div class="summary-row"><span>{{ ct('recordedAt') }}</span><span>{{ time(result.recordedAt) }}</span></div>
            <div class="summary-row"><span>{{ ct('recordedBy') }}</span><span>{{ short(result.recordedBy) }}</span></div>
            <div class="summary-row"><span>{{ ct('retainedFee') }}</span><bdi>{{ money(result.retainedFee) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('platformFees') }}</span><bdi>{{ money(result.actualPlatformFees) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('netRevenue') }}</span><bdi>{{ money(result.netCancellationRevenue) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('commission') }}</span><bdi>{{ money(result.cancellationCommission) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('ownerShare') }}</span><bdi>{{ money(ownerShare(result)) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('refundPayable') }}</span><bdi>{{ money(result.refundPayable) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('releasedFrom') }}</span><span>{{ result.availabilityReleasedFrom || ct('none') }}</span></div>
          </div>
          <p><strong>{{ ct('paymentStatus') }}</strong>: {{ statusText() }}</p>
          <p class="hint">{{ ct('history') }}</p>
          @if (result.refundPayable && result.refundPayable > 0) { <p role="status">{{ ct('refundReminder') }}</p> }
          <p class="hint">{{ ct('noRefund') }}</p>
        } @else { <p>{{ ct('empty') }}</p> }
      } @else if (!canManage()) {
        <p role="status">{{ ct('ineligible') }}</p>
      } @else if (!eligible()) {
        <p role="status">{{ ct(ineligibleReason()) }}</p>
      } @else {
        <h3>{{ ct('eligibility') }}</h3>
        <p>{{ ct('eligible') }}</p>
        @if (row(); as current) {
          <p>{{ current.summary.reference }} · {{ current.summary.propertyName || ct('property') }} · {{ current.summary.checkInDate }} – {{ current.summary.checkOutDate }}</p>
        }
        <p class="hint">{{ ct('releaseExplanation') }}</p>
        <div class="grid-2">
          @if (summary(); as s) {
            <div class="summary-row"><span>{{ ct('originalGross') }}</span><bdi>{{ money(s.originalGrossAmount) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('originalNet') }}</span><bdi>{{ money(s.originalNetPlatformRevenue) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('effectivePayments') }}</span><bdi>{{ money(s.totalPaymentsReceived) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('effectiveRefunds') }}</span><bdi>{{ money(s.totalRefundsExecuted) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('netCash') }}</span><bdi>{{ money(s.netCashReceived) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('capturedRate') }}</span><bdi>{{ rate(s.commissionRateSnapshot) }}</bdi></div>
            <div class="summary-row"><span>{{ ct('outstanding') }}</span><bdi>{{ money(s.outstandingBalance) }}</bdi></div>
          }
        </div>
        <form [formGroup]="form" (ngSubmit)="review()" novalidate>
          <hg-form-field controlId="cancel-reason" [label]="ct('reason')" [message]="invalid('reason') ? ct('required') : ''">
            <textarea id="cancel-reason" formControlName="reason" maxlength="1000" required></textarea>
          </hg-form-field>
          <hg-form-field controlId="cancel-initiator" [label]="ct('initiator')">
            <select id="cancel-initiator" formControlName="initiator" required>
              <option [ngValue]="null">{{ ct('initiatorRequired') }}</option>
              @for (value of initiators; track value) { <option [ngValue]="value">{{ ct(initiatorKey(value)) }}</option> }
            </select>
          </hg-form-field>
          <hg-form-field controlId="cancel-fee" [label]="ct('retainedFee')" [message]="invalid('retainedFee') ? ct('amountInvalid') : ''">
            <input id="cancel-fee" type="number" min="0" step="0.01" formControlName="retainedFee" required>
          </hg-form-field>
          <hg-form-field controlId="cancel-platform-fees" [label]="ct('platformFees')" [message]="invalid('platformFees') ? ct('amountInvalid') : ''">
            <input id="cancel-platform-fees" type="number" min="0" step="0.01" formControlName="platformFees">
          </hg-form-field>
          @if (localError()) { <p class="field-error" role="alert">{{ localError() }}</p> }
          @if (error()) { <p role="alert">{{ ct(error()) }}</p> }
          <button type="submit" class="portfolio-button">{{ ct('confirmTitle') }}</button>
        </form>
        @if (estimate()) { <p class="hint">{{ ct('consequence') }} · {{ ct('estimate') }}</p> }
        @if (pendingUnresolved() && stage() === 'form') {
          <p role="alert">{{ ct('unresolved') }}</p>
          <div class="actions">
            <button type="button" class="hg-secondary" [disabled]="busy()" (click)="retryOriginal()">{{ ct('retry') }}</button>
            <button type="button" class="hg-secondary" [disabled]="busy()" (click)="requestReconciliation()">{{ ct('reconcile') }}</button>
          </div>
          <label><input type="checkbox" (change)="confirmReconciled()"> {{ ct('reconciled') }}</label>
        }
      }
    </section>

    <hg-modal [title]="ct('confirmTitle')" [(open)]="confirmOpen">
      @if (stage() === 'confirm') {
        <p>{{ ct('confirmIntro') }}</p>
        <p>{{ ct('confirmStatus') }}</p>
        <p>{{ ct('confirmAvailability') }}</p>
        <p>{{ ct('confirmHistory') }}</p>
        <p>{{ ct('confirmNoRefund') }}</p>
        <label><input type="checkbox" [formControl]="form.controls.confirm"> {{ ct('confirm') }}</label>
        <div class="actions">
          <button type="button" class="hg-secondary" (click)="confirmOpen.set(false)">{{ ct('close') }}</button>
          <button type="button" class="portfolio-button" [disabled]="busy() || !form.controls.confirm.value" (click)="submit()">{{ ct('submit') }}</button>
        </div>
        @if (error()) { <p role="alert">{{ ct(error()) }}</p> }
      }
    </hg-modal>
  `,
})
export class CancellationWorkflow {
  readonly organization = input.required<string>();
  readonly reservationId = input.required<string>();
  readonly canManage = input(true);
  readonly embedded = input(false);
  readonly observedContext = input<FinancialOperationContext | null>(null);
  readonly discoveryBlocked = input(false);
  readonly success = output<void>();
  readonly cancelled = output<void>();

  private readonly api = inject(CancellationApi);
  private readonly operations = inject(FinancialOperationCoordinator);
  private readonly flow = inject(DurableFinancialFlow);
  private readonly portfolio = inject(PortfolioApi);
  private readonly prefs = inject(Preferences);
  private readonly translator = inject(TranslocoService);
  private readonly fb = inject(FormBuilder);

  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly localError = signal('');
  protected readonly confirmOpen = signal(false);
  protected readonly stage = signal<Stage>('form');
  protected readonly lifecycle = signal<LifecycleState | null>(null);
  protected readonly row = signal<Reservation | null>(null);
  protected readonly summary = signal<FinancialSummaryView | null>(null);
  protected readonly outcome = signal<CancellationView | null>(null);
  protected readonly pendingUnresolved = computed(() => {
    this.operations.snapshot();
    return this.operations.isUnresolved(this.organization(), this.reservationId(), 'cancellation');
  });
  protected readonly initiators = cancellationInitiators;
  private generation = 0;

  protected readonly form = this.fb.nonNullable.group({
    reason: this.fb.nonNullable.control('', Validators.required),
    initiator: this.fb.control<number | null>(null, Validators.required),
    retainedFee: this.fb.nonNullable.control('0', Validators.required),
    platformFees: this.fb.nonNullable.control(''),
    confirm: this.fb.nonNullable.control(false),
  });

  protected readonly eligible = computed(() => {
    const state = this.lifecycle();
    return !!state?.actions.includes('cancel') && ![4, 5, 2, 3].includes(this.row()?.summary.status ?? -1);
  });

  constructor() {
    registerCancellationCopy(this.translator);
    effect(() => { void this.load(this.organization(), this.reservationId()); });
  }

  protected ct(key: string): string { return cancellationText(this.prefs.language(), key); }
  protected money(value: number | null): string {
    return formatMoney(value, this.prefs.locale()) ?? this.ct('unknown');
  }
  protected rate(value: number | null): string {
    return value === null ? this.ct('none') : `${value} %`;
  }
  protected time(value: string): string {
    return new Intl.DateTimeFormat(this.prefs.locale(), {
      dateStyle: 'medium', timeStyle: 'short', timeZone: 'Africa/Casablanca',
    }).format(new Date(value));
  }
  protected short(value: string): string { return value.slice(0, 8); }
  protected initiatorKey(value: number): string { return initiatorKey(value); }
  protected ownerShare(result: CancellationView): number | null {
    if (result.netCancellationRevenue === null || result.cancellationCommission === null) return null;
    return result.netCancellationRevenue - result.cancellationCommission;
  }
  protected statusText(): string {
    const paymentStatus = this.summary()?.paymentStatus;
    return paymentStatus === undefined ? this.ct('none') : paymentText(this.prefs.language(), statusKey(paymentStatus));
  }
  protected ineligibleReason(): string {
    return this.row()?.summary.status === 4 ? 'alreadyCancelled' : 'ineligible';
  }
  protected estimate(): { net: number; commission: number | null; owner: number | null } | null {
    const fee = Number(this.form.controls.retainedFee.value);
    const platformValue = this.form.controls.platformFees.value;
    const platform = platformValue === '' || platformValue === null ? 0 : Number(platformValue);
    if (!Number.isFinite(fee) || !Number.isFinite(platform)) return null;
    const net = fee - platform;
    const rate = this.summary()?.commissionRateSnapshot ?? null;
    const commission = rate === null ? null : this.round(net * rate / 100);
    return { net, commission, owner: commission === null ? null : net - commission };
  }

  protected invalid(field: 'reason' | 'retainedFee' | 'platformFees'): boolean {
    const control = this.form.controls[field];
    return control.invalid && (control.touched || control.dirty);
  }

  protected async load(organization: string, reservation: string): Promise<void> {
    const generation = ++this.generation;
    this.loading.set(true);
    this.error.set('');
    try {
      const [lifecycle, row, summary, outcome] = await Promise.all([
        firstValueFrom(this.portfolio.get<LifecycleState>(organization, `reservations/${reservation}/lifecycle`)),
        firstValueFrom(this.portfolio.get<Reservation>(organization, `reservations/${reservation}`)),
        firstValueFrom(this.portfolio.get<FinancialSummaryView>(organization, `reservations/${reservation}/financial-summary`)),
        firstValueFrom(this.api.details(organization, reservation)).catch(() => null),
      ]);
      if (generation !== this.generation) return;
      this.lifecycle.set(lifecycle);
      this.row.set(row);
      this.summary.set(summary);
      this.outcome.set(outcome);
      this.stage.set(outcome ? 'outcome' : 'form');
      if (!outcome) this.form.patchValue({
        reason: '', initiator: null, retainedFee: '0', platformFees: '', confirm: false,
      });
    } catch {
      if (generation === this.generation) this.error.set(this.ct('error'));
    } finally {
      if (generation === this.generation) this.loading.set(false);
    }
  }

  protected reload(): void { void this.load(this.organization(), this.reservationId()); }

  protected review(): void {
    if (this.discoveryBlocked() || this.pendingUnresolved() || !this.operations.canMutate(this.organization(), this.reservationId(), 'cancellation')) {
      this.error.set(this.discoveryBlocked() ? 'discovery_unavailable' : 'unresolved');
      return;
    }
    this.localError.set('');
    const feeText = this.form.controls.retainedFee.value;
    const platformText = this.form.controls.platformFees.value;
    const fee = Number(feeText);
    const platform = platformText === '' || platformText === null ? null : Number(platformText);
    if (String(feeText).trim() === '' || !this.validMoney(fee) ||
        (platformText !== '' && platformText !== null && !this.validMoney(platform!))) {
      this.form.markAllAsTouched();
      this.localError.set(this.ct('amountInvalid'));
      return;
    }
    if (this.form.invalid) { this.form.markAllAsTouched(); this.localError.set(this.ct('invalid')); return; }
    if (platform !== null && platform > fee) { this.localError.set(this.ct('feesTooHigh')); return; }
    this.confirmOpen.set(true);
    this.stage.set('confirm');
  }

  protected async submit(): Promise<void> {
    const row = this.row();
    if (!row || this.busy() || this.pendingUnresolved()) return;
    const write = this.write(row.version);
    await this.send(write);
  }

  protected async retryOriginal(): Promise<void> {
    const record = this.operations.get<CancellationWrite>(this.organization(), this.reservationId(), 'cancellation');
    if (!record || this.busy()) return;
    await this.send(record.request, true);
  }

  protected requestReconciliation(): void {
    this.operations.reconciling(this.organization(), this.reservationId(), 'cancellation');
    this.error.set('unresolved');
    this.reload();
  }

  protected confirmReconciled(): void {
    // Acknowledgement cannot prove the original cancellation failed; keep the unresolved record.
    this.error.set('unresolved');
    this.stage.set('form');
    this.confirmOpen.set(false);
  }

  private async send(write: CancellationWrite, replay = false): Promise<void> {
    const organization = this.organization();
    const reservation = this.reservationId();
    this.busy.set(true);
    this.error.set('');
    const intent: CancellationOperationIntent = {
      kind: 'CancelReservation', version: write.version, initiator: write.initiator ?? 0,
      reason: write.reason, retainedFee: write.retainedFee, actualPlatformFees: write.actualPlatformFees,
      releaseRemainingNights: write.releaseRemainingNights, releaseDate: write.releaseDate,
      acknowledgedWarnings: write.acknowledgedWarnings,
    };
    try {
      await this.flow.run(organization, reservation,
        { clientRequestId: this.newKey(), observedContext: this.observedContext() ?? { reservationVersion: write.version }, kind: 'CancelReservation', intent },
        this.observedContext());
      this.stage.set('outcome');
      this.confirmOpen.set(false);
      this.form.controls.confirm.setValue(false);
      await this.load(organization, reservation);
      this.success.emit();
    } catch (error) {
      this.setError(error);
    } finally {
      this.busy.set(false);
    }
  }

  private newKey(): string {
    return globalThis.crypto?.randomUUID?.() ?? `cancellation-${Date.now()}-${Math.random().toString(16).slice(2)}`;
  }

  private write(version: string): CancellationWrite {
    const platform = this.form.controls.platformFees.value;
    return {
      version,
      initiator: this.form.controls.initiator.value,
      reason: this.form.controls.reason.value.trim(),
      retainedFee: Number(this.form.controls.retainedFee.value),
      actualPlatformFees: platform === '' || platform === null ? null : Number(platform),
      releaseRemainingNights: true,
      releaseDate: null,
      acknowledgedWarnings: [],
    };
  }

  private setError(error: unknown): void {
    this.stage.set('form');
    this.confirmOpen.set(false);
    const http = error instanceof HttpErrorResponse ? error : null;
    const code = http?.error && typeof http.error === 'object' ? (http.error as { code?: unknown }).code : null;
    this.operations.classifyFailure(this.organization(), this.reservationId(), 'cancellation',
      typeof code === 'string' ? code : null, http?.status ?? 0, !!http && (http.status === 0 || http.status >= 500));
    this.error.set(typeof code === 'string' ? code : (http && ({
      400: 'http400', 401: 'http401', 403: 'http403', 404: 'http404', 409: 'http409', 503: 'http503',
    } as Record<number, string>)[http.status]) || 'fallback');
  }

  private validMoney(value: number): boolean {
    return Number.isFinite(value) && value >= 0 && Math.abs(value * 100 - Math.round(value * 100)) < 1e-6;
  }
  private round(value: number): number {
    // Normalize binary floating-point noise before applying decimal midpoint rounding away from zero.
    const scaled = Number((Math.abs(value) * 100).toPrecision(15));
    const rounded = Math.round(scaled) / 100;
    return value >= 0 ? rounded : -rounded;
  }
}
