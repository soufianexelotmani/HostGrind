import { Component, inject, input } from '@angular/core';
import { Preferences } from '../../core/config/preferences';
import { formatMoney } from '../../shared/utils/formatters';
import { CancellationView } from './cancellation-models';
import { paymentText } from './payment-copy';
import { FinancialSummaryView, statusKey } from './payment-models';
import { refundText } from './refund-copy';

@Component({
  selector: 'hg-refund-summary',
  styles: [`
    :host { display: block; }
    .grid-2 { display: grid; grid-template-columns: repeat(auto-fit, minmax(14rem, 1fr)); gap: .75rem; }
    .row { display: flex; justify-content: space-between; gap: .6rem; padding: .2rem 0; }
    bdi { white-space: nowrap; }
    @media (max-width: 768px) { .grid-2 { grid-template-columns: 1fr; } }
  `],
  template: `
    <section class="dashboard-panel grid gap-2" [attr.aria-label]="rt('refundSummary')">
      <h3>{{ rt('refundSummary') }}</h3>
      @if (summary(); as s) {
        <div class="grid-2">
          <div>
            <div class="row"><span>{{ rt('guestEntitlement') }}</span><bdi>{{ money(s.currentGuestAmountDue) }}</bdi></div>
            <div class="row"><span>{{ rt('effectivePayments') }}</span><bdi>{{ money(s.totalPaymentsReceived) }}</bdi></div>
            <div class="row"><span>{{ rt('effectiveRefunds') }}</span><bdi>{{ money(s.totalRefundsExecuted) }}</bdi></div>
            <div class="row"><span>{{ rt('netCash') }}</span><bdi>{{ money(s.netCashReceived) }}</bdi></div>
          </div>
          <div>
            <div class="row"><span>{{ rt('refundPayable') }}</span><bdi>{{ money(s.refundPayable) }}</bdi></div>
            <div class="row"><span>{{ rt('outstanding') }}</span><bdi>{{ money(s.outstandingBalance) }}</bdi></div>
            <div class="row"><span>{{ rt('paymentStatus') }}</span>
              <span class="hg-status" [attr.data-tone]="tone(s.paymentStatus)">{{ paymentStatus(s.paymentStatus) }}</span></div>
            <div class="row"><span>{{ rt('netRevenue') }}</span><bdi>{{ money(s.currentNetPlatformRevenue) }}</bdi></div>
            <div class="row"><span>{{ rt('commission') }}</span><bdi>{{ money(s.commissionAmount) }}</bdi></div>
            <div class="row"><span>{{ rt('ownerShare') }}</span><bdi>{{ money(s.ownerShareBeforeCharges) }}</bdi></div>
          </div>
          @if (cancellation(); as c) {
            <div>
              <div class="row"><span>{{ rt('retainedFee') }}</span><bdi>{{ money(c.retainedFee) }}</bdi></div>
              <div class="row"><span>{{ rt('platformFees') }}</span><bdi>{{ money(c.actualPlatformFees) }}</bdi></div>
              <div class="row"><span>{{ rt('capturedRate') }}</span><bdi>{{ rate(s.commissionRateSnapshot) }}</bdi></div>
            </div>
          }
        </div>
      }
    </section>`,
})
export class RefundSummary {
  readonly summary = input<FinancialSummaryView | null>(null);
  readonly cancellation = input<CancellationView | null>(null);
  private readonly prefs = inject(Preferences);

  protected rt(key: string): string { return refundText(this.prefs.language(), key); }
  protected money(value: number | null): string {
    return formatMoney(value, this.prefs.locale()) ?? paymentText(this.prefs.language(), 'unknown');
  }
  protected rate(value: number | null): string {
    return value === null ? paymentText(this.prefs.language(), 'unknown') : `${value} %`;
  }
  protected paymentStatus(status: number): string {
    return paymentText(this.prefs.language(), statusKey(status));
  }
  protected tone(status: number): 'success' | 'warning' | 'error' | 'info' {
    if (status === 4) return 'success';
    if (status === 3) return 'warning';
    if (status === 0) return 'error';
    return 'info';
  }
}
