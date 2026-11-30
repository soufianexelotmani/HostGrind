import { Component, inject, input, output } from '@angular/core';
import { Preferences } from '../../core/config/preferences';
import { ErrorState, LoadingSpinner } from '../../shared/components/feedback';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { FinancialSummaryView, statusKey } from './payment-models';

@Component({
  selector: 'hg-payment-summary',
  imports: [LoadingSpinner, ErrorState],
  styles: [`
    :host { display: block; }
    .summary-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(15rem, 1fr)); gap: 1rem; }
    .summary-card { border: 1px solid var(--control-border); border-radius: .6rem; padding: .9rem; background: var(--surface); }
    .summary-card h4 { margin: 0 0 .5rem; font-size: .95rem; }
    .summary-row { display: flex; justify-content: space-between; gap: .75rem; padding: .25rem 0; }
    .summary-row span:first-child { color: var(--muted-text); }
    bdi { white-space: nowrap; }
    @media (max-width: 768px) { .summary-grid { grid-template-columns: 1fr; } }
  `],
  template: `
    <section class="dashboard-panel grid gap-3" [attr.aria-label]="pt('financialSummary')">
      <h3>{{ pt('financialSummary') }}</h3>
      @if (loading()) { <hg-loading/> }
      @else if (error()) { <hg-error-state (retry)="retry.emit()"/> }
      @else if (summary(); as s) {
        <div class="summary-grid">
          <div class="summary-card">
            <h4>{{ pt('originalEconomics') }}</h4>
            <div class="summary-row"><span>{{ pt('originalGross') }}</span><bdi>{{ money(s.originalGrossAmount) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('originalFees') }}</span><bdi>{{ money(s.originalPlatformFees) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('originalNet') }}</span><bdi>{{ money(s.originalNetPlatformRevenue) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('capturedRate') }}</span><bdi>{{ rate(s.commissionRateSnapshot) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('originalCommission') }}</span><bdi>{{ money(s.originalCommissionAmount) }}</bdi></div>
          </div>
          <div class="summary-card">
            <h4>{{ pt('currentEconomics') }}</h4>
            <div class="summary-row"><span>{{ pt('currentNet') }}</span><bdi>{{ money(s.currentNetPlatformRevenue) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('currentCommission') }}</span><bdi>{{ money(s.commissionAmount) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('ownerShare') }}</span><bdi>{{ money(s.ownerShareBeforeCharges) }}</bdi></div>
          </div>
          <div class="summary-card">
            <h4>{{ pt('cashSettlement') }}</h4>
            <div class="summary-row"><span>{{ pt('entitlement') }}</span><bdi>{{ money(s.currentGuestAmountDue) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('effectivePayments') }}</span><bdi>{{ money(s.totalPaymentsReceived) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('effectiveRefunds') }}</span><bdi>{{ money(s.totalRefundsExecuted) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('netCash') }}</span><bdi>{{ money(s.netCashReceived) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('outstanding') }}</span><bdi>{{ money(s.outstandingBalance) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('refundPayable') }}</span><bdi>{{ money(s.refundPayable) }}</bdi></div>
            <div class="summary-row"><span>{{ pt('status') }}</span>
              <span class="hg-status" [attr.data-tone]="tone(s.paymentStatus)">{{ statusLabel(s.paymentStatus) }}</span></div>
            <div class="summary-row"><span>{{ s.balanceVerified ? pt('verified') : pt('unverified') }}</span></div>
            @if (s.verificationNote) { <p>{{ s.verificationNote }}</p> }
          </div>
        </div>
      }
    </section>`,
})
export class PaymentSummary {
  readonly summary = input<FinancialSummaryView | null>(null);
  readonly loading = input(false);
  readonly error = input('');
  readonly retry = output<void>();
  private readonly prefs = inject(Preferences);

  protected pt(key: string): string { return paymentText(this.prefs.language(), key); }
  protected money(value: number | null): string {
    return formatMoney(value, this.prefs.locale()) ?? this.pt('unknown');
  }
  protected rate(value: number | null): string {
    return value === null ? this.pt('unknown') : `${value} %`;
  }
  protected statusLabel(status: number): string { return this.pt(statusKey(status)); }

  protected tone(status: number): 'success' | 'warning' | 'error' | 'info' {
    if (status === 2) return 'success';
    if (status === 3 || status === 4) return 'warning';
    if (status === 0) return 'error';
    return 'info';
  }
}
