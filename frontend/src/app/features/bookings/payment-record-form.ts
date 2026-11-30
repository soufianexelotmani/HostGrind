import { Component, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { Preferences } from '../../core/config/preferences';
import { FormField } from '../../shared/components/form-elements';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { fundHolders, PaymentMethod, paymentMethods, PaymentWrite, SettlementParty } from './payment-models';

export interface PaymentSubmission { readonly write: PaymentWrite; readonly file: File | null }

@Component({
  selector: 'hg-payment-record-form',
  imports: [ReactiveFormsModule, TranslocoPipe, FormField],
  styles: [`
    :host { display: block; }
    form { display: grid; gap: .75rem; }
    .hint { font-size: .9rem; color: var(--muted-text); }
    .field-error { color: var(--error); }
    select, input, textarea { max-width: 100%; }
  `],
  template: `
    <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <p class="hint">{{ 'payment.goldRule' | transloco }}</p>
      @if (outstanding() !== null) {
        <p class="hint">{{ 'payment.outstanding' | transloco }}: <bdi>{{ money(outstanding()) }}</bdi></p>
      } @else {
        <p class="hint" role="status">{{ 'payment.financial_entitlement_unknown' | transloco }}</p>
      }
      <hg-form-field controlId="payment-amount" [label]="text('amount')"
        [message]="invalid('amount') ? text('positiveAmount') : ''">
        <input id="payment-amount" type="number" min="0.01" step="0.01" formControlName="amount" required>
      </hg-form-field>
      <hg-form-field controlId="payment-method" [label]="text('method')">
        <select id="payment-method" formControlName="method" required>
          @for (method of methods; track method) {
            <option [value]="method">{{ text(methodLabel(method)) }}</option>
          }
        </select>
      </hg-form-field>
      @if (platform()) {
        <hg-form-field controlId="payment-intent" [label]="text('intent')">
          <select id="payment-intent" formControlName="intent" required>
            <option [value]="-1">{{ text('selectIntent') }}</option>
            <option [value]="0">{{ text('newGuestReceipt') }}</option>
            <option [value]="1">{{ text('existingFundsTransfer') }}</option>
          </select>
        </hg-form-field>
        <p class="hint">{{ text('receiptExplanation') }} {{ text('transferExplanation') }}</p>
        <p class="hint">{{ text('noAutoReconciliation') }}</p>
      }
      <hg-form-field controlId="payment-holder" [label]="text('holder')">
        <select id="payment-holder" formControlName="receiver" required>
          @for (holder of holders; track holder) {
            <option [value]="holder">{{ text(holderLabel(holder)) }}</option>
          }
        </select>
      </hg-form-field>
      <hg-form-field controlId="payment-date" [label]="text('paidOn')"
        [message]="invalid('paidOn') ? text('dateInvalid') : ''">
        <input id="payment-date" type="date" formControlName="paidOn" required>
      </hg-form-field>
      <hg-form-field controlId="payment-reference" [label]="text('reference')">
        <input id="payment-reference" formControlName="reference">
      </hg-form-field>
      <hg-form-field controlId="payment-notes" [label]="text('notes')">
        <textarea id="payment-notes" formControlName="notes"></textarea>
      </hg-form-field>
      <hg-form-field [controlId]="'payment-evidence'" [label]="text('attachEvidence')">
        <input id="payment-evidence" type="file" accept="application/pdf,.pdf" (change)="selectFile($event)">
      </hg-form-field>
      <p class="hint">{{ text('fileType') }} · {{ text('maxSize') }}</p>
      @if (localError()) { <p class="field-error" role="alert">{{ localError() }}</p> }
      <button type="submit" class="portfolio-button" [disabled]="busy() || outstanding() === null">{{ busy() ? text('pending') : text('recordPayment') }}</button>
    </form>`,
})
export class PaymentRecordForm {
  readonly outstanding = input<number | null>(null);
  readonly busy = input(false);
  readonly idempotencyKey = input<string | null>(null);
  readonly submitted = output<PaymentSubmission>();
  private readonly fb = inject(FormBuilder);
  private readonly prefs = inject(Preferences);
  protected readonly localError = signal('');
  protected readonly methods = paymentMethods;
  protected readonly holders = fundHolders;

  protected readonly form = this.fb.nonNullable.group({
    amount: this.fb.nonNullable.control(0, [Validators.required, Validators.min(0.01), Validators.pattern(/^\d+(\.\d{1,2})?$/)]),
    method: this.fb.nonNullable.control(PaymentMethod.Cash, Validators.required),
    receiver: this.fb.nonNullable.control(SettlementParty.Manager, Validators.required),
    paidOn: this.fb.nonNullable.control(this.businessToday(), [Validators.required, Validators.pattern(/^\d{4}-\d{2}-\d{2}$/)]),
    reference: this.fb.nonNullable.control(''),
    notes: this.fb.nonNullable.control(''),
    intent: this.fb.nonNullable.control(-1),
  });
  private file: File | null = null;

  protected text(key: string): string { return paymentText(this.prefs.language(), key); }
  protected money(value: number | null): string { return formatMoney(value, this.prefs.locale()) ?? this.text('unknown'); }
  protected platform(): boolean { return Number(this.form.controls.method.value) === PaymentMethod.PlatformPayout; }
  protected invalid(field: 'amount' | 'paidOn'): boolean {
    const control = this.form.controls[field];
    return control.invalid && (control.touched || control.dirty);
  }
  protected methodLabel(method: number): string {
    return ({ 0: 'cash', 1: 'bankTransfer', 2: 'card', 3: 'other', 4: 'platformPayout' } as Record<number, string>)[method] ?? 'unknown';
  }
  protected holderLabel(holder: number): string {
    return ({ 0: 'manager', 1: 'owner', 3: 'platform' } as Record<number, string>)[holder] ?? 'unknown';
  }
  protected selectFile(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.file = file && (file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf')) ? file : null;
  }

  protected submit(): void {
    this.localError.set('');
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.localError.set(this.form.controls.amount.invalid ? this.text('positiveAmount') : this.text('invalid'));
      return;
    }
    const value = this.form.getRawValue();
    const method = Number(value.method);
    const intent = Number(value.intent);
    const paidOn = value.paidOn;
    if (paidOn > this.businessToday()) { this.localError.set(this.text('dateInvalid')); return; }
    if (this.outstanding() !== null && value.amount > (this.outstanding() ?? 0)) {
      this.localError.set(this.text('exceedsOutstanding'));
      return;
    }
    if (method === PaymentMethod.PlatformPayout) {
      if (intent < 0) { this.localError.set(this.text('payment_intent_required')); return; }
      if (intent === 1) { this.localError.set(this.text('financial_transfer_not_supported')); return; }
    }
    this.submitted.emit({
      write: {
        amount: value.amount, currency: 'MAD', paidOn, method, receiver: Number(value.receiver),
        reference: value.reference.trim() || null, notes: value.notes.trim() || null,
        evidenceFileId: null, idempotencyKey: this.idempotencyKey(),
        intent: method === PaymentMethod.PlatformPayout ? intent : null,
      },
      file: this.file,
    });
  }

  private businessToday(): string {
    return new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Casablanca', year: 'numeric', month: '2-digit', day: '2-digit' })
      .format(new Date());
  }
}
