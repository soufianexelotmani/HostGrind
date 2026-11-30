import { Component, inject, input, output } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { Preferences } from '../../core/config/preferences';
import { paymentText } from './payment-copy';
import { PaymentView } from './payment-models';

@Component({
  selector: 'hg-payment-evidence-actions',
  imports: [TranslocoPipe],
  styles: [`:host { display: grid; gap: .5rem; } .actions { display: flex; flex-wrap: wrap; gap: .5rem; }`],
  template: `
    <div class="actions">
      @if (!payment().evidenceFileId) {
        <label class="hg-field">{{ text('upload') }}
          <input type="file" accept="application/pdf,.pdf" [disabled]="busy()" (change)="select($event)"></label>
      }
      @if (payment().evidenceFileId) {
        <button type="button" class="hg-secondary" [disabled]="busy()" (click)="download.emit()">{{ text('downloadEvidence') }}</button>
      } @else { <span>{{ text('noEvidence') }}</span> }
    </div>
    <p class="hint">{{ text('fileType') }} · {{ text('maxSize') }}</p>
    @if (busy()) { <p role="status">{{ 'ui.loading' | transloco }}</p> }
    @if (progress() > 0 && progress() < 100) {
      <progress [value]="progress()" max="100" [attr.aria-label]="text('upload')"></progress>
    }`,
})
export class PaymentEvidenceActions {
  readonly payment = input.required<PaymentView>();
  readonly busy = input(false);
  readonly progress = input(0);
  readonly selected = output<File>();
  readonly download = output<void>();
  private readonly prefs = inject(Preferences);

  protected text(key: string): string { return paymentText(this.prefs.language(), key); }
  protected select(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0];
    if (file) this.selected.emit(file);
  }
}
