import { DOCUMENT } from '@angular/common';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { map } from 'rxjs/operators';
import { AuthService } from '../../core/auth/auth.service';
import { ErrorState, LoadingSpinner, StatusBadge } from '../../shared/components/feedback';
import { PageHeader } from '../../shared/components/page-elements';
import { PortfolioContext } from '../properties/portfolio-context';
import { PortfolioPage } from '../properties/portfolio-page';
import { FinancialSummaryView, holderKey as settlementPartyKey, methodKey as paymentMethodKey } from '../bookings/payment-models';
import { Page } from '../properties/portfolio-api';
import { OwnerCancellationView, OwnerLifecycleEvent, OwnerLifecycleView, OwnerPaymentView, OwnerRefundView,
  OwnerReservationDetail, OwnerReservationPortalApi } from './owner-reservation-api';

const LIFECYCLE_ACTIONS = new Set(['confirm', 'confirmed', 'pending_expired', 'checked_in', 'checked_out', 'cancelled', 'no_show',
  'early_checkout', 'release', 'released', 'extend', 'extended', 'expire', 'expired', 'created', 'revised', 'history_entered']);

@Component({
  selector: 'hg-owner-reservation-detail',
  providers: [PortfolioContext],
  imports: [RouterLink, PageHeader, LoadingSpinner, ErrorState, StatusBadge],
  styleUrl: '../properties/portfolio-page.scss',
  template: `
    <div class="portfolio-page">
      @if (ready()) {
        @if (data(); as reservation) {
          <hg-page-header [title]="reservation.summary.reference" [description]="reservation.summary.propertyName">
            <a class="hg-secondary" [routerLink]="['/owner/reservations']" [queryParams]="query">{{ ctx.label('back') }}</a>
          </hg-page-header>
          <p class="owner-readonly-note" role="note">{{ ctx.label('ownerReservationReadOnly') }}</p>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('overview') }}</h2>
            <dl class="owner-reservation-grid">
              <div><dt>{{ ctx.label('reference') }}</dt><dd><bdi>{{ reservation.summary.reference }}</bdi></dd></div>
              <div><dt>{{ ctx.label('property') }}</dt><dd>{{ reservation.summary.propertyName }}</dd></div>
              <div><dt>{{ ctx.label('source') }}</dt><dd>{{ ctx.label(sourceKey(reservation.summary.source)) }}</dd></div>
              <div><dt>{{ ctx.label('status') }}</dt><dd><hg-status [label]="ctx.label(statusKey(reservation.summary.status))"/></dd></div>
              <div><dt>{{ ctx.label('paymentStatus') }}</dt><dd><hg-status [label]="ctx.label(paymentStatusKey(reservation.summary.paymentStatus))"/></dd></div>
              <div><dt>{{ ctx.label('netAmount') }}</dt><dd>{{ money(reservation.summary.netAmount, reservation.currency) }}</dd></div>
            </dl>
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('stayInformation') }}</h2>
            <dl class="owner-reservation-grid">
              <div><dt>{{ ctx.label('arrival') }}</dt><dd>{{ date(reservation.summary.checkInDate) }}</dd></div>
              <div><dt>{{ ctx.label('departure') }}</dt><dd>{{ date(reservation.summary.checkOutDate) }}</dd></div>
              <div><dt>{{ ctx.label('nightCount') }}</dt><dd>{{ reservation.nightCount }}</dd></div>
              <div><dt>{{ ctx.label('adults') }}</dt><dd>{{ reservation.adults }}</dd></div>
              <div><dt>{{ ctx.label('children') }}</dt><dd>{{ reservation.children }}</dd></div>
              <div><dt>{{ ctx.label('confirmationDate') }}</dt><dd>{{ date(reservation.confirmationDate) }}</dd></div>
              <div><dt>{{ ctx.label('actualCheckIn') }}</dt><dd>{{ dateTime(reservation.actualCheckInAt) }}</dd></div>
              <div><dt>{{ ctx.label('actualCheckOut') }}</dt><dd>{{ dateTime(reservation.actualCheckOutAt) }}</dd></div>
            </dl>
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('propertyInformation') }}</h2>
            <dl class="owner-reservation-grid">
              <div><dt>{{ ctx.label('name') }}</dt><dd>{{ reservation.property.name }}</dd></div>
              <div><dt>{{ ctx.label('reference') }}</dt><dd><bdi>{{ reservation.property.reference }}</bdi></dd></div>
              <div><dt>{{ ctx.label('address') }}</dt><dd>{{ reservation.property.address || ctx.label('unknown') }}</dd></div>
              <div><dt>{{ ctx.label('city') }}</dt><dd>{{ reservation.property.city || ctx.label('unknown') }}</dd></div>
              <div><dt>{{ ctx.label('status') }}</dt><dd>{{ ctx.label(propertyStatusKey(reservation.property.status)) }}</dd></div>
            </dl>
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('financialOverview') }}</h2>
            <p class="owner-readonly-note">{{ ctx.label('ownerShareBeforeChargesNote') }}</p>
            <p class="owner-readonly-note">{{ ctx.label('originalCurrentCashNote') }}</p>
            <h3>{{ ctx.label('originalContractual') }}</h3>
            <dl class="owner-reservation-grid">
              <div><dt>{{ ctx.label('originalGrossAmount') }}</dt><dd>{{ money(reservation.originalGrossAmount, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('originalPlatformFees') }}</dt><dd>{{ money(reservation.originalPlatformFees, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('originalNetPlatformRevenue') }}</dt><dd>{{ money(reservation.originalNetPlatformRevenue, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('commissionRateSnapshot') }}</dt><dd>{{ percent(reservation.commissionRateSnapshot) }}</dd></div>
              <div><dt>{{ ctx.label('originalCommission') }}</dt><dd>{{ money(reservation.originalCommissionAmount, reservation.currency) }}</dd></div>
            </dl>
            <h3>{{ ctx.label('currentEconomics') }}</h3>
            <dl class="owner-reservation-grid">
              <div><dt>{{ ctx.label('currentNetPlatformRevenue') }}</dt><dd>{{ money(financial(reservation).currentNetPlatformRevenue, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('commission') }}</dt><dd>{{ money(financial(reservation).commissionAmount, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('originalCommission') }}</dt><dd>{{ money(financial(reservation).originalCommissionAmount, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('ownerShareBeforeCharges') }}</dt><dd>{{ money(financial(reservation).ownerShareBeforeCharges, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('currentPaymentStatus') }}</dt><dd>{{ ctx.label(paymentStatusKey(financial(reservation).paymentStatus)) }}</dd></div>
              <div><dt>{{ ctx.label('balanceVerified') }}</dt><dd>{{ financial(reservation).balanceVerified ? ctx.label('yes') : ctx.label('no') }}</dd></div>
              @if (financial(reservation).verificationNote; as note) { <div class="wide"><dt>{{ ctx.label('verificationNote') }}</dt><dd>{{ note }}</dd></div> }
            </dl>
            <h3>{{ ctx.label('actualCash') }}</h3>
            <dl class="owner-reservation-grid">
              <div><dt>{{ ctx.label('totalPaymentsReceived') }}</dt><dd>{{ money(financial(reservation).totalPaymentsReceived, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('totalRefundsExecuted') }}</dt><dd>{{ money(financial(reservation).totalRefundsExecuted, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('netCashReceived') }}</dt><dd>{{ money(financial(reservation).netCashReceived, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('currentGuestAmountDue') }}</dt><dd>{{ money(financial(reservation).currentGuestAmountDue, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('outstandingBalance') }}</dt><dd>{{ money(financial(reservation).outstandingBalance, reservation.currency) }}</dd></div>
              <div><dt>{{ ctx.label('refundPayable') }}</dt><dd>{{ money(financial(reservation).refundPayable, reservation.currency) }}</dd></div>
            </dl>
            <p class="owner-readonly-note">{{ ctx.label('notFinalProfitPayout') }}</p>
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('cancellation') }}</h2>
            @if (cancellation(); as cancellation) {
              <dl class="owner-reservation-grid">
                <div><dt>{{ ctx.label('status') }}</dt><dd>{{ ctx.label(statusKey(reservation.summary.status)) }}</dd></div>
                <div><dt>{{ ctx.label('cancelledAt') }}</dt><dd>{{ dateTime(cancellation.cancelledAt) }}</dd></div>
                <div><dt>{{ ctx.label('recordedAt') }}</dt><dd>{{ dateTime(cancellation.recordedAt) }}</dd></div>
                <div><dt>{{ ctx.label('initiator') }}</dt><dd>{{ ctx.label(initiatorKey(cancellation.initiator)) }}</dd></div>
                <div><dt>{{ ctx.label('retainedFee') }}</dt><dd>{{ money(cancellation.retainedFee, reservation.currency) }}</dd></div>
                <div><dt>{{ ctx.label('actualPlatformFees') }}</dt><dd>{{ money(cancellation.actualPlatformFees, reservation.currency) }}</dd></div>
                <div><dt>{{ ctx.label('netCancellationRevenue') }}</dt><dd>{{ money(cancellation.netCancellationRevenue, reservation.currency) }}</dd></div>
                <div><dt>{{ ctx.label('cancellationCommission') }}</dt><dd>{{ money(cancellation.cancellationCommission, reservation.currency) }}</dd></div>
                <div><dt>{{ ctx.label('outstandingBalance') }}</dt><dd>{{ money(cancellation.outstandingBalance, reservation.currency) }}</dd></div>
                <div><dt>{{ ctx.label('refundPayable') }}</dt><dd>{{ money(cancellation.refundPayable, reservation.currency) }}</dd></div>
                <div><dt>{{ ctx.label('availabilityRelease') }}</dt><dd>{{ date(cancellation.availabilityReleasedFrom) }}</dd></div>
              </dl>
            } @else { <p>{{ ctx.label('noCancellation') }}</p> }
            <p class="owner-readonly-note">{{ ctx.label('cancellationNoAutoRefund') }}</p>
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('paymentHistory') }}</h2>
            @if (paymentLoading()) { <hg-loading /> }
            @if (paymentError()) { <p role="alert">{{ ctx.label('error') }} <button type="button" class="hg-secondary" (click)="loadPayments()">{{ ctx.label('retry') }}</button></p> }
            @if (paymentHistory(); as payments) {
              <p class="owner-readonly-note">{{ ctx.label('page') }} {{ payments.pageNumber }} · {{ payments.total }}</p>
              <div class="owner-history-table">
                @for (payment of payments.items; track payment.id) {
                  <article class="owner-history-item">
                    <dl class="owner-reservation-grid">
                      <div><dt>{{ ctx.label('amount') }}</dt><dd>{{ money(payment.amount, payment.currency) }}</dd></div>
                      <div><dt>{{ ctx.label('currency') }}</dt><dd>{{ payment.currency }}</dd></div>
                      <div><dt>{{ ctx.label('paidOn') }}</dt><dd>{{ date(payment.paidOn) }}</dd></div>
                      <div><dt>{{ ctx.label('recordedAt') }}</dt><dd>{{ dateTime(payment.recordedAt) }}</dd></div>
                      <div><dt>{{ ctx.label('method') }}</dt><dd>{{ ctx.label(methodKey(payment.method)) }}</dd></div>
                      <div><dt>{{ ctx.label('receiver') }}</dt><dd>{{ ctx.label(holderKey(payment.receiver)) }}</dd></div>
                      <div><dt>{{ ctx.label('status') }}</dt><dd>{{ ctx.label(payment.isReversed ? 'reversed' : 'active') }}</dd></div>
                      @if (payment.reversesPaymentId || payment.replacedByPaymentId) { <div><dt>{{ ctx.label('replacementRecorded') }}</dt><dd>{{ ctx.label('reversalRecorded') }}</dd></div> }
                    </dl>
                    @if (payment.hasEvidence) {
                      <button type="button" class="hg-secondary" [disabled]="evidenceBusy() === evidenceKey('payment', payment.id)" (click)="downloadPaymentEvidence(payment)">
                        {{ ctx.label(evidenceBusy() === evidenceKey('payment', payment.id) ? 'evidenceLoading' : 'downloadEvidence') }}
                      </button>
                    }
                  </article>
                } @empty { <p>{{ ctx.label('noPayments') }}</p> }
              </div>
              <nav class="owner-reservation-grid">
                <button type="button" class="hg-secondary" [disabled]="payments.pageNumber <= 1" (click)="changePaymentPage(-1)">{{ ctx.label('previous') }}</button>
                <button type="button" class="hg-secondary" [disabled]="payments.pageNumber * payments.pageSize >= payments.total" (click)="changePaymentPage(1)">{{ ctx.label('next') }}</button>
              </nav>
            } @else if (!paymentLoading() && !paymentError()) { <p>{{ ctx.label('noPayments') }}</p> }
            @if (evidenceError()) { <p role="alert">{{ ctx.label('evidenceError') }}</p> }
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('refundHistory') }}</h2>
            @if (refundLoading()) { <hg-loading /> }
            @if (refundError()) { <p role="alert">{{ ctx.label('error') }} <button type="button" class="hg-secondary" (click)="loadRefunds()">{{ ctx.label('retry') }}</button></p> }
            @if (refundHistory(); as refunds) {
              <p class="owner-readonly-note">{{ ctx.label('page') }} {{ refunds.pageNumber }} · {{ refunds.total }}</p>
              <div class="owner-history-table">
                @for (refund of refunds.items; track refund.id) {
                  <article class="owner-history-item">
                    <dl class="owner-reservation-grid">
                      <div><dt>{{ ctx.label('amount') }}</dt><dd>{{ money(refund.amount, refund.currency) }}</dd></div>
                      <div><dt>{{ ctx.label('currency') }}</dt><dd>{{ refund.currency }}</dd></div>
                      <div><dt>{{ ctx.label('refundedOn') }}</dt><dd>{{ date(refund.refundedOn) }}</dd></div>
                      <div><dt>{{ ctx.label('recordedAt') }}</dt><dd>{{ dateTime(refund.recordedAt) }}</dd></div>
                      <div><dt>{{ ctx.label('method') }}</dt><dd>{{ ctx.label(methodKey(refund.method)) }}</dd></div>
                      <div><dt>{{ ctx.label('payer') }}</dt><dd>{{ ctx.label(holderKey(refund.payer)) }}</dd></div>
                      <div><dt>{{ ctx.label('status') }}</dt><dd>{{ ctx.label(refund.isReversed ? 'reversed' : 'active') }}</dd></div>
                      @if (refund.reversedByRefundId) { <div><dt>{{ ctx.label('reversedByRefund') }}</dt><dd>{{ ctx.label('reversalRecorded') }}</dd></div> }
                    </dl>
                    @if (refund.hasEvidence) {
                      <button type="button" class="hg-secondary" [disabled]="evidenceBusy() === evidenceKey('refund', refund.id)" (click)="downloadRefundEvidence(refund)">
                        {{ ctx.label(evidenceBusy() === evidenceKey('refund', refund.id) ? 'evidenceLoading' : 'downloadEvidence') }}
                      </button>
                    }
                  </article>
                } @empty { <p>{{ ctx.label('noRefunds') }}</p> }
              </div>
              <nav class="owner-reservation-grid">
                <button type="button" class="hg-secondary" [disabled]="refunds.pageNumber <= 1" (click)="changeRefundPage(-1)">{{ ctx.label('previous') }}</button>
                <button type="button" class="hg-secondary" [disabled]="refunds.pageNumber * refunds.pageSize >= refunds.total" (click)="changeRefundPage(1)">{{ ctx.label('next') }}</button>
              </nav>
            } @else if (!refundLoading() && !refundError()) { <p>{{ ctx.label('noRefunds') }}</p> }
            @if (evidenceError()) { <p role="alert">{{ ctx.label('evidenceError') }}</p> }
          </section>
          <section class="dashboard-panel owner-reservation-section">
            <h2>{{ ctx.label('lifecycle') }}</h2>
            @if (lifecycle(); as current) {
              <dl class="owner-reservation-grid">
                <div><dt>{{ ctx.label('status') }}</dt><dd>{{ ctx.label(statusKey(current.status)) }}</dd></div>
                <div><dt>{{ ctx.label('businessDate') }}</dt><dd>{{ date(current.businessDate) }}</dd></div>
                <div><dt>{{ ctx.label('confirmationDate') }}</dt><dd>{{ date(current.confirmationDate) }}</dd></div>
                <div><dt>{{ ctx.label('confirmedAt') }}</dt><dd>{{ dateTime(current.confirmedAt) }}</dd></div>
                <div><dt>{{ ctx.label('actualCheckIn') }}</dt><dd>{{ dateTime(current.actualCheckInAt) }}</dd></div>
                <div><dt>{{ ctx.label('actualCheckOut') }}</dt><dd>{{ dateTime(current.actualCheckOutAt) }}</dd></div>
                <div><dt>{{ ctx.label('availabilityRelease') }}</dt><dd>{{ date(current.availabilityReleasedFrom) }}</dd></div>
                <div><dt>{{ ctx.label('availabilityReleasedAt') }}</dt><dd>{{ dateTime(current.availabilityReleasedAt) }}</dd></div>
              </dl>
            }
            <h3>{{ ctx.label('lifecycleHistory') }}</h3>
            @if (history().length) {
              <ol class="owner-lifecycle-timeline">
                @for (event of history(); track event.id) {
                  <li>
                    <strong>{{ event.action ? ctx.label(actionKey(event.action)) : ctx.label('lifecycleTransition') }}</strong>
                    <span>{{ ctx.label(statusKey(event.previousStatus)) }} → {{ ctx.label(statusKey(event.status)) }}</span>
                    <time>{{ dateTime(event.recordedAt) }}</time>
                    @if (event.effectiveAt; as effective) { <span>{{ ctx.label('effectiveAt') }}: {{ dateTime(effective) }}</span> }
                    @if (event.releasedFrom; as released) { <span>{{ ctx.label('availabilityRelease') }}: {{ date(released) }}</span> }
                  </li>
                }
              </ol>
            } @else { <p>{{ ctx.label('noLifecycleHistory') }}</p> }
          </section>
        } @else if (problem(); as error) { <hg-error-state [message]="ctx.label(error)" (retry)="reload()"/> }
        @else { <hg-loading/> }
      } @else if (problem(); as error) { <hg-error-state [message]="ctx.label(error)" [retryable]="false"/> }
      @else { <hg-loading/> }
    </div>`,
  styles: [`.owner-reservation-section { margin-block-end: 1rem; } .owner-reservation-grid { display: grid; grid-template-columns: repeat(auto-fit,minmax(14rem,1fr)); gap: .75rem; }
    .owner-reservation-grid div { min-width: 0; } .owner-reservation-grid dt { font-size: .8rem; opacity: .75; } .owner-reservation-grid dd { margin: .15rem 0 0; overflow-wrap: anywhere; }
    .owner-readonly-note { opacity: .8; } .owner-lifecycle-timeline { display: grid; gap: .75rem; padding-inline-start: 1.25rem; } .owner-lifecycle-timeline li { display: grid; gap: .2rem; }
    .owner-history-table { display: grid; gap: .75rem; margin-block: 1rem; } .owner-history-item { display: grid; gap: .75rem; padding: .75rem; border: 1px solid var(--hg-border, #d8d8d8); border-radius: .5rem; }`],
})

