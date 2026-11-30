import { Component, inject, input, output } from '@angular/core';
import { Preferences } from '../../core/config/preferences';
import { EmptyState } from '../../shared/components/page-elements';
import { ErrorState, SkeletonLoader } from '../../shared/components/feedback';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { holderKey, methodKey } from './payment-models';
import { refundText } from './refund-copy';
import { RefundView } from './refund-models';

@Component({
  selector: 'hg-refund-history',
  imports: [EmptyState, ErrorState, SkeletonLoader],
  styles: [`
    :host { display: block; }
    .history-table { width: 100%; border-collapse: collapse; }
    .history-table th, .history-table td { padding: .5rem; border-block-end: 1px solid var(--control-border); text-align: start; }
    .actions { display: flex; flex-wrap: wrap; gap: .35rem; }
    .card { border: 1px solid var(--control-border); border-radius: .6rem; padding: .75rem; margin-block-end: .6rem; }
    @media (max-width: 768px) { .history-scroll { display: none; } .cards { display: block; } }
    @media (min-width: 769px) { .cards { display: none; } }
  `],
  template: `
    <section class="dashboard-panel grid gap-3" [attr.aria-label]="rt('refundHistory')">
      <h3>{{ rt('refundHistory') }}</h3>
      @if (loading()) { <hg-skeleton [rows]="[1, 2]"/> }
      @else if (error()) { <hg-error-state (retry)="retry.emit()"/> }
      @else if (!refunds().length) { <hg-empty-state [title]="rt('empty')"/> }
      @else {
        <div class="history-scroll" role="region" tabindex="0">
          <table class="history-table">
            <thead><tr>
              <th scope="col">{{ rt('amount') }}</th><th scope="col">{{ rt('method') }}</th>
              <th scope="col">{{ rt('payer') }}</th><th scope="col">{{ rt('refundedOn') }}</th>
              <th scope="col">{{ rt('reason') }}</th><th scope="col">{{ rt('linkedPayment') }}</th>
              <th scope="col">{{ rt('evidence') }}</th>@if (canManage()) { <th scope="col">{{ rt('paymentStatus') }}</th> }
            </tr></thead>
            <tbody>
              @for (refund of refunds(); track refund.id) {
                <tr>
                  <td><bdi>{{ money(refund.amount) }}</bdi></td>
                  <td>{{ text(methodKey(refund.method)) }}</td>
                  <td>{{ text(holderKey(refund.payer)) }}</td>
                  <td><time [attr.datetime]="refund.refundedOn">{{ date(refund.refundedOn) }}</time></td>
                  <td>{{ refund.reason }}{{ refund.reference ? ' · ' + refund.reference : '' }}</td>
                  <td>{{ refund.reversedByRefundId ? short(refund.reversedByRefundId) : rt('noLink') }}</td>
                  <td>
                    @if (refund.evidenceFileId) {
                      <button type="button" class="hg-secondary" [attr.aria-label]="rt('downloadEvidence') + ' ' + short(refund.id)"
                        (click)="download.emit(refund)">{{ rt('downloadEvidence') }}</button>
                    } @else {
                      {{ rt('noEvidence') }}
                      @if (canManage() && !refund.isReversed) {
                        <button type="button" class="hg-secondary" [attr.aria-label]="rt('attachEvidence') + ' ' + short(refund.id)"
                          (click)="attachEvidence.emit(refund)">{{ rt('attachEvidence') }}</button>
                      }
                    }
                  </td>
                  @if (canManage()) {
                    <td><span class="hg-status" [attr.data-tone]="refund.isReversed ? 'muted' : 'success'">
                      {{ refund.isReversed ? rt('closed') : text('paid') }}</span></td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
        <div class="cards">
          @for (refund of refunds(); track refund.id) {
            <article class="card">
              <p><bdi>{{ money(refund.amount) }}</bdi> · {{ text(methodKey(refund.method)) }} · {{ text(holderKey(refund.payer)) }}</p>
              <p>{{ date(refund.refundedOn) }} · {{ refund.reason }}</p>
              @if (refund.evidenceFileId) {
                <button type="button" class="hg-secondary" (click)="download.emit(refund)">{{ rt('downloadEvidence') }}</button>
              } @else if (canManage() && !refund.isReversed) {
                <button type="button" class="hg-secondary" (click)="attachEvidence.emit(refund)">{{ rt('attachEvidence') }}</button>
              }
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
export class RefundHistory {
  readonly refunds = input<readonly RefundView[]>([]);
  readonly loading = input(false);
  readonly error = input('');
  readonly canManage = input(false);
  readonly page = input(1);
  readonly hasMore = input(false);
  readonly retry = output<void>();
  readonly next = output<void>();
  readonly previous = output<void>();
  readonly attachEvidence = output<RefundView>();
  readonly download = output<RefundView>();
  private readonly prefs = inject(Preferences);

  protected rt(key: string): string { return refundText(this.prefs.language(), key); }
  protected text(key: string): string { return paymentText(this.prefs.language(), key); }
  protected methodKey(method: number): string { return methodKey(method); }
  protected holderKey(holder: number): string { return holderKey(holder); }
  protected money(value: number): string { return formatMoney(value, this.prefs.locale()) ?? this.text('unknown'); }
  protected short(id: string): string { return id.slice(0, 8); }
  protected pageLabel(): string {
    return this.text('page').replace('{{page}}', `${this.page()}`).replace('{{total}}', `${this.hasMore() ? this.page() + 1 : this.page()}`);
  }
  protected date(day: string): string {
    return new Intl.DateTimeFormat(this.prefs.locale(), { dateStyle: 'medium', timeZone: 'UTC' })
      .format(new Date(day.slice(0, 10) + 'T00:00:00Z'));
  }
}
