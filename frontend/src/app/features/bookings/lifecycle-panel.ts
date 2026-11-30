import { HttpErrorResponse } from '@angular/common/http';
import { Component, effect, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { Modal } from '../../shared/components/modal';
import { addDates, validIsoDate } from '../calendar/calendar-models';
import { Page, PortfolioApi } from '../properties/portfolio-api';
import { Night, Reservation } from './booking-models';
import { lifecycleCopy } from './lifecycle-copy';
import { CancellationWorkflow } from './cancellation-workflow';

interface Lifecycle {
  actions: string[]; warnings: string[]; businessDate: string;
  actualCheckInAt: string | null; actualCheckOutAt: string | null; releasedFrom: string | null;
}
interface History { id: string; action: string | null; reason: string | null; recordedAt: string; effectiveAt: string | null }

@Component({selector: 'hg-lifecycle-panel', imports: [Modal, ReactiveFormsModule, CancellationWorkflow], templateUrl: './lifecycle-panel.html',
  styles: ['label {display:grid; gap:.25rem} input:not([type=checkbox]), select, textarea {border:1px solid var(--control-border);border-radius:.4rem;padding:.4rem;max-width:100%}']})
export class LifecyclePanel {
  readonly organization = input.required<string>();
  readonly reservationId = input.required<string>();
  readonly changed = output<void>();
  private readonly api = inject(PortfolioApi);
  private readonly prefs = inject(Preferences);
  protected readonly state = signal<Lifecycle | null>(null);
  protected readonly reservation = signal<Reservation | null>(null);
  protected readonly history = signal<Page<History> | null>(null);
  protected readonly action = signal('');
  protected readonly open = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly result = signal('');
  protected readonly prices = signal<{night: string; amount: number | null}[]>([]);
  private generation = 0;
  private quotedCheckout = '';
  protected readonly form = inject(FormBuilder).nonNullable.group({ reason: '', actualAt: '', timestampReason: '',
    release: '', releaseDate: '', checkout: '', accepted: false, warnings: false, amount: '', fees: '',
    initiator: 1, retainedFee: 0, platformFees: '' });

  constructor() { effect(() => { void this.load(this.organization(), this.reservationId()); }); }
  private path(suffix = '') { return `reservations/${this.reservationId()}${suffix}`; }
  protected t(key: string): string { return lifecycleCopy[this.prefs.language()][key] ?? lifecycleCopy.en[key] ?? lifecycleCopy.en['error']; }
  protected time(value: string) {
    const utc = /(?:Z|[+-]\d{2}:\d{2})$/.test(value) ? value : value + 'Z';
    return new Intl.DateTimeFormat(this.prefs.locale(), {dateStyle:'medium',timeStyle:'short',timeZone:'Africa/Casablanca'}).format(new Date(utc));
  }
  protected start(action: string) {
    this.action.set(action); this.open.set(true); this.error.set(''); this.result.set('');
    this.form.reset(); this.prices.set([]); this.quotedCheckout = '';
  }
  protected recordTime() { return ['check-in', 'check-out', 'early-checkout'].includes(this.action()); }
  protected chooseRelease() { return ['no-show', 'early-checkout', 'cancel'].includes(this.action()); }
  protected needsReason() { return ['expire', 'no-show', 'early-checkout', 'extend', 'release', 'cancel'].includes(this.action()); }
  protected async loadHistory(page: number) {
    const generation = this.generation;
    try {
      const history = await firstValueFrom(this.api.get<Page<History>>(this.organization(), this.path('/lifecycle/history'), {page}));
      if (generation === this.generation) this.history.set(history);
    } catch { if (generation === this.generation) this.error.set('error'); }
  }
  protected reload() { void this.load(this.organization(), this.reservationId()); }
  private async load(org: string, id: string) {
    const generation = ++this.generation;
    this.error.set('');
    try {
      const [state, reservation] = await Promise.all([
        firstValueFrom(this.api.get<Lifecycle>(org, `reservations/${id}/lifecycle`)),
        firstValueFrom(this.api.get<Reservation>(org, `reservations/${id}`)),
      ]);
      if (generation !== this.generation) return;
      this.state.set(state); this.reservation.set(reservation);
      await this.loadHistory(1);
    } catch { if (generation === this.generation) this.error.set('error'); }
  }
  protected setPrice(index: number, value: string) {
    this.prices.update(rows => rows.map((row, i) => i === index ? {...row, amount: value === '' ? null : Number(value)} : row));
    this.form.controls.accepted.setValue(false);
  }
  protected additionalTotal() { return this.prices().reduce((total, row) => total + (row.amount ?? 0), 0); }
  protected money(amount: number) { return new Intl.NumberFormat(this.prefs.locale(), {style:'currency',currency:'MAD'}).format(amount); }
  protected async preview() {
    const row = this.reservation();
    const checkout = this.form.controls.checkout.value;
    if (!row || !validIsoDate(checkout) || checkout <= row.summary.checkOutDate || this.busy()) return;
    this.busy.set(true); this.error.set(''); this.prices.set([]); this.form.controls.accepted.setValue(false);
    try {
      const quote = await firstValueFrom(this.api.post<Night[]>(this.organization(), this.path('/extension-preview'), {newCheckOutDate: checkout}));
      this.quotedCheckout = checkout;
      if (quote.length) this.prices.set(quote);
      else {
        const rows = [];
        for (let night = row.summary.checkOutDate; night < checkout; night = addDates(night, 1)) rows.push({night, amount: null});
        this.prices.set(rows);
      }
    } catch (error) { this.setError(error); }
    finally { this.busy.set(false); }
  }
  protected async submit() {
    const row = this.reservation(); const state = this.state(); const action = this.action();
    if (action === 'cancel') return; // The shared cancellation workflow submits its own atomic request.
    if (!row || !state || this.busy() || !state.actions.includes(action)) return;
    const value = this.form.getRawValue();
    const reason = value.reason.trim(); const timestampReason = value.timestampReason.trim();
    const release = value.release === 'release' || action === 'release';
    const prices = this.prices();
    if ((this.needsReason() && !reason) || (value.actualAt && (!timestampReason || !/(?:Z|[+-]\d{2}:\d{2})$/i.test(value.actualAt))) ||
        (this.chooseRelease() && !value.release) || (release && !validIsoDate(value.releaseDate)) ||
        (action === 'extend' && (!value.accepted || value.checkout !== this.quotedCheckout || !prices.length ||
          prices.some(row => row.amount === null || !Number.isFinite(row.amount) || row.amount < 0))) ||
        (this.recordTime() && state.warnings.length > 0 && !value.warnings)) { this.error.set('invalid'); return; }
    const body: Record<string, unknown> = {version: row.version};
    if (this.needsReason()) body['reason'] = reason;
    if (this.recordTime()) Object.assign(body, {actualAt: value.actualAt || null, timestampReason: timestampReason || null,
      acknowledgedWarnings: value.warnings ? state.warnings : []});
    if (this.chooseRelease()) body['releaseRemainingNights'] = release;
    if (release) body['releaseDate'] = value.releaseDate;
    if (action === 'extend') Object.assign(body, {newCheckOutDate: value.checkout, acceptAdditionalPricing: value.accepted,
      additionalPrices: prices, incrementalAmount: value.amount === '' ? null : Number(value.amount),
      incrementalPlatformFees: value.fees === '' ? null : Number(value.fees)});
    if (action === 'cancel') Object.assign(body, {initiator: value.initiator, retainedFee: Number(value.retainedFee),
      actualPlatformFees: value.platformFees === '' ? null : Number(value.platformFees),
      releaseRemainingNights: release, releaseDate: release ? value.releaseDate : null});
    this.busy.set(true); this.error.set('');
    try {
      await firstValueFrom(this.api.post<void>(this.organization(), this.path('/' + action), body));
      this.open.set(false); this.result.set('saved'); this.changed.emit(); this.reload();
    } catch (error) { this.setError(error); }
    finally { this.busy.set(false); }
  }
  protected onCancellationSuccess(): void {
    // Keep the shared workflow open so its authoritative outcome remains visible.
    this.result.set('saved');
    this.changed.emit();
    this.reload();
  }

  private setError(error: unknown) {
    const code = error instanceof HttpErrorResponse ? error.error?.code : null;
    if (error instanceof HttpErrorResponse && code === 'reservation_warning_acknowledgement_required' &&
        Array.isArray(error.error.warnings)) {
      const warnings: string[] = error.error.warnings;
      this.state.update(state => state && {...state, warnings});
      this.form.controls.warnings.setValue(false);
      this.error.set('ack');
      return;
    }
    this.error.set(typeof code === 'string' && lifecycleCopy.en[code] ? code : 'error');
  }
}