export class OwnerReservationDetailPage extends PortfolioPage {
  protected readonly canManage = false;
  protected readonly data = signal<OwnerReservationDetail | null>(null);
  protected readonly lifecycle = signal<OwnerLifecycleView | null>(null);
  protected readonly history = signal<OwnerLifecycleEvent[]>([]);
  protected readonly financialSummary = signal<FinancialSummaryView | null>(null);
  protected readonly cancellation = signal<OwnerCancellationView | null>(null);
  protected readonly paymentHistory = signal<Page<OwnerPaymentView> | null>(null);
  protected readonly refundHistory = signal<Page<OwnerRefundView> | null>(null);
  protected readonly paymentPage = signal(1);
  protected readonly refundPage = signal(1);
  protected readonly paymentLoading = signal(false);
  protected readonly refundLoading = signal(false);
  protected readonly paymentError = signal(false);
  protected readonly refundError = signal(false);
  protected readonly evidenceBusy = signal('');
  protected readonly evidenceError = signal(false);
  private readonly reservations = inject(OwnerReservationPortalApi);
  private readonly auth = inject(AuthService);
  private readonly document = inject(DOCUMENT);
  private generation = 0;
  private paymentLoadVersion = 0;
  private refundLoadVersion = 0;
  private readonly id = toSignal(this.route.paramMap.pipe(map(parameters => parameters.get('id') ?? '')), { initialValue: '' });

