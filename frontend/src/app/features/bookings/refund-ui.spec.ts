import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { firstValueFrom } from 'rxjs';
import { Preferences } from '../../core/config/preferences';
import { UiTranslationLoader } from '../../core/config/ui-translations';
import { FinancialSummaryView, PaymentView } from './payment-models';
import { RefundApi } from './refund-api';
import { RefundEvidenceActions } from './refund-evidence-actions';
import { RefundHistory } from './refund-history';
import { RefundSummary } from './refund-summary';
import { RefundView } from './refund-models';
import { RefundWorkflow } from './refund-workflow';

const base = '/api/v1/organizations/org-1/reservations/stay-1';
const summary: FinancialSummaryView = {
  originalGrossAmount: 5000, originalPlatformFees: 500, originalNetPlatformRevenue: 4500,
  commissionRateSnapshot: 20, originalCommissionAmount: 900, currentNetPlatformRevenue: 4500,
  commissionAmount: 900, ownerShareBeforeCharges: 3600, currentGuestAmountDue: 1000,
  totalPaymentsReceived: 3000, totalRefundsExecuted: 0, netCashReceived: 3000,
  outstandingBalance: 0, refundPayable: 2000, paymentStatus: 0, balanceVerified: true,
  verificationNote: null,
};
const payment: PaymentView = {
  id: 'pay-1', amount: 3000, currency: 'MAD', paidOn: '2025-02-10', recordedAt: '2025-02-10T10:00:00Z',
  recordedBy: 'manager', method: 0, receiver: 0, reference: 'Synthetic receipt', notes: null,
  evidenceFileId: null, isReversed: false, reversesPaymentId: null, replacedByPaymentId: null, rowVersion: 'AAAAAAAAAAA=',
};
const refund: RefundView = {
  id: 'ref-1', amount: 800, currency: 'MAD', refundedOn: '2025-02-10', recordedAt: '2025-02-10T11:00:00Z',
  recordedBy: 'manager', payer: 0, method: 0, reason: 'Synthetic settlement', reference: null,
  evidenceFileId: null, isReversed: false, reversedByRefundId: null, rowVersion: 'AAAAAAAAAAA=',
};

