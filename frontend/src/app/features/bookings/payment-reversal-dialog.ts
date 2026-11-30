import { Component, inject, input, output } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { Preferences } from '../../core/config/preferences';
import { FormField } from '../../shared/components/form-elements';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { holderKey, methodKey, PaymentView } from './payment-models';

@Component({
  selector: 'hg-payment-reversal-dialog',
  imports: [ReactiveFormsModule, TranslocoPipe, FormField],
  styles: [`:host { display: block; } form { display: grid; gap: .75rem; } .hint { font-size: .9rem; color: var(--muted-text); }`],
  template: `
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <section class="dashboard-panel" [attr.aria-label]="text('originalPayment')">
        <p><bdi>{{ money(payment().amount) }}</bdi> · {{ text(methodKey(payment().method)) }} · {{ text(holderKey(payment().receiver)) }}</p>
        <p>{{ date(payment().paidOn) }} · {{ payment().reference || '—' }}</p>
      </section>
      <p class="hint">{{ text('reversalExplanation') }}</p>
      <p><strong>{{ text('notRefund') }}</strong></p>
      <hg-form-field controlId="reversal-reason" [label]="text('reason')">
        <textarea id="reversal-reason" formControlName="reason" required></textarea>
      </hg-form-field>
      <label><input type="checkbox" formControlName="confirm"> {{ text('reversalConfirm') }}</label>
      <div class="actions">
        <button type="button" class="hg-secondary" (click)="cancelled.emit()">{{ 'ui.cancel' | transloco }}</button>
        <button type="submit" class="portfolio-button" [disabled]="busy()">{{ text('reversePayment') }}</button>
      </div>
    </form>`,
})
export class PaymentReversalDialog {
  readonly payment = input.required<PaymentView>();
  readonly busy = input(false);
  readonly confirmed = output<string>();
  readonly cancelled = output<void>();
  private readonly fb = inject(FormBuilder);
  private readonly prefs = inject(Preferences);

  protected readonly form = this.fb.nonNullable.group({
    reason: this.fb.nonNullable.control('', Validators.required),
    confirm: this.fb.nonNullable.control(false, Validators.requiredTrue),
  });

  protected text(key: string): string { return paymentText(this.prefs.language(), key); }
  protected money(value: number): string { return formatMoney(value, this.prefs.locale()) ?? this.text('unknown'); }
  protected methodKey(method: number): string { return methodKey(method); }
  protected holderKey(holder: number): string { return holderKey(holder); }
  protected date(day: string): string {
    return new Intl.DateTimeFormat(this.prefs.locale(), { dateStyle: 'medium', timeZone: 'UTC' })
      .format(new Date(day.slice(0, 10) + 'T00:00:00Z'));
  }
  protected submit(): void {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.confirmed.emit(this.form.controls.reason.value.trim());
  }
}