  constructor() {
    super();
    effect(() => {
      const organization = this.ctx.organization();
      const user = this.auth.user();
      const id = this.id();
      this.ready();
      if (!organization || !user || !id) { untracked(() => this.clearPrivate()); return; }
      untracked(() => { this.clearPrivate(); void this.load(); });
    });
    void this.start(() => this.load());
  }

  protected reload(): void { this.clearPrivate(); void this.load(); }
  protected financial(reservation: OwnerReservationDetail): FinancialSummaryView { return this.financialSummary() ?? reservation.financial; }
  protected money(value: number | null, currency: string): string {
    if (value === null || value === undefined) return this.ctx.label('unknown');
    return new Intl.NumberFormat(this.ctx.locale, { style: 'currency', currency }).format(value);
  }
  protected percent(value: number | null): string {
    if (value === null || value === undefined) return this.ctx.label('unknown');
    return new Intl.NumberFormat(this.ctx.locale, { style: 'percent', maximumFractionDigits: 2 }).format(value / 100);
  }
  protected date(value: string | null): string { return this.formatDate(value, false); }
  protected dateTime(value: string | null): string { return this.formatDate(value, true); }
  protected sourceKey(source: number): string { return ['airbnb', 'booking', 'direct'][source] ?? 'unknown'; }
  protected statusKey(status: number): string { return ['pending', 'confirmed', 'checkedIn', 'checkedOut', 'cancelled', 'noShow'][status] ?? 'unknown'; }
  protected paymentStatusKey(status: number): string { return ['unpaid', 'partiallyPaid', 'paid', 'partiallyRefunded', 'refunded'][status] ?? 'unknown'; }
  protected methodKey(method: number): string { return paymentMethodKey(method); }
  protected holderKey(holder: number): string { return settlementPartyKey(holder); }
  protected propertyStatusKey(status: number): string { return ['active', 'inactive', 'archived'][status] ?? 'unknown'; }
  protected initiatorKey(status: number): string { return ['guest', 'manager', 'owner', 'platform', 'other'][status] ?? 'unknown'; }
  protected actionKey(action: string): string {
    const key = action.replace(/-/g, '_');
    return LIFECYCLE_ACTIONS.has(key) ? 'lifecycle_' + key : 'lifecycleTransition';
  }

