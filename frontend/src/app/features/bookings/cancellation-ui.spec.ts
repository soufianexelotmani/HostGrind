import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { UiTranslationLoader } from '../../core/config/ui-translations';
import { Reservation } from './booking-models';
import { CancellationApi } from './cancellation-api';
import { CancellationWorkflow } from './cancellation-workflow';
import { CancellationInitiator, CancellationView, LifecycleState } from './cancellation-models';
import { FinancialSummaryView } from './payment-models';

const base = '/api/v1/organizations/org-1/reservations/stay-1';
const lifecycle: LifecycleState = { actions: ['cancel'], warnings: [], businessDate: '2026-11-29' };
const summary: FinancialSummaryView = {
  originalGrossAmount: 5000, originalPlatformFees: 500, originalNetPlatformRevenue: 4500,
  commissionRateSnapshot: 20, originalCommissionAmount: 900, currentNetPlatformRevenue: 4500,
  commissionAmount: 900, ownerShareBeforeCharges: 3600, currentGuestAmountDue: 5000,
  totalPaymentsReceived: 3000, totalRefundsExecuted: 0, netCashReceived: 3000,
  outstandingBalance: 2000, refundPayable: 0, paymentStatus: 1, balanceVerified: true,
  verificationNote: null,
};
const reservation: Reservation = {
  summary: { id: 'stay-1', reference: 'RS-REF', externalBookingId: null, propertyId: 'p1', propertyName: 'Fictitious Riad',
    guestId: 'g1', guestName: 'Fictitious Guest', source: 2, checkInDate: '2035-07-10', checkOutDate: '2035-07-12',
    status: 1, paymentStatus: 1, netAmount: 4500 },
  adults: 1, children: 0, nightCount: 2, mode: 0, grossAmount: 5000, platformFees: 500,
  commissionRate: 20, commissionAmount: 900, confirmationDate: '2035-01-01', confirmedAt: null, confirmedBy: null,
  notes: null, pricing: null, version: 'AAAAAAAAAAA=', createdAt: null, historical: null,
};
const outcome: CancellationView = {
  id: 'cancel-1', initiator: CancellationInitiator.Manager, reason: 'Synthetic cancellation',
  cancelledAt: '2026-11-29T10:00:00Z', recordedAt: '2026-11-29T10:00:00Z', recordedBy: 'manager-1',
  retainedFee: 1000, actualPlatformFees: 100, netCancellationRevenue: 900, cancellationCommission: 180,
  outstandingBalance: 0, refundPayable: 2000, availabilityReleasedFrom: '2035-07-10',
};

