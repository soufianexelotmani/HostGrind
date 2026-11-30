import { Component, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Preferences } from '../../core/config/preferences';
import { FormField } from '../../shared/components/form-elements';
import { formatMoney } from '../../shared/utils/formatters';
import { paymentText } from './payment-copy';
import { fundHolders, holderKey, methodKey, paymentMethods, PaymentView } from './payment-models';
import { refundText } from './refund-copy';
import { eligibleRefundPayments, RefundWrite } from './refund-models';

@Component({
  selector: 'hg-refund-record-form',
  imports: [ReactiveFormsModule, FormField],
  styles: [`:host { display: block; } form { display: grid; gap: .75rem; } .hint { font-size: .9rem; color: var(--muted-text); } .field-error { color: var(--error); }`],
  template: `
    <form [formGroup]="form" (ngSubmit)="review()" novalidate>
      <p class="hint">{{ rt('recordedExternally') }}</p>
      @if (refundPayable() !== null) {
        <p class="hint">{{ rt('refundPayable') }}: <bdi>{{ money(refundPayable()) }}</bdi></p>
      } @else {
        <p class="hint" role="status">{{ rt('unknownPayable') }}</p>
      }
      <hg-form-field controlId="refund-amount" [label]="rt('amount')" [message]="invalid('amount') ? rt('positiveAmount') : ''">
        <input id="refund-amount" type="number" min="0.01" step="0.01" formControlName="amount" required>
      </hg-form-field>
      <hg-form-field controlId="refund-date" [label]="rt('refundedOn')" [message]="invalid('refundedOn') ? rt('dateInvalid') : ''">
        <input id="refund-date" type="date" formControlName="refundedOn" required>
      </hg-form-field>
      <hg-form-field controlId="refund-method" [label]="rt('method')">
        <select id="refund-method" formControlName="method" required>
          @for (method of methods; track method) { <option [ngValue]="method">{{ methodLabel(method) }}</option> }
        </select>
      </hg-form-field>
      <hg-form-field controlId="refund-payer" [label]="rt('payer')">
        <select id="refund-payer" formControlName="payer" required>
          @for (holder of holders; track holder) { <option [ngValue]="holder">{{ holderLabel(holder) }}</option> }
        </select>
      </hg-form-field>
      <hg-form-field controlId="refund-reason" [label]="rt('reason')" [message]="invalid('reason') ? rt('required') : ''">
        <textarea id="refund-reason" formControlName="reason" maxlength="1000" required></textarea>
      </hg-form-field>
      <hg-form-field controlId="refund-reference" [label]="rt('reference')">
        <input id="refund-reference" formControlName="reference">
      </hg-form-field>
      @if (candidates().length) {
        <hg-form-field controlId="refund-link" [label]="rt('linkedPayment')">
          <select id="refund-link" formControlName="paymentId">
            <option value="">{{ rt('noLink') }}</option>
            @for (candidate of candidates(); track candidate.id) { <option [value]="candidate.id">{{ linkLabel(candidate) }}</option> }
          </select>
        </hg-form-field>
      }
      <hg-form-field controlId="refund-evidence" [label]="rt('attachEvidence')">
        <input id="refund-evidence" type="file" accept="application/pdf,.pdf" (change)="selectFile($event)">
      </hg-form-field>
      <p class="hint">{{ rt('fileType') }} · {{ rt('maxSize') }}</p>
      @if (localError()) { <p class="field-error" role="alert">{{ localError() }}</p> }
      <button type="submit" class="portfolio-button">{{ rt('confirmTitle') }}</button>
    </form>`,
})
export class RefundRecordForm {
  readonly refundPayable = input<number | null>(null);
  readonly payments = input<readonly PaymentView[]>([]);
  readonly busy = input(false);
  readonly idempotencyKey = input<string | null>(null);
  readonly reviewed = output<RefundWrite>();
  private readonly fb = inject(FormBuilder);
  private readonly prefs = inject(Preferences);
  protected readonly localError = signal('');
  protected readonly methods = paymentMethods;
  protected readonly holders = fundHolders;
  private file: File | null = null;

  protected readonly form = this.fb.nonNullable.group({
    amount: this.fb.nonNullable.control(0, [Validators.required, Validators.min(0.01), Validators.pattern(/^\d+(\.\d{1,2})?$/)]),
    refundedOn: this.fb.nonNullable.control(this.businessToday(), [Validators.required, Validators.pattern(/^\d{4}-\d{2}-\d{2}$/)]),
    method: this.fb.nonNullable.control<number>(0, Validators.required),
    payer: this.fb.nonNullable.control<number>(0, Validators.required),
    reason: this.fb.nonNullable.control('', Validators.required),
    reference: this.fb.nonNullable.control(''),
    paymentId: this.fb.control<string | null>(null),
  });

  protected candidates() { return eligibleRefundPayments(this.payments()); }
  protected rt(key: string): string { return refundText(this.prefs.language(), key); }
  protected money(value: number | null): string { return formatMoney(value, this.prefs.locale()) ?? paymentText(this.prefs.language(), 'unknown'); }
  protected methodLabel(method: number): string { return paymentText(this.prefs.language(), methodKey(method)); }
  protected holderLabel(holder: number): string { return paymentText(this.prefs.language(), holderKey(holder)); }
  protected linkLabel(payment: PaymentView): string {
    return `${this.money(payment.amount)} · ${this.methodLabel(payment.method)} · ${this.holderLabel(payment.receiver)} · ${payment.paidOn}`;
  }
  protected invalid(field: 'amount' | 'refundedOn' | 'reason'): boolean {
    const control = this.form.controls[field];
    return control.invalid && (control.touched || control.dirty);
  }
  protected selectFile(event: Event): void {
    const file = (event.target as HTMLInputElement).files?.[0] ?? null;
    this.file = file && (file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf')) ? file : null;
  }

  protected review(): void {
    this.localError.set('');
    if (this.form.invalid) { this.form.markAllAsTouched(); this.localError.set(this.rt('invalid')); return; }
    const value = this.form.getRawValue();
    if (!this.validMoney(value.amount)) { this.localError.set(this.rt('precision')); return; }
    if (value.refundedOn > this.businessToday()) { this.localError.set(this.rt('dateInvalid')); return; }
    if (this.refundPayable() !== null && value.amount > (this.refundPayable() ?? 0)) {
      this.localError.set(this.rt('exceedsPayable')); return;
    }
    if (value.paymentId && !this.candidates().some(item => item.id === value.paymentId)) {
      this.localError.set(this.rt('invalidLink')); return;
    }
    this.fileFromForm = this.file;
    this.reviewed.emit({
      amount: value.amount, currency: 'MAD', refundedOn: value.refundedOn, method: Number(value.method),
      payer: Number(value.payer), reason: value.reason.trim(), reference: value.reference.trim() || null,
      evidenceFileId: null, paymentId: value.paymentId || null, idempotencyKey: this.idempotencyKey(),
    });
  }

  takeFile(): File | null { const file = this.fileFromForm; this.fileFromForm = null; return file; }
  private fileFromForm: File | null = null;

  private validMoney(value: number): boolean {
    return Number.isFinite(value) && value > 0 && Math.abs(value * 100 - Math.round(value * 100)) < 1e-6;
  }
  private businessToday(): string {
    return new Intl.DateTimeFormat('en-CA', { timeZone: 'Africa/Casablanca', year: 'numeric', month: '2-digit', day: '2-digit' })
      .format(new Date());
  }
}