  private async load(): Promise<void> {
    const organization = this.organization;
    const id = this.id();
    if (!organization || !id) { this.clearPrivate(); return; }
    const generation = ++this.generation;
    this.problem.set(''); this.message.set('');
    this.paymentPage.set(1); this.refundPage.set(1); this.paymentHistory.set(null); this.refundHistory.set(null);
    this.financialSummary.set(null); this.cancellation.set(null);
    try {
      const [reservation, lifecycle, history, summary, cancellation] = await Promise.all([
        firstValueFrom(this.reservations.detail(organization, id)),
        firstValueFrom(this.reservations.lifecycle(organization, id)),
        firstValueFrom(this.reservations.lifecycleHistory(organization, id, 1, 50)),
        firstValueFrom(this.reservations.financialSummary(organization, id)),
        firstValueFrom(this.reservations.cancellation(organization, id)),
        this.loadPayments(), this.loadRefunds(),
      ]);
      if (generation !== this.generation || organization !== this.organization || id !== this.id()) return;
      this.data.set(reservation); this.lifecycle.set(lifecycle); this.history.set(history.items);
      this.financialSummary.set(summary); this.cancellation.set(cancellation);
    } catch {
      if (generation === this.generation) { this.clearPrivate(); this.problem.set('error'); }
    }
  }

