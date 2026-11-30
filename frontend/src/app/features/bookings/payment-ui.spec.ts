import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { UiTranslationLoader } from '../../core/config/ui-translations';
import { PortfolioContext } from '../properties/portfolio-context';
import { FinancialPanel } from './financial-panel';
import { PaymentApi } from './payment-api';
import { FinancialSummaryView, PaymentStatus } from './payment-models';

const api = '/api/v1/organizations/org-1/reservations/stay-1';
const summary: FinancialSummaryView = {
  originalGrossAmount: 5000, originalPlatformFees: 500, originalNetPlatformRevenue: 4250,
  commissionRateSnapshot: 20, originalCommissionAmount: 850, currentNetPlatformRevenue: 4250,
  commissionAmount: 850, ownerShareBeforeCharges: 3400, currentGuestAmountDue: null,
  totalPaymentsReceived: 1500, totalRefundsExecuted: 0, netCashReceived: 1500,
  outstandingBalance: null, refundPayable: null, paymentStatus: PaymentStatus.PartiallyPaid,
  balanceVerified: false, verificationNote: 'Direct-net entitlement unknown',
};
const payment = {
  id: 'pay-1', amount: 1500, currency: 'MAD', paidOn: '2031-06-20', recordedAt: '2031-06-20T10:00:00Z',
  recordedBy: 'manager', method: 4, receiver: 3, reference: 'PLATFORM-1', notes: null, evidenceFileId: null,
  isReversed: false, reversesPaymentId: null, replacedByPaymentId: null, rowVersion: 'AAAAAAAAAAA=',
};

