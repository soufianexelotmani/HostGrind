import { Component, inject, input, output } from '@angular/core';
import { Preferences } from '../../core/config/preferences';
import { refundText } from './refund-copy';
import { RefundView } from './refund-models';

@Component({
  selector: 'hg-refund-evidence-actions',
  styles: [`:host { display: grid; gap: .5rem; } .actions { display: flex; flex-wrap: wrap; gap: .5rem; }`],
  template: `
    <div class="actions">
      @if (!refund().evidenceFileId) {
        <label class="hg-field">{{ rt('upload') }}
          <input type="file" accept="application/pdf,.pdf" [disabled]="busy()" (change)="select($event)"></label>
      }
      @if (refund().evidenceFileId) {
        <button type="button" class="hg-secondary" [disabled]="busy()" (click)="download.emit()">{{ rt('downloadEvidence') }}</button>
      } @else { <span>{{ rt('noEvidence') }}</span> }
    </div>
    <p class="hint">{{ rt('fileType') }} · {{ rt('maxSize') }}</p>
    @if (busy()) { <p role="status">{{ rt('loading') }}</p> }`,
})
export class RefundEvidenceActions {
  readonly refund = input.required<RefundView>();
  readonly busy = input(false);
  readonly selected = output<File>();
  readonly download = output<void>();
  private readonly prefs = inject(Preferences);

  protected rt(key: string): string { return refundText(this.prefs.language(), key); }
  protected select(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0];
    if (file) this.selected.emit(file);
  }
}