  protected async changePaymentPage(delta: number): Promise<void> {
    this.paymentPage.update(value => Math.max(1, value + delta)); await this.loadPayments();
  }
  protected async changeRefundPage(delta: number): Promise<void> { this.refundPage.update(value => Math.max(1, value + delta)); await this.loadRefunds(); }

  protected async loadPayments(): Promise<void> {
    const organization = this.organization; const id = this.id(); const page = this.paymentPage(); const generation = this.generation;
    if (!organization || !id) return;
    const version = ++this.paymentLoadVersion; this.paymentHistory.set(null); this.paymentLoading.set(true); this.paymentError.set(false);
    try {
      const result = await firstValueFrom(this.reservations.payments(organization, id, page, 20));
      if (version !== this.paymentLoadVersion || generation !== this.generation || organization !== this.organization || id !== this.id()) return;
      this.paymentHistory.set(result); this.paymentPage.set(result.pageNumber || page);
    } catch {
      if (version === this.paymentLoadVersion && generation === this.generation) { this.paymentHistory.set(null); this.paymentError.set(true); }
    } finally { if (version === this.paymentLoadVersion && generation === this.generation) this.paymentLoading.set(false); }
  }

  protected async loadRefunds(): Promise<void> {
    const organization = this.organization; const id = this.id(); const page = this.refundPage(); const generation = this.generation;
    if (!organization || !id) return;
    const version = ++this.refundLoadVersion; this.refundHistory.set(null); this.refundLoading.set(true); this.refundError.set(false);
    try {
      const result = await firstValueFrom(this.reservations.refunds(organization, id, page, 20));
      if (version !== this.refundLoadVersion || generation !== this.generation || organization !== this.organization || id !== this.id()) return;
      this.refundHistory.set(result); this.refundPage.set(result.pageNumber || page);
    } catch {
      if (version === this.refundLoadVersion && generation === this.generation) { this.refundHistory.set(null); this.refundError.set(true); }
    } finally { if (version === this.refundLoadVersion && generation === this.generation) this.refundLoading.set(false); }
  }

