import { Component, inject, input, output } from '@angular/core';
import { Preferences } from '../../core/config/preferences';
import { EmptyState } from '../../shared/components/page-elements';
import { ErrorState, SkeletonLoader } from '../../shared/components/feedback';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { holderKey, methodKey, PaymentView } from './payment-models';


@Component({
  selector: 'hg-payment-history',
  imports: [EmptyState, ErrorState, SkeletonLoader],
  styles: [`
    :host { display: block; }
    .history-table { width: 100%; border-collapse: collapse; }
    .history-table th, .history-table td { padding: .5rem; border-block-end: 1px solid var(--control-border); text-align: start; }
    .history-cards { display: none; }
    .history-card { border: 1px solid var(--control-border); border-radius: .6rem; padding: .75rem; margin-block-end: .6rem; }
    .history-actions { display: flex; flex-wrap: wrap; gap: .35rem; }
    @media (max-width: 768px) {
      .history-scroll { display: none; }
      .history-cards { display: block; }
    }
  `],
  template: `
    <section class="dashboard-panel grid gap-3" [attr.aria-label]="text('history')">
      <h3>{{ text('history') }}</h3>
      @if (loading()) { <hg-skeleton [rows]="[1, 2, 3]"/> }
      @else if (error()) { <hg-error-state (retry)="retry.emit()"/> }
      @else if (!payments().length) {
        <hg-empty-state [title]="text('noPayments')"/>
      } @else {
        <div class="history-scroll" role="region" tabindex="0" [attr.aria-label]="text('history')">
          <table class="history-table">
            <thead><tr>
              <th scope="col">{{ text('amount') }}</th>
              <th scope="col">{{ text('method') }}</th>
              <th scope="col">{{ text('holder') }}</th>
              <th scope="col">{{ text('paidOn') }}</th>
              <th scope="col">{{ text('status') }}</th>
              <th scope="col">{{ text('reference') }}</th>
              <th scope="col">{{ text('evidence') }}</th>
              @if (canManage()) { <th scope="col">{{ text('actions') }}</th> }
            </tr></thead>
            <tbody>
              @for (payment of payments(); track payment.id) {
                <tr>
                  <td><bdi>{{ money(payment.amount) }}</bdi></td>
                  <td>{{ text(methodKey(payment.method)) }}</td>
                  <td>{{ text(holderKey(payment.receiver)) }}</td>
                  <td><time [attr.datetime]="payment.paidOn">{{ date(payment.paidOn) }}</time></td>
                  <td>
                    <span class="hg-status" [attr.data-tone]="payment.isReversed ? 'muted' : 'success'">
                      {{ payment.isReversed ? text('reversed') : text('paid') }}</span>
                    @if (payment.replacedByPaymentId) { <span>{{ text('replacedBy') }} {{ short(payment.replacedByPaymentId) }}</span> }
                    @if (payment.reversesPaymentId) { <span>{{ text('replacementOf') }} {{ short(payment.reversesPaymentId) }}</span> }
                  </td>
                  <td>{{ payment.reference || payment.notes || '—' }}</td>
                  <td>{{ payment.evidenceFileId ? text('downloadEvidence') : text('noEvidence') }}</td>
                  @if (canManage()) { <td><div class="history-actions">
                    @if (!payment.isReversed) {
                      <button type="button" class="hg-secondary" [attr.aria-label]="text('correctPayment') + ' ' + short(payment.id)"
                        (click)="correct.emit(payment)">{{ text('correctPayment') }}</button>
                      <button type="button" class="hg-secondary" [attr.aria-label]="text('reversePayment') + ' ' + short(payment.id)"
                        (click)="reverse.emit(payment)">{{ text('reversePayment') }}</button>
                    }
                    @if (!payment.evidenceFileId && !payment.isReversed) {
                      <button type="button" class="hg-secondary" [attr.aria-label]="text('attachEvidence') + ' ' + short(payment.id)"
                        (click)="attachEvidence.emit(payment)">{{ text('attachEvidence') }}</button>
                    }
                    @if (payment.evidenceFileId) {
                      <button type="button" class="hg-secondary" [attr.aria-label]="text('downloadEvidence') + ' ' + short(payment.id)"
                        (click)="downloadEvidence.emit(payment)">{{ text('downloadEvidence') }}</button>
                    }
                  </div></td> }
                </tr>
              }
            </tbody>
          </table>
        </div>
        <div class="history-cards">
          @for (payment of payments(); track payment.id) {
            <article class="history-card">
              <p><bdi>{{ money(payment.amount) }}</bdi> · {{ text(methodKey(payment.method)) }} · {{ text(holderKey(payment.receiver)) }}</p>
              <p>{{ date(payment.paidOn) }} · {{ payment.isReversed ? text('reversed') : text('paid') }}</p>
              @if (payment.reference || payment.notes) { <p>{{ payment.reference || payment.notes }}</p> }
              @if (canManage()) { <div class="history-actions">
                @if (!payment.isReversed) {
                  <button type="button" class="hg-secondary" (click)="correct.emit(payment)">{{ text('correctPayment') }}</button>
                  <button type="button" class="hg-secondary" (click)="reverse.emit(payment)">{{ text('reversePayment') }}</button>
                  @if (!payment.evidenceFileId) {
                    <button type="button" class="hg-secondary" (click)="attachEvidence.emit(payment)">{{ text('attachEvidence') }}</button>
                  }
                }
                @if (payment.evidenceFileId) {
                  <button type="button" class="hg-secondary" (click)="downloadEvidence.emit(payment)">{{ text('downloadEvidence') }}</button>
                }
              </div> }
            </article>
          }
        </div>
        <div class="pagination">
          <button type="button" class="hg-secondary" [disabled]="page() <= 1" (click)="previous.emit()">{{ text('previous') }}</button>
          <span>{{ pageLabel() }}</span>
          <button type="button" class="hg-secondary" [disabled]="!hasMore()" (click)="next.emit()">{{ text('next') }}</button>
        </div>
      }
    </section>`,
})
export class PaymentHistory {
  readonly payments = input<readonly PaymentView[]>([]);
  readonly loading = input(false);
  readonly error = input('');
  readonly canManage = input(false);
  readonly page = input(1);
  readonly hasMore = input(false);
  readonly retry = output<void>();
  readonly next = output<void>();
  readonly previous = output<void>();
  readonly correct = output<PaymentView>();
  readonly reverse = output<PaymentView>();
  readonly attachEvidence = output<PaymentView>();
  readonly downloadEvidence = output<PaymentView>();
  private readonly prefs = inject(Preferences);

  protected text(key: string): string { return paymentText(this.prefs.language(), key); }
  protected pageLabel(): string {
    return this.text('page').replace('{{page}}', `${this.page()}`)
      .replace('{{total}}', `${this.hasMore() ? this.page() + 1 : this.page()}`);
  }
  protected methodKey(method: number): string { return methodKey(method); }
  protected holderKey(holder: number): string { return holderKey(holder); }
  protected money(value: number): string { return formatMoney(value, this.prefs.locale()) ?? this.text('unknown'); }
  protected short(id: string): string { return id.slice(0, 8); }
  protected date(day: string): string {
    return new Intl.DateTimeFormat(this.prefs.locale(), { dateStyle: 'medium', timeZone: 'UTC' })
      .format(new Date(day.slice(0, 10) + 'T00:00:00Z'));
  }
}