describe('cancellation management UI', () => {
  let fixture: ReturnType<typeof TestBed.createComponent<CancellationWorkflow>>;
  let http: HttpTestingController;

  beforeAll(() => {
    if (!HTMLDialogElement.prototype.showModal) {
      Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true,
        value(this: HTMLDialogElement) { this.open = true; } });
      Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true,
        value(this: HTMLDialogElement) { this.open = false; this.dispatchEvent(new Event('close')); } });
    }
  });

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['en', 'fr', 'ar'], defaultLang: 'en' }, loader: UiTranslationLoader })],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    for (const request of http.match(item => item.method === 'GET' && item.url.startsWith(base)))
      request.flush({});
    try { http.verify(); } finally { TestBed.resetTestingModule(); }
  });

  async function render(options: {
    state?: LifecycleState; row?: Reservation; financial?: FinancialSummaryView; existing?: CancellationView | null;
    canManage?: boolean;
  } = {}): Promise<HTMLElement> {
    fixture = TestBed.createComponent(CancellationWorkflow);
    fixture.componentRef.setInput('organization', 'org-1');
    fixture.componentRef.setInput('reservationId', 'stay-1');
    fixture.componentRef.setInput('canManage', options.canManage ?? true);
    fixture.detectChanges();
    http.expectOne(base + '/lifecycle').flush(options.state ?? lifecycle);
    http.expectOne(base).flush(options.row ?? reservation);
    http.expectOne(base + '/financial-summary').flush(options.financial ?? summary);
    const details = http.expectOne(base + '/cancellation');
    if (options.existing) details.flush(options.existing);
    else details.flush({ code: 'reservation_not_found' }, { status: 404, statusText: 'Not Found' });
    await vi.waitFor(() => expect((fixture.componentInstance as unknown as { loading: () => boolean }).loading()).toBe(false));
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  function root(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function set(id: string, value: string): void {
    const control = root().querySelector<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>('#' + id)!;
    if (control instanceof HTMLSelectElement) {
      const option = Array.from(control.options).find(item => item.textContent?.trim() === value);
      if (option) control.selectedIndex = Array.from(control.options).indexOf(option);
      else control.value = value;
    } else control.value = value;
    control.dispatchEvent(new Event(control instanceof HTMLSelectElement ? 'change' : 'input'));
    fixture.detectChanges();
  }
  function submitForm(): void {
    root().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
  }
  async function confirm(): Promise<void> {
    await vi.waitFor(() => expect(root().querySelector('dialog input[type=checkbox]')).not.toBeNull());
    const checkbox = root().querySelector<HTMLInputElement>('dialog input[type=checkbox]')!;
    checkbox.checked = true;
    checkbox.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    (root().querySelector('dialog button.portfolio-button') as HTMLButtonElement).click();
    fixture.detectChanges();
  }
  function cancelRequest(): ReturnType<HttpTestingController['expectOne']> {
    return http.expectOne(request => request.url === base + '/cancel' && request.method === 'POST');
  }
  function flushReloads(): void {
    http.expectOne(base + '/lifecycle').flush(lifecycle);
    http.expectOne(base).flush({ ...reservation, summary: { ...reservation.summary, status: 4 } });
    http.expectOne(base + '/financial-summary').flush({ ...summary, totalPaymentsReceived: 3000,
      netCashReceived: 3000, refundPayable: 2000, paymentStatus: 3, balanceVerified: true });
    http.expectOne(base + '/cancellation').flush(outcome);
  }

  it('offers cancellation for a Pending reservation', async () => {
    await render({ state: { ...lifecycle }, row: { ...reservation, summary: { ...reservation.summary, status: 0 } } });
    expect(root().textContent).toContain('This reservation can be cancelled');
    expect(root().querySelector('#cancel-reason')).not.toBeNull();
  });

  it('offers cancellation for a Confirmed reservation', async () => {
    await render();
    expect(root().querySelector('#cancel-reason')).not.toBeNull();
  });

  it('does not offer ordinary cancellation for ineligible statuses', async () => {
    for (const status of [2, 3, 5, 4]) {
      await render({ row: { ...reservation, summary: { ...reservation.summary, status } },
        state: status === 4 ? { ...lifecycle, actions: [] } : lifecycle });
      expect(root().querySelector('#cancel-reason')).toBeNull();
      expect(root().textContent).toMatch(/does not allow ordinary cancellation|already cancelled/);
    }
  });

  it('requires a cancellation reason before review', async () => {
    await render();
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    expect(root().textContent).toContain('Check the required fields and amounts');
    http.expectNone(base + '/cancel');
  });

  it('requires an explicit initiator', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-fee', '1000');
    submitForm();
    expect(root().textContent).toContain('Select an initiator');
    http.expectNone(base + '/cancel');
  });

  it('rejects invalid monetary input without clamping it', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '-1');
    submitForm();
    expect(root().textContent).toContain('non-negative amount');
    set('cancel-fee', '1.234');
    submitForm();
    expect(root().textContent).toContain('non-negative amount');
    http.expectNone(base + '/cancel');
  });

  it('rejects platform fees above the retained fee locally', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '100');
    set('cancel-platform-fees', '200');
    submitForm();
    expect(root().textContent).toContain('cannot exceed the retained fee');
    http.expectNone(base + '/cancel');
  });

  it('requires explicit confirmation before the atomic request and sends exact fields', async () => {
    const success = vi.fn();
    await render();
    fixture.componentInstance.success.subscribe(success);
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    set('cancel-platform-fees', '100');
    submitForm();
    http.expectNone(base + '/cancel');
    await confirm();
    const request = cancelRequest();
    expect(request.request.body).toEqual({
      version: 'AAAAAAAAAAA=', initiator: 1, reason: 'Synthetic cancellation', retainedFee: 1000,
      actualPlatformFees: 100, releaseRemainingNights: true, releaseDate: null, acknowledgedWarnings: [],
    });
    request.flush(outcome, { status: 200, statusText: 'OK' });
    await fixture.whenStable();
    flushReloads();
    await fixture.whenStable();
    expect(success).toHaveBeenCalled();
  });

  it('prevents duplicate submission while the cancellation is pending', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    const request = cancelRequest();
    const submitButton = root().querySelector('dialog button.portfolio-button') as HTMLButtonElement;
    expect(submitButton.disabled).toBe(true);
    submitButton.click();
    expect(http.match(item => item.url === base + '/cancel' && item.method === 'POST').length).toBe(0);
    request.flush(outcome, { status: 200, statusText: 'OK' });
    await fixture.whenStable();
    flushReloads();
    await fixture.whenStable();
  });

  it('renders the mandatory reference outcome from authoritative backend values', async () => {
    await render({ financial: { ...summary, totalPaymentsReceived: 3000, netCashReceived: 3000 } });
    expect(root().textContent).toContain('Captured commission rate');
    expect(root().textContent).toContain('20 %');
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    set('cancel-platform-fees', '100');
    submitForm();
    await confirm();
    cancelRequest().flush(outcome, { status: 200, statusText: 'OK' });
    await fixture.whenStable();
    flushReloads();
    await fixture.whenStable();
    fixture.detectChanges();
    const text = root().textContent ?? '';
    expect(text).toContain('900.00');
    expect(text).toContain('180.00');
    expect(text).toContain('720.00');
    expect(text).toContain('2,000.00');
    expect(text).toContain('Partially refunded');
  });

  it('uses the captured rate for the estimate and never the current property rate', async () => {
    await render({ financial: { ...summary, commissionRateSnapshot: 20 } });
    set('cancel-fee', '1000');
    set('cancel-platform-fees', '100');
    fixture.detectChanges();
    const text = root().textContent ?? '';
    expect(text).toContain('Estimate only');
    expect(text).toContain('20 %');
    expect(text).not.toContain('25 %');
  });

  it('renders Direct-Net unknown original values as unknown', async () => {
    await render({ financial: { ...summary, originalGrossAmount: null, originalPlatformFees: null,
      originalNetPlatformRevenue: 4250, currentGuestAmountDue: null, outstandingBalance: null,
      refundPayable: null, commissionRateSnapshot: 20 } });
    expect(root().textContent).toContain('Unknown');
    expect(root().textContent).toContain('Original gross revenueUnknown');
  });

  it('does not execute or record a refund during cancellation', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    cancelRequest().flush(outcome, { status: 200, statusText: 'OK' });
    await fixture.whenStable();
    flushReloads();
    await fixture.whenStable();
    expect(root().textContent).toContain('Cancellation does not pay or record a refund');
    http.expectNone(request => request.url.includes('/refunds') && request.method === 'POST');
  });

  it('emits success for calendar and reservation refresh after cancellation', async () => {
    const success = vi.fn();
    await render();
    fixture.componentInstance.success.subscribe(success);
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '0');
    submitForm();
    await confirm();
    cancelRequest().flush({ ...outcome, retainedFee: 0, netCancellationRevenue: 0, cancellationCommission: 0 },
      { status: 200, statusText: 'OK' });
    await fixture.whenStable();
    flushReloads();
    await fixture.whenStable();
    expect(success).toHaveBeenCalledTimes(1);
  });

  it('does not emit success or mutate state after a rejected cancellation', async () => {
    const success = vi.fn();
    await render();
    fixture.componentInstance.success.subscribe(success);
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    cancelRequest().flush({ code: 'financial_period_closed' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(success).not.toHaveBeenCalled();
    expect(root().querySelector('#cancel-reason')).not.toBeNull();
    expect(root().textContent).toContain('closed financial period');
  });

  it('localizes a missing commission snapshot conflict', async () => {
    await render({ state: lifecycle, row: { ...reservation, summary: { ...reservation.summary, status: 0 } } });
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    cancelRequest().flush({ code: 'cancellation_commission_snapshot_required' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().textContent).toContain('original commission snapshot');
  });

  it('preserves the original request on retry after an ambiguous failure', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    const first = cancelRequest();
    const body = first.request.body;
    first.error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await vi.waitFor(() => expect(Array.from(root().querySelectorAll('button'))
      .some(item => item.textContent?.trim() === 'Retry the original request')).toBe(true));
    (Array.from(root().querySelectorAll('button'))
      .find(item => item.textContent?.trim() === 'Retry the original request') as HTMLButtonElement).click();
    fixture.detectChanges();
    const retry = cancelRequest();
    expect(retry.request.body).toEqual(body);
    retry.flush(outcome, { status: 200, statusText: 'OK' });
    await fixture.whenStable();
    flushReloads();
    await fixture.whenStable();
  });

  it('shows a localized divergent replay conflict without duplicating the cancellation', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    cancelRequest().flush({ code: 'idempotency_conflict' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().textContent).toContain('already recorded with different details');
    http.expectNone(request => request.url === base + '/cancel' && request.method === 'POST');
  });

  it('requires review after a stale RowVersion conflict', async () => {
    await render();
    set('cancel-reason', 'Synthetic cancellation');
    set('cancel-initiator', 'Manager');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    cancelRequest().flush({ code: 'availability_stale' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().textContent).toContain('reservation changed');
    expect(root().querySelector('#cancel-reason')).not.toBeNull();
  });

  it('shows existing cancellation details read-only with no second action', async () => {
    await render({ existing: outcome, row: { ...reservation, summary: { ...reservation.summary, status: 4 } },
      state: { ...lifecycle, actions: [] } });
    expect(root().textContent).toContain('Cancellation outcome');
    expect(root().querySelector('#cancel-reason')).toBeNull();
    expect(root().textContent).toContain('900.00');
  });

  it('hides submission controls for an Owner', async () => {
    await render({ canManage: false });
    expect(root().querySelector('#cancel-reason')).toBeNull();
    expect(root().textContent).toContain('does not allow ordinary cancellation');
  });

  it('localizes a cancellation error in French', async () => {
    await render();
    TestBed.inject(Preferences).setLanguage('fr');
    fixture.detectChanges();
    set('cancel-reason', 'Annulation synthétique');
    set('cancel-initiator', 'Gestionnaire');
    set('cancel-fee', '1000');
    submitForm();
    await confirm();
    cancelRequest().flush({ code: 'financial_period_closed' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().textContent).toContain('période financière clôturée');
  });

  it('uses the typed cancellation client for the exact POST route', async () => {
    await render();
    const pending = firstValueFrom(TestBed.inject(CancellationApi).submit('org-1', 'stay-1', {
      version: 'AAAAAAAAAAA=', initiator: 1, reason: 'Synthetic cancellation', retainedFee: 1000,
      actualPlatformFees: null, releaseRemainingNights: true, releaseDate: null, acknowledgedWarnings: [],
    }));
    http.expectOne(request => request.url === base + '/cancel' && request.method === 'POST')
      .flush(outcome, { status: 200, statusText: 'OK' });
    expect((await pending).id).toBe('cancel-1');
  });

  it('uses the captured rate and midpoint rounding away from zero for estimates', async () => {
    TestBed.inject(Preferences).setLanguage('en');
    await render({ financial: { ...summary, commissionRateSnapshot: 12.5 } });
    set('cancel-fee', '100');
    fixture.detectChanges();
    const estimate = (fixture.componentInstance as unknown as {
      estimate: () => { net: number; commission: number | null; owner: number | null };
    }).estimate();
    expect(estimate.commission).toBe(12.5);
    expect(estimate.owner).toBe(87.5);
    expect(root().textContent).toContain('Estimate only');
  });

  it('normalizes binary floating point before rounding an estimate', async () => {
    TestBed.inject(Preferences).setLanguage('en');
    await render({ financial: { ...summary, commissionRateSnapshot: 100 } });
    const control = (fixture.componentInstance as unknown as {
      form: { controls: { retainedFee: { setValue(value: string): void } } };
    }).form.controls.retainedFee;
    control.setValue('1.005');
    fixture.detectChanges();
    const estimate = (fixture.componentInstance as unknown as {
      estimate: () => { commission: number | null };
    }).estimate();
    expect(estimate.commission).toBe(1.01);
  });
});