describe('payment management UI', () => {
  let fixture: ReturnType<typeof TestBed.createComponent<FinancialPanel>>;
  let http: HttpTestingController;
  let context: { manage: boolean };

  beforeAll(() => {
    if (!HTMLDialogElement.prototype.showModal) {
      Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true,
        value(this: HTMLDialogElement) { this.open = true; } });
      Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true,
        value(this: HTMLDialogElement) { this.open = false; this.dispatchEvent(new Event('close')); } });
    }
  });

  beforeEach(() => {
    context = { manage: true };
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['en', 'fr', 'ar'], defaultLang: 'en' }, loader: UiTranslationLoader })],
    }).overrideComponent(FinancialPanel, { set: { providers: [{ provide: PortfolioContext, useValue: context }] } });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    for (const request of http.match(item => item.method === 'GET' && item.url.startsWith(api))) {
      if (request.request.url.endsWith('/financial-summary')) request.flush(summary);
      else if (request.request.url.endsWith('/refunds')) request.flush([]);
      else request.flush([payment]);
    }
    try { http.verify(); } finally { TestBed.resetTestingModule(); }
  });

  async function render(customSummary = summary, payments: unknown[] = [payment]): Promise<HTMLElement> {
    fixture = TestBed.createComponent(FinancialPanel);
    fixture.componentRef.setInput('organization', 'org-1');
    fixture.componentRef.setInput('reservationId', 'stay-1');
    fixture.detectChanges();
    http.expectOne(api + '/financial-summary').flush(customSummary);
    http.expectOne(request => request.url === api + '/payments' && request.params.get('page') === '1'
      && request.params.get('size') === '20').flush(payments);
    http.expectOne(request => request.url === api + '/refunds').flush([]);
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  function root(): HTMLElement { return fixture.nativeElement as HTMLElement; }
  function button(label: string): HTMLButtonElement {
    const found = Array.from(root().querySelectorAll('button')).find(item => item.textContent?.trim() === label);
    if (!found) throw Error('Missing button: ' + label);
    return found as HTMLButtonElement;
  }
  function input(id: string): HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement {
    const found = root().querySelector<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>('#' + id);
    if (!found) throw Error('Missing control: ' + id);
    return found;
  }
  function set(id: string, value: string): void {
    const control = input(id);
    control.value = value;
    control.dispatchEvent(new Event(control instanceof HTMLSelectElement ? 'change' : 'input'));
    fixture.detectChanges();
  }
  function submit(id: string): void {
    root().querySelector('#' + id)!.closest('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
  }
  function paymentRequest(): ReturnType<HttpTestingController['expectOne']> {
    return http.expectOne(request => request.url === api + '/payments' && request.method === 'POST');
  }
  async function reloadRequests(): Promise<void> {
    await vi.waitFor(() => {
      try {
        http.expectOne(api + '/financial-summary');
        http.expectOne(request => request.url === api + '/payments' && request.params.get('page') === '1');
        http.expectOne(request => request.url === api + '/refunds');
        return true;
      } catch { return false; }
    });
    http.expectOne(api + '/financial-summary').flush(summary);
    http.expectOne(request => request.url === api + '/payments' && request.params.get('page') === '1').flush([payment]);
    http.expectOne(request => request.url === api + '/refunds').flush([]);
    await fixture.whenStable();
  }

  it('resolves a direct evidence upload through the typed client', async () => {
    const pending = firstValueFrom(TestBed.inject(PaymentApi).uploadEvidence('org-1', 'stay-1', 'pay-9',
      new File(['%PDF-1.7 synthetic'], 'synthetic.pdf', { type: 'application/pdf' })));
    http.expectOne(request => request.url === api + '/payments/pay-9/evidence')
      .flush({ id: 'file-9' }, { status: 201, statusText: 'Created' });
    expect(await pending).toEqual({ id: 'file-9' });
  });

  it('renders authoritative summary values, unknown Direct-Net fields and the payment status', async () => {
    const element = await render();
    const text = element.textContent ?? '';
    expect(text).toContain('Original gross revenue');
    expect(text).toContain('5,000.00');
    expect(text).toContain('MAD');
    expect(text).toContain('Captured commission rate');
    expect(text).toContain('20 %');
    expect(text).toContain('Partially paid');
    expect(text).toContain('Unknown');
    expect(text).not.toContain('0.00 MAD');
  });

  it('shows fully refunded status from the backend value without recalculating it', async () => {
    await render({ ...summary, paymentStatus: PaymentStatus.Refunded });
    expect(root().textContent).toContain('Refunded');
  });

  it('requires a positive amount and validates payment input before sending a request', async () => {
    await render(summary, []);
    button('Record payment').click();
    fixture.detectChanges();
    submit('payment-amount');
    expect(root().querySelector('[role=alert]')?.textContent).toContain('positive amount');
    http.expectNone(request => request.url === api + '/payments' && request.method === 'POST');
    set('payment-amount', '100');
    set('payment-date', '2025-06-01');
    submit('payment-amount');
    const request = paymentRequest();
    expect(request.request.body).toMatchObject({ amount: 100, currency: 'MAD', method: 0, receiver: 0, intent: null });
    expect(typeof request.request.body.idempotencyKey).toBe('string');
    request.flush({ ...payment, id: 'pay-2', amount: 100 });
    await reloadRequests();
    await fixture.whenStable();
  });

  it('blocks overpayment against a known outstanding balance', async () => {
    await render({ ...summary, currentGuestAmountDue: 200, outstandingBalance: 200 }, []);
    button('Record payment').click();
    fixture.detectChanges();
    set('payment-amount', '300');
    submit('payment-amount');
    expect(root().textContent).toContain('exceeds the known outstanding balance');
    http.expectNone(request => request.url === api + '/payments' && request.method === 'POST');
  });

  it('requires an explicit PlatformPayout intent and rejects a declared transfer', async () => {
    await render(summary, []);
    button('Record payment').click();
    fixture.detectChanges();
    set('payment-method', '4');
    expect(root().querySelector<HTMLSelectElement>('#payment-intent')!.value).toBe('-1');
    set('payment-amount', '100');
    submit('payment-amount');
    expect(root().textContent).toContain('Select why this platform payment was recorded');
    set('payment-intent', '1');
    submit('payment-amount');
    expect(root().textContent).toContain('not supported');
    http.expectNone(request => request.url === api + '/payments' && request.method === 'POST');
    set('payment-intent', '0');
    submit('payment-amount');
    const request = paymentRequest();
    expect(request.request.body.intent).toBe(0);
    request.flush({ ...payment, id: 'pay-3' });
    await reloadRequests();
    await fixture.whenStable();
  });

  it('keeps the idempotency key on retry after an ambiguous failure and prevents duplicate submission', async () => {
    await render(summary, []);
    button('Record payment').click();
    fixture.detectChanges();
    set('payment-amount', '100');
    submit('payment-amount');
    const request = paymentRequest();
    const key = request.request.body.idempotencyKey;
    expect(key).toBeTruthy();
    request.error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().textContent).toContain('unknown outcome');
    const retryButton = Array.from(root().querySelectorAll('dialog[open] button'))
      .find(item => item.textContent?.trim() === 'Retry') as HTMLButtonElement;
    retryButton.click();
    fixture.detectChanges();
    const retry = paymentRequest();
    expect(retry.request.body.idempotencyKey).toBe(key);
    retry.flush({ ...payment, id: 'pay-4' });
    await reloadRequests();
    await fixture.whenStable();
  });

  it('localizes typed business errors and never shows a raw stack trace', async () => {
    await render(summary, []);
    button('Record payment').click();
    fixture.detectChanges();
    set('payment-amount', '100');
    submit('payment-amount');
    paymentRequest().flush({ code: 'financial_period_closed' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().querySelector('[role=alert]')?.textContent).toContain('closed financial period');
    expect(root().textContent).not.toContain('at HostGrid.Api');
  });

  it('renders reversed payments without write actions', async () => {
    await render(summary, [{ ...payment, isReversed: true }]);
    const text = root().textContent ?? '';
    expect(text).toContain('Reversed');
    const managerButton = Array.from(root().querySelectorAll('button'))
      .find(item => item.textContent?.includes('Correct payment') || item.textContent?.includes('Reverse payment'));
    expect(managerButton).toBeUndefined();
  });

  it('sends one atomic correction request, not a reversal plus a new payment', async () => {
    await render(summary, [payment]);
    button('Correct payment').click();
    fixture.detectChanges();
    expect(input('correction-amount').value).toBe('1500');
    set('correction-reason', 'Synthetic correction');
    submit('correction-reason');
    const request = http.expectOne(request => request.url === api + `/payments/${payment.id}/correct` && request.method === 'POST');
    expect(request.request.body.paymentId).toBe(payment.id);
    expect(request.request.body.reason).toBe('Synthetic correction');
    expect(request.request.body.replacement).toMatchObject({ amount: 1500, currency: 'MAD' });
    http.expectNone(request => request.url.includes('/reverse') && request.method === 'POST');
    request.flush({ ...payment, id: 'pay-5' }, { status: 201, statusText: 'Created' });
    await reloadRequests();
    await fixture.whenStable();
  });

  it('shows a localized linked-refund rejection on correction', async () => {
    await render(summary, [payment]);
    button('Correct payment').click();
    fixture.detectChanges();
    set('correction-reason', 'Synthetic correction');
    submit('correction-reason');
    http.expectOne(request => request.url.includes('/correct')).flush({ code: 'payment_linked_to_refund' },
      { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().querySelector('[role=alert]')?.textContent).toContain('linked to an active refund');
  });

  it('requires explicit reversal confirmation and explains that reversal is not a refund', async () => {
    await render(summary, [payment]);
    button('Reverse payment').click();
    fixture.detectChanges();
    expect(root().textContent).toContain('not a guest refund');
    set('reversal-reason', 'Synthetic correction');
    submit('reversal-reason');
    http.expectNone(request => request.url.includes('/reverse'));
    (root().querySelector<HTMLInputElement>('input[type=checkbox]')!).checked = true;
    root().querySelector<HTMLInputElement>('input[type=checkbox]')!.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    submit('reversal-reason');
    const request = http.expectOne(request => request.url === api + `/payments/${payment.id}/reverse`);
    expect(request.request.body).toEqual({ reason: 'Synthetic correction' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await reloadRequests();
    await fixture.whenStable();
  });

  it('uploads evidence separately after a successful payment and reports partial success on failure', async () => {
    await render(summary, []);
    button('Record payment').click();
    fixture.detectChanges();
    set('payment-amount', '100');
    const file = new File(['%PDF-1.7 synthetic'], 'synthetic.pdf', { type: 'application/pdf' });
    const picker = root().querySelector<HTMLInputElement>('#payment-evidence')!;
    Object.defineProperty(picker, 'files', { value: [file], configurable: true });
    picker.dispatchEvent(new Event('change'));
    submit('payment-amount');
    paymentRequest().flush({ ...payment, id: 'pay-6' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    const upload = http.expectOne(request => request.url === api + `/payments/pay-6/evidence` && request.method === 'POST');
    expect(upload.request.body).toBeInstanceOf(FormData);
    upload.flush({ id: 'file-1' }, { status: 201, statusText: 'Created' });
    await vi.waitFor(() => expect(root().textContent).toContain('Evidence attached'));
    fixture.detectChanges();
  });

  it('preserves a successful payment when the evidence upload fails', async () => {
    await render(summary, []);
    button('Record payment').click();
    fixture.detectChanges();
    set('payment-amount', '100');
    const file = new File(['%PDF-1.7 synthetic'], 'synthetic.pdf', { type: 'application/pdf' });
    const picker = root().querySelector<HTMLInputElement>('#payment-evidence')!;
    Object.defineProperty(picker, 'files', { value: [file], configurable: true });
    picker.dispatchEvent(new Event('change'));
    submit('payment-amount');
    paymentRequest().flush({ ...payment, id: 'pay-7' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    http.expectOne(request => request.url.includes('/pay-7/evidence'))
      .flush({ code: 'financial_evidence_invalid' }, { status: 400, statusText: 'Bad Request' });
    await vi.waitFor(() => expect(root().textContent).toContain('Payment recorded, evidence not attached'));
    fixture.detectChanges();
  });

  it('hides write controls for an Owner and localizes the read-only hint', async () => {
    context.manage = false;
    const element = await render();
    expect(element.textContent).toContain('read-only access');
    expect(Array.from(element.querySelectorAll('button'))
      .some(item => item.textContent?.trim() === 'Record payment')).toBe(false);
    expect(Array.from(element.querySelectorAll('button'))
      .some(item => item.textContent?.trim() === 'Correct payment')).toBe(false);
  });

  it('translates a financial error into French using the exact backend code', async () => {
    TestBed.inject(Preferences).setLanguage('fr');
    await render(summary, []);
    button('Enregistrer un encaissement').click();
    fixture.detectChanges();
    set('payment-amount', '100');
    submit('payment-amount');
    paymentRequest().flush({ code: 'payment_overpayment' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root().querySelector('[role=alert]')?.textContent).toContain('dépasse le solde à encaisser');
  });

  it('switches English to French to Arabic on a mounted financial component without reload', async () => {
    const preferences = TestBed.inject(Preferences);
    preferences.setLanguage('en');
    await render(summary, [payment]);
    expect(root().textContent).toContain('Financial summary');
    preferences.setLanguage('fr');
    fixture.detectChanges();
    expect(root().textContent).toContain('Synthèse financière');
    expect(root().textContent).toContain('Historique des encaissements');
    preferences.setLanguage('ar');
    fixture.detectChanges();
    expect(root().textContent).toContain('الملخص المالي');
    expect(document.documentElement.getAttribute('dir')).toBe('rtl');
    preferences.setLanguage('en');
    fixture.detectChanges();
    expect(root().textContent).toContain('Financial summary');
  });
});