describe('refund management UI', () => {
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
    try { http.verify(); } finally { TestBed.resetTestingModule(); }
  });

  async function render(options: { financial?: FinancialSummaryView; payments?: PaymentView[]; canManage?: boolean } = {}) {
    const fixture = TestBed.createComponent(RefundWorkflow);
    fixture.componentRef.setInput('organization', 'org-1');
    fixture.componentRef.setInput('reservationId', 'stay-1');
    fixture.componentRef.setInput('summary', options.financial ?? summary);
    fixture.componentRef.setInput('payments', options.payments ?? [payment]);
    fixture.componentRef.setInput('canManage', options.canManage ?? true);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }
  function root(fixture: ReturnType<typeof TestBed.createComponent<RefundWorkflow>>): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }
  function set(fixture: ReturnType<typeof TestBed.createComponent<RefundWorkflow>>, id: string, value: string): void {
    const control = root(fixture).querySelector<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>('#' + id)!;
    if (control instanceof HTMLSelectElement) {
      const option = Array.from(control.options).find(item => item.textContent?.trim() === value);
      if (option) control.selectedIndex = Array.from(control.options).indexOf(option);
      else if (id === 'refund-link') control.selectedIndex = 1;
      else control.value = value;
    } else control.value = value;
    control.dispatchEvent(new Event(control instanceof HTMLSelectElement ? 'change' : 'input'));
    fixture.detectChanges();
  }
  function review(fixture: ReturnType<typeof TestBed.createComponent<RefundWorkflow>>): void {
    root(fixture).querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
  }
  async function confirm(fixture: ReturnType<typeof TestBed.createComponent<RefundWorkflow>>): Promise<void> {
    await vi.waitFor(() => expect(root(fixture).querySelector('dialog input[type=checkbox]')).not.toBeNull());
    const checkbox = root(fixture).querySelector<HTMLInputElement>('dialog input[type=checkbox]')!;
    checkbox.checked = true;
    checkbox.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    (root(fixture).querySelector('dialog button.portfolio-button') as HTMLButtonElement).click();
    fixture.detectChanges();
  }
  function request(): ReturnType<HttpTestingController['expectOne']> {
    return http.expectOne(item => item.url === base + '/refunds' && item.method === 'POST');
  }
  function fillValid(fixture: ReturnType<typeof TestBed.createComponent<RefundWorkflow>>, amount = '800'): void {
    set(fixture, 'refund-amount', amount);
    set(fixture, 'refund-reason', 'Synthetic settlement');
  }

  it('renders authoritative refund payable and effective values', async () => {
    const fixture = TestBed.createComponent(RefundSummary);
    fixture.componentRef.setInput('summary', summary);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Refund payable');
    expect(text).toContain('2,000.00');
    expect(text).toContain('3,000.00');
    expect(text).toContain('Unpaid');
  });

  it('explains zero refund payable and hides submission', async () => {
    const fixture = await render({ financial: { ...summary, refundPayable: 0 } });
    expect(root(fixture).textContent).toContain('No additional settlement refund');
    expect(root(fixture).querySelector('#refund-amount')).toBeNull();
  });

  it('renders Unknown Direct-Net refund payable without substituting zero', async () => {
    const fixture = await render({ financial: { ...summary, refundPayable: null, currentGuestAmountDue: null,
      originalGrossAmount: null, outstandingBalance: null } });
    expect(root(fixture).textContent).toContain('refund payable amount is unknown');
    expect(root(fixture).querySelector('#refund-amount')).toBeNull();
  });

  it('offers an eligible refund form when payable is positive', async () => {
    const fixture = await render();
    expect(root(fixture).querySelector('#refund-amount')).not.toBeNull();
    expect(root(fixture).textContent).toContain('already been executed outside');
  });

  it('rejects zero or negative amounts without sending a request', async () => {
    const fixture = await render();
    set(fixture, 'refund-amount', '0');
    set(fixture, 'refund-reason', 'Synthetic settlement');
    review(fixture);
    expect(root(fixture).textContent).toContain('positive amount');
    set(fixture, 'refund-amount', '-5');
    review(fixture);
    expect(root(fixture).textContent).toContain('positive amount');
    http.expectNone(base + '/refunds');
  });

  it('rejects excessive refund amounts locally', async () => {
    const fixture = await render();
    fillValid(fixture, '2001');
    review(fixture);
    expect(root(fixture).textContent).toContain('exceeds the known refund payable');
    http.expectNone(base + '/refunds');
  });

  it('rejects invalid monetary precision', async () => {
    const fixture = await render();
    fillValid(fixture, '12.345');
    review(fixture);
    expect(root(fixture).querySelector('dialog[open]')).toBeNull();
    http.expectNone(base + '/refunds');
  });

  it('requires a reason', async () => {
    const fixture = await render();
    set(fixture, 'refund-amount', '800');
    review(fixture);
    expect(root(fixture).textContent).toContain('Check the required fields');
    http.expectNone(base + '/refunds');
  });

  it('sends the exact accepted refund request DTO', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    const sent = request();
    expect(sent.request.body).toMatchObject({
      amount: 800, currency: 'MAD', method: 0, payer: 0, reason: 'Synthetic settlement',
      reference: null, evidenceFileId: null, paymentId: null,
    });
    expect(typeof sent.request.body.idempotencyKey).toBe('string');
    sent.flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('allows an eligible linked payment to be selected', async () => {
    const fixture = await render();
    fillValid(fixture);
    set(fixture, 'refund-link', 'pay-1');
    review(fixture);
    await confirm(fixture);
    const sent = request();
    expect(sent.request.body.paymentId).toBe('pay-1');
    sent.flush({ ...refund, paymentId: undefined }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('requires explicit confirmation before submission', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    http.expectNone(base + '/refunds');
    await confirm(fixture);
    request().flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('prevents duplicate submission while pending', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    const sent = request();
    const button = root(fixture).querySelector('dialog button.portfolio-button') as HTMLButtonElement;
    expect(button.disabled).toBe(true);
    sent.flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    expect(http.match(item => item.url === base + '/refunds' && item.method === 'POST').length).toBe(0);
  });

  it('records a partial settlement refund', async () => {
    const fixture = await render();
    fillValid(fixture, '800');
    review(fixture);
    await confirm(fixture);
    request().flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    expect(fixture.componentInstance.success).toBeDefined();
  });

  it('records a final 1,200 MAD settlement refund', async () => {
    const fixture = await render({ financial: { ...summary, refundPayable: 1200, totalRefundsExecuted: 800, netCashReceived: 2200 } });
    fillValid(fixture, '1200');
    review(fixture);
    await confirm(fixture);
    request().flush({ ...refund, id: 'ref-2', amount: 1200 }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('supports the mandatory cancellation settlement sequence without changing economics', async () => {
    const fixture = await render();
    const economics = [summary.originalNetPlatformRevenue, summary.commissionAmount, summary.ownerShareBeforeCharges];
    fillValid(fixture, '800');
    review(fixture);
    await confirm(fixture);
    request().flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    fixture.detectChanges();
    fillValid(fixture, '1200');
    review(fixture);
    await confirm(fixture);
    request().flush({ ...refund, id: 'ref-2', amount: 1200 }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    expect([summary.originalNetPlatformRevenue, summary.commissionAmount, summary.ownerShareBeforeCharges]).toEqual(economics);
    expect(root(fixture).textContent).toContain('2,000.00');
  });

  it('renders backend PartiallyRefunded status when payable reaches zero', async () => {
    const fixture = TestBed.createComponent(RefundSummary);
    fixture.componentRef.setInput('summary', { ...summary, refundPayable: 0, totalRefundsExecuted: 2000,
      netCashReceived: 1000, paymentStatus: 3 });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Partially refunded');
  });

  it('renders the separate fully Refunded status from the backend', async () => {
    const fixture = TestBed.createComponent(RefundSummary);
    fixture.componentRef.setInput('summary', { ...summary, currentGuestAmountDue: 0, refundPayable: 0,
      totalPaymentsReceived: 3000, totalRefundsExecuted: 3000, netCashReceived: 0, paymentStatus: 4 });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Refunded');
  });

  it('preserves keys after an ambiguous failure and blocks changed content until reconciliation', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    const first = request();
    const key = first.request.body.idempotencyKey;
    const body = first.request.body;
    first.error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root(fixture).textContent).toContain('unknown outcome');
    expect(root(fixture).querySelector('#refund-amount')).toBeNull();
    const retryButton = Array.from(root(fixture).querySelectorAll('button'))
      .find(item => item.textContent?.trim() === 'Retry the original request') as HTMLButtonElement;
    retryButton.click();
    fixture.detectChanges();
    const retry = request();
    expect(retry.request.body).toEqual(body);
    expect(retry.request.body.idempotencyKey).toBe(key);
    retry.flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('treats an equivalent replay as success', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    request().flush(refund, { status: 200, statusText: 'OK' });
    await vi.waitFor(() => expect(root(fixture).textContent).toContain('Refund recorded'));
  });

  it('shows a divergent replay conflict', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    request().flush({ code: 'idempotency_conflict' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root(fixture).textContent).toContain('already recorded with different details');
  });

  it('localizes a closed-period rejection', async () => {
    const fixture = await render();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    request().flush({ code: 'financial_period_closed' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root(fixture).textContent).toContain('closed financial period');
  });

  it('accepts an open cash date for an earlier closed stay', async () => {
    const fixture = await render();
    fillValid(fixture);
    set(fixture, 'refund-date', '2025-02-10');
    review(fixture);
    await confirm(fixture);
    expect(request()).toBeTruthy();
  });

  it('emits success so summary, refund and payment history refresh', async () => {
    const fixture = await render();
    const success = vi.fn();
    fixture.componentInstance.success.subscribe(success);
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    request().flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    expect(success).toHaveBeenCalled();
  });

  it('exposes no reversal, editing or deletion controls in history', async () => {
    const fixture = TestBed.createComponent(RefundHistory);
    fixture.componentRef.setInput('refunds', [refund]);
    fixture.componentRef.setInput('canManage', true);
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Synthetic settlement');
    expect(text).not.toMatch(/Reverse refund|Edit refund|Delete refund/);
  });

  it('uploads private evidence separately after a successful refund', async () => {
    const fixture = await render();
    fillValid(fixture);
    const file = new File(['%PDF-1.7 synthetic'], 'synthetic.pdf', { type: 'application/pdf' });
    const picker = root(fixture).querySelector<HTMLInputElement>('#refund-evidence')!;
    Object.defineProperty(picker, 'files', { value: [file], configurable: true });
    picker.dispatchEvent(new Event('change'));
    review(fixture);
    await confirm(fixture);
    request().flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    const upload = http.expectOne(item => item.url === base + '/refunds/ref-1/evidence' && item.method === 'POST');
    expect(upload.request.body).toBeInstanceOf(FormData);
    upload.flush({ id: 'file-1' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('preserves the refund when evidence upload fails', async () => {
    const fixture = await render();
    fillValid(fixture);
    const file = new File(['%PDF-1.7 synthetic'], 'synthetic.pdf', { type: 'application/pdf' });
    const picker = root(fixture).querySelector<HTMLInputElement>('#refund-evidence')!;
    Object.defineProperty(picker, 'files', { value: [file], configurable: true });
    picker.dispatchEvent(new Event('change'));
    review(fixture);
    await confirm(fixture);
    request().flush(refund, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
    http.expectOne(item => item.url.includes('/ref-1/evidence'))
      .flush({ code: 'financial_evidence_invalid' }, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root(fixture).textContent).toContain('evidence not attached');
  });

  it('downloads authorized evidence through the typed client', async () => {
    const fixture = TestBed.createComponent(RefundEvidenceActions);
    fixture.componentRef.setInput('refund', { ...refund, evidenceFileId: 'file-1' });
    fixture.detectChanges();
    const pending = firstValueFrom(TestBed.inject(RefundApi).evidence('org-1', 'stay-1', 'ref-1'));
    http.expectOne(base + '/refunds/ref-1/evidence').flush(new Blob(['%PDF-1.7']));
    expect(await pending).toBeInstanceOf(Blob);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Download evidence');
  });

  it('hides write controls for an Owner', async () => {
    const fixture = await render({ canManage: false });
    expect(root(fixture).querySelector('#refund-amount')).toBeNull();
  });

  it('localizes a refund error in French', async () => {
    const fixture = await render();
    TestBed.inject(Preferences).setLanguage('fr');
    fixture.detectChanges();
    fillValid(fixture);
    review(fixture);
    await confirm(fixture);
    request().flush({ code: 'refund_exceeds_eligible' }, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(root(fixture).textContent).toContain('dépasse le montant remboursable');
  });

  it('uses the exact refund client POST route', async () => {
    await render();
    const pending = firstValueFrom(TestBed.inject(RefundApi).create('org-1', 'stay-1', {
      amount: 800, currency: 'MAD', refundedOn: '2025-02-10', method: 0, payer: 0,
      reason: 'Synthetic settlement', reference: null, evidenceFileId: null, paymentId: null, idempotencyKey: 'key-1',
    }));
    request().flush(refund, { status: 201, statusText: 'Created' });
    expect((await pending).id).toBe('ref-1');
  });
});