  protected async downloadPaymentEvidence(payment: OwnerPaymentView): Promise<void> {
    const organization = this.organization; const reservationId = this.id(); const paymentId = payment.id; const generation = this.generation;
    if (!organization || !reservationId || !paymentId || !payment.hasEvidence) return;
    this.evidenceBusy.set(this.evidenceKey('payment', paymentId)); this.evidenceError.set(false);
    try {
      const blob = await firstValueFrom(this.reservations.paymentEvidence(organization, reservationId, paymentId));
      if (generation !== this.generation || organization !== this.organization || reservationId !== this.id()) return;
      this.downloadBlob(blob, 'payment-evidence.pdf');
    } catch { if (generation === this.generation) this.evidenceError.set(true); }
    finally { if (generation === this.generation) this.evidenceBusy.set(''); }
  }

  protected async downloadRefundEvidence(refund: OwnerRefundView): Promise<void> {
    const organization = this.organization; const reservationId = this.id(); const refundId = refund.id; const generation = this.generation;
    if (!organization || !reservationId || !refundId || !refund.hasEvidence) return;
    this.evidenceBusy.set(this.evidenceKey('refund', refundId)); this.evidenceError.set(false);
    try {
      const blob = await firstValueFrom(this.reservations.refundEvidence(organization, reservationId, refundId));
      if (generation !== this.generation || organization !== this.organization || reservationId !== this.id()) return;
      this.downloadBlob(blob, 'refund-evidence.pdf');
    } catch { if (generation === this.generation) this.evidenceError.set(true); }
    finally { if (generation === this.generation) this.evidenceBusy.set(''); }
  }

