import { Component, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Preferences } from '../../core/config/preferences';
import { FormField } from '../../shared/components/form-elements';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { PaymentCorrectionWrite, PaymentMethod, PaymentView, PaymentWrite, SettlementParty } from './payment-models';

@Component({
  selector: 'hg-payment-correction-form',
  imports: [ReactiveFormsModule, FormField],
  styles: [`:host { display: block; } form { display: grid; gap: .75rem; } .hint { font-size: .9rem; color: var(--muted-text); } .field-error { color: var(--error); }`],
  template: `
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <section class="dashboard-panel" [attr.aria-label]="text('originalPayment')">
        <h4>{{ text('originalPayment') }}</h4>
        <p><bdi>{{ money(payment().amount) }}</bdi> · {{ text(methodLabel(payment().method)) }} · {{ text(holderLabel(payment().receiver)) }}</p>
        <p>{{ date(payment().paidOn) }} · {{ payment().reference || payment().notes || '—' }}</p>
      </section>
      <p class="hint">{{ text('consequences') }}</p>
      <hg-form-field controlId="correction-amount" [label]="text('amount')">
        <input id="correction-amount" type="number" min="0.01" step="0.01" formControlName="amount" required>
      </hg-form-field>
      <hg-form-field controlId="correction-method" [label]="text('method')">
        <select id="correction-method" formControlName="method" required>
          <option value="0">{{ text('cash') }}</option><option value="1">{{ text('bankTransfer') }}</option>
          <option value="2">{{ text('card') }}</option><option value="3">{{ text('other') }}</option>
          <option value="4">{{ text('platformPayout') }}</option>
        </select>
      </hg-form-field>
      @if (platform()) {
        <hg-form-field controlId="correction-intent" [label]="text('intent')">
          <select id="correction-intent" formControlName="intent" required>
            <option value="-1">{{ text('selectIntent') }}</option>
            <option value="0">{{ text('newGuestReceipt') }}</option>
            <option value="1">{{ text('existingFundsTransfer') }}</option>
          </select>
        </hg-form-field>
        <p class="hint">{{ text('transferExplanation') }}</p>
      }
      <hg-form-field controlId="correction-holder" [label]="text('holder')">
        <select id="correction-holder" formControlName="receiver" required>
          <option value="0">{{ text('manager') }}</option><option value="1">{{ text('owner') }}</option>
          <option value="3">{{ text('platform') }}</option>
        </select>
      </hg-form-field>
      <hg-form-field controlId="correction-date" [label]="text('paidOn')">
        <input id="correction-date" type="date" formControlName="paidOn" required>
      </hg-form-field>
      <hg-form-field controlId="correction-reference" [label]="text('reference')">
        <input id="correction-reference" formControlName="reference">
      </hg-form-field>
      <hg-form-field controlId="correction-notes" [label]="text('notes')">
        <textarea id="correction-notes" formControlName="notes"></textarea>
      </hg-form-field>
      <hg-form-field controlId="correction-reason" [label]="text('reason')">
        <textarea id="correction-reason" formControlName="reason" required></textarea>
      </hg-form-field>
      @if (localError()) { <p class="field-error" role="alert">{{ localError() }}</p> }
      <button type="submit" class="portfolio-button" [disabled]="busy()">{{ text('correctPayment') }}</button>
    </form>`,
})
export class PaymentCorrectionForm {
  readonly payment = input.required<PaymentView>();
  readonly busy = input(false);
  readonly submitted = output<PaymentCorrectionWrite>();
  private readonly fb = inject(FormBuilder);
  private readonly prefs = inject(Preferences);
  protected readonly localError = signal('');

  protected readonly form = this.fb.nonNullable.group({
    amount: this.fb.nonNullable.control(0, [Validators.required, Validators.min(0.01), Validators.pattern(/^\d+(\.\d{1,2})?$/)]),
    method: this.fb.nonNullable.control<number>(PaymentMethod.Cash, Validators.required),
    receiver: this.fb.nonNullable.control<number>(SettlementParty.Manager, Validators.required),
    paidOn: this.fb.nonNullable.control('', Validators.required),
    reference: this.fb.nonNullable.control(''),
    notes: this.fb.nonNullable.control(''),
    intent: this.fb.nonNullable.control(-1),
    reason: this.fb.nonNullable.control('', Validators.required),
  });

  ngOnInit(): void {
    // The replacement defaults to the recorded values; the user changes only what the approved contract supports.
    const original = this.payment();
    this.form.patchValue({
      amount: original.amount, method: original.method, receiver: original.receiver, paidOn: original.paidOn,
      reference: original.reference ?? '', notes: original.notes ?? '',
      intent: original.method === PaymentMethod.PlatformPayout ? 0 : -1,
    });
  }

  protected text(key: string): string { return paymentText(this.prefs.language(), key); }
  protected money(value: number): string { return formatMoney(value, this.prefs.locale()) ?? this.text('unknown'); }
  protected platform(): boolean { return Number(this.form.controls.method.value) === PaymentMethod.PlatformPayout; }
  protected methodLabel(method: number): string {
    return ({ 0: 'cash', 1: 'bankTransfer', 2: 'card', 3: 'other', 4: 'platformPayout' } as Record<number, string>)[method] ?? 'unknown';
  }
  protected holderLabel(holder: number): string {
    return ({ 0: 'manager', 1: 'owner', 3: 'platform' } as Record<number, string>)[holder] ?? 'unknown';
  }
  protected date(day: string): string {
    return new Intl.DateTimeFormat(this.prefs.locale(), { dateStyle: 'medium', timeZone: 'UTC' })
      .format(new Date(day.slice(0, 10) + 'T00:00:00Z'));
  }

  protected submit(): void {
    this.localError.set('');
    if (this.form.invalid) { this.form.markAllAsTouched(); this.localError.set(this.text('invalid')); return; }
    const value = this.form.getRawValue();
    const method = Number(value.method);
    const intent = Number(value.intent);
    if (method === PaymentMethod.PlatformPayout && intent < 0) {
      this.localError.set(this.text('payment_intent_required'));
      return;
    }
    if (method === PaymentMethod.PlatformPayout && intent === 1) {
      this.localError.set(this.text('financial_transfer_not_supported'));
      return;
    }
    const replacement: PaymentWrite = {
      amount: value.amount, currency: 'MAD', paidOn: value.paidOn, method, receiver: Number(value.receiver),
      reference: value.reference.trim() || null, notes: value.notes.trim() || null,
      evidenceFileId: null, idempotencyKey: null,
      intent: method === PaymentMethod.PlatformPayout ? intent : null,
    };
    this.submitted.emit({ paymentId: this.payment().id, replacement, reason: value.reason.trim() });
  }
}