  protected evidenceKey(kind: 'payment' | 'refund', id: string): string { return kind + ':' + id; }

  private downloadBlob(blob: Blob, filename: string): void {
    const objectUrl = URL.createObjectURL(blob); const link = this.document.createElement('a');
    link.href = objectUrl; link.download = filename; link.rel = 'noopener'; link.style.display = 'none';
    try { this.document.body?.appendChild(link); link.click(); }
    finally { link.remove(); URL.revokeObjectURL(objectUrl); }
  }

  private clearPrivate(): void {
    this.generation++; this.paymentLoadVersion++; this.refundLoadVersion++;
    this.data.set(null); this.lifecycle.set(null); this.history.set([]); this.problem.set(''); this.message.set('');
    this.financialSummary.set(null); this.cancellation.set(null); this.paymentHistory.set(null); this.refundHistory.set(null);
    this.paymentPage.set(1); this.refundPage.set(1); this.paymentLoading.set(false); this.refundLoading.set(false);
    this.paymentError.set(false); this.refundError.set(false); this.evidenceBusy.set(''); this.evidenceError.set(false);
  }

  private formatDate(value: string | null, withTime: boolean): string {
    if (!value) return this.ctx.label('unknown');
    const date = new Date(value.includes('T') || value.includes(' ') ? value : value + 'T00:00:00');
    if (Number.isNaN(date.getTime())) return this.ctx.label('unknown');
    return new Intl.DateTimeFormat(this.ctx.locale, withTime ? { dateStyle: 'medium', timeStyle: 'short' } : { dateStyle: 'medium' }).format(date);
  }
}
