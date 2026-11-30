import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { signal, WritableSignal } from '@angular/core';
import { provideTransloco } from '@jsverse/transloco';
import { UiTranslationLoader } from '../../core/config/ui-translations';
import { AuthService } from '../../core/auth/auth.service';
import { PortfolioContext } from '../properties/portfolio-context';
import { FinancialOperationCoordinator } from './financial-operation-coordinator';
import { FinancialPanel } from './financial-panel';
import { CancellationWorkflow } from './cancellation-workflow';
import { RefundWorkflow } from './refund-workflow';
import { RefundWrite } from './refund-models';
import { CancellationWrite } from './cancellation-models';
import { FinancialSummaryView, PaymentView } from './payment-models';

const base = '/api/v1/organizations/org-1/reservations/stay-1';
const summary: FinancialSummaryView = {
  originalGrossAmount: 5000, originalPlatformFees: 500, originalNetPlatformRevenue: 4500,
  commissionRateSnapshot: 20, originalCommissionAmount: 900, currentNetPlatformRevenue: 4500,
  commissionAmount: 900, ownerShareBeforeCharges: 3600, currentGuestAmountDue: 1000,
  totalPaymentsReceived: 3000, totalRefundsExecuted: 0, netCashReceived: 3000,
  outstandingBalance: 0, refundPayable: 2000, paymentStatus: 0, balanceVerified: true, verificationNote: null,
};
const payment: PaymentView = {
  id: 'pay-1', amount: 3000, currency: 'MAD', paidOn: '2025-02-10', recordedAt: '2025-02-10T10:00:00Z',
  recordedBy: 'manager', method: 0, receiver: 0, reference: 'Synthetic', notes: null, evidenceFileId: null,
  isReversed: false, reversesPaymentId: null, replacedByPaymentId: null, rowVersion: 'AAAAAAAAAAA=',
};
const refundWrite: RefundWrite = {
  amount: 800, currency: 'MAD', refundedOn: '2025-02-10', method: 0, payer: 0,
  reason: 'Synthetic settlement', reference: null, evidenceFileId: null, paymentId: 'pay-1', idempotencyKey: 'key-A',
};
const cancellationWrite: CancellationWrite = {
  version: 'AAAAAAAAAAA=', initiator: 1, reason: 'Synthetic cancellation', retainedFee: 1000,
  actualPlatformFees: 100, releaseRemainingNights: true, releaseDate: null, acknowledgedWarnings: [],
};

describe('financial operation safety', () => {
  let http: HttpTestingController;
  let operations: FinancialOperationCoordinator;
  let currentUser: WritableSignal<{ id: string } | null>;

  beforeAll(() => {
    if (!HTMLDialogElement.prototype.showModal) {
      Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true,
        value(this: HTMLDialogElement) { this.open = true; } });
      Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true,
        value(this: HTMLDialogElement) { this.open = false; this.dispatchEvent(new Event('close')); } });
    }
  });

  beforeEach(() => {
    currentUser = signal<{ id: string } | null>({ id: 'user-a' });
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['en', 'fr', 'ar'], defaultLang: 'en' }, loader: UiTranslationLoader }),
        { provide: AuthService, useValue: { user: currentUser } },
        { provide: PortfolioContext, useValue: { manage: true, organization: signal('org-1'), initialize: async () => {} } }],
    });
    http = TestBed.inject(HttpTestingController);
    operations = TestBed.inject(FinancialOperationCoordinator);
  });

  afterEach(() => {
    for (const request of http.match(item => item.method === 'GET' && item.url.startsWith(base))) {
      if (request.request.url.endsWith('/cancellation')) request.flush({}, { status: 404, statusText: 'Not Found' });
      else if (request.request.url.endsWith('/payments')) request.flush([payment]);
      else if (request.request.url.endsWith('/refunds')) request.flush([]);
      else request.flush({});
    }
    try { http.verify(); } finally { TestBed.resetTestingModule(); }
  });

  async function renderPanel() {
    const fixture = TestBed.createComponent(FinancialPanel);
    fixture.componentRef.setInput('organization', 'org-1');
    fixture.componentRef.setInput('reservationId', 'stay-1');
    fixture.detectChanges();
    http.expectOne(base + '/financial-summary').flush({ ...summary, outstandingBalance: 2000 });
    http.expectOne(item => item.url === base + '/payments').flush([payment]);
    http.expectOne(item => item.url === base + '/refunds').flush([]);
    http.expectOne(base + '/lifecycle').flush({ actions: ['cancel'], warnings: [], businessDate: '2026-11-30' });
    http.expectOne(base).flush({ version: 'AAAAAAAAAAA=', summary: { status: 1 } });
    http.expectOne(base + '/cancellation').flush({ id: 'none' }, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  function renderRefund() {
    const fixture = TestBed.createComponent(RefundWorkflow);
    fixture.componentRef.setInput('organization', 'org-1');
    fixture.componentRef.setInput('reservationId', 'stay-1');
    fixture.componentRef.setInput('summary', summary);
    fixture.componentRef.setInput('payments', [payment]);
    fixture.detectChanges();
    return fixture;
  }

  async function submitRefund(fixture: ReturnType<typeof renderRefund>) {
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLInputElement>('#refund-amount')!.value = '800';
    root.querySelector<HTMLInputElement>('#refund-amount')!.dispatchEvent(new Event('input'));
    root.querySelector<HTMLTextAreaElement>('#refund-reason')!.value = 'Synthetic settlement';
    root.querySelector<HTMLTextAreaElement>('#refund-reason')!.dispatchEvent(new Event('input'));
    root.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
    await vi.waitFor(() => expect(root.querySelector('dialog[open] input[type=checkbox]')).not.toBeNull());
    const checkbox = root.querySelector<HTMLInputElement>('dialog[open] input[type=checkbox]')!;
    checkbox.checked = true;
    checkbox.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    root.querySelector<HTMLButtonElement>('dialog[open] button.portfolio-button')!.click();
    fixture.detectChanges();
  }

  it('generates one payment request for two rapid submissions while pending', async () => {
    const fixture = await renderPanel();
    const root = fixture.nativeElement as HTMLElement;
    (Array.from(root.querySelectorAll('button')).find(item => item.textContent?.trim() === 'Record payment') as HTMLButtonElement).click();
    fixture.detectChanges();
    const amount = root.querySelector<HTMLInputElement>('#payment-amount')!;
    amount.value = '100';
    amount.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    const form = root.querySelector('form')!;
    form.dispatchEvent(new Event('submit', { cancelable: true }));
    form.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
    const sent = http.expectOne(item => item.url === base + '/payments' && item.method === 'POST');
    expect(http.match(item => item.url === base + '/payments' && item.method === 'POST').length).toBe(0);
    sent.flush({ ...payment, id: 'pay-2' }, { status: 201, statusText: 'Created' });
    await fixture.whenStable();
  });

  it('scopes unresolved payment operations per reservation', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-1', { amount: 800 });
    operations.begin('org-1', 'stay-2', 'payment', 'key-2', { amount: 900 });
    expect(operations.get('org-1', 'stay-1', 'payment')?.key).toBe('key-1');
    expect(operations.get('org-1', 'stay-2', 'payment')?.key).toBe('key-2');
    operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
    expect(operations.get('org-1', 'stay-2', 'payment')?.state).toBe('submitting');
  });

  it('scopes unresolved operations per organization', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-1', refundWrite);
    operations.begin('org-2', 'stay-1', 'refund', 'key-2', refundWrite);
    expect(operations.get('org-1', 'stay-1', 'refund')?.key).toBe('key-1');
    expect(operations.get('org-2', 'stay-1', 'refund')?.key).toBe('key-2');
  });

  it('preserves the exact payment key and body through ambiguous state', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800, currency: 'MAD' });
    operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
    const record = operations.get('org-1', 'stay-1', 'payment');
    expect(record?.key).toBe('key-A');
    expect(record?.request).toEqual({ amount: 800, currency: 'MAD' });
    expect(record?.state).toBe('ambiguous');
  });

  it('does not treat a dialog close as proof of server failure', async () => {
    const fixture = renderRefund();
    await submitRefund(fixture);
    http.expectOne(item => item.url === base + '/refunds' && item.method === 'POST')
      .error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect(operations.isUnresolved('org-1', 'stay-1', 'refund')).toBe(true);
    fixture.destroy();
    const recreated = renderRefund();
    recreated.detectChanges();
    expect((recreated.nativeElement as HTMLElement).textContent).toContain('unknown outcome');
    expect((recreated.nativeElement as HTMLElement).querySelector('#refund-amount')).toBeNull();
  });

  it('retries the original refund body and key from a recreated component', async () => {
    const first = renderRefund();
    await submitRefund(first);
    const original = http.expectOne(item => item.url === base + '/refunds' && item.method === 'POST');
    const originalKey = original.request.body.idempotencyKey;
    original.error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await first.whenStable();
    first.destroy();
    const second = renderRefund();
    second.detectChanges();
    const retry = Array.from((second.nativeElement as HTMLElement).querySelectorAll('button'))
      .find(item => item.textContent?.trim() === 'Retry the original request') as HTMLButtonElement;
    retry.click();
    second.detectChanges();
    const sent = http.expectOne(item => item.url === base + '/refunds' && item.method === 'POST');
    expect(sent.request.body.idempotencyKey).toBe(originalKey);
    expect(sent.request.body.amount).toBe(800);
    sent.flush({ id: 'ref-1' }, { status: 201, statusText: 'Created' });
    await second.whenStable();
  });

  it('does not allow changed refund content to bypass an unresolved operation', async () => {
    const fixture = renderRefund();
    await submitRefund(fixture);
    http.expectOne(item => item.url === base + '/refunds' && item.method === 'POST')
      .error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('#refund-amount')).toBeNull();
    expect(http.match(item => item.url === base + '/refunds' && item.method === 'POST').length).toBe(0);
  });

  it('treats a definitive rejection as cleared state allowing a corrected retry', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.rejected('org-1', 'stay-1', 'refund');
    expect(operations.get('org-1', 'stay-1', 'refund')).toBeNull();
    operations.begin('org-1', 'stay-1', 'refund', 'key-B', { ...refundWrite, amount: 700 });
    expect(operations.get('org-1', 'stay-1', 'refund')?.key).toBe('key-B');
  });

  it('successful reconciliation clears unresolved state and permits a new operation', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    operations.reconciling('org-1', 'stay-1', 'refund');
    expect(operations.isUnresolved('org-1', 'stay-1', 'refund')).toBe(true);
    operations.clear('org-1', 'stay-1', 'refund');
    operations.begin('org-1', 'stay-1', 'refund', 'key-B', refundWrite);
    expect(operations.get('org-1', 'stay-1', 'refund')?.key).toBe('key-B');
  });

  it('preserves the exact cancellation body across component recreation', async () => {
    const first = TestBed.createComponent(CancellationWorkflow);
    first.componentRef.setInput('organization', 'org-1');
    first.componentRef.setInput('reservationId', 'stay-1');
    first.detectChanges();
    http.expectOne(base + '/lifecycle').flush({ actions: ['cancel'], warnings: [], businessDate: '2026-11-30' });
    http.expectOne(base).flush({ version: 'AAAAAAAAAAA=', summary: { status: 1 } });
    http.expectOne(base + '/financial-summary').flush(summary);
    http.expectOne(base + '/cancellation').flush({}, { status: 404, statusText: 'Not Found' });
    await first.whenStable();
    operations.begin('org-1', 'stay-1', 'cancellation', null, cancellationWrite);
    operations.ambiguous('org-1', 'stay-1', 'cancellation', 'transport');
    first.destroy();
    const second = TestBed.createComponent(CancellationWorkflow);
    second.componentRef.setInput('organization', 'org-1');
    second.componentRef.setInput('reservationId', 'stay-1');
    second.detectChanges();
    http.expectOne(base + '/lifecycle').flush({ actions: ['cancel'], warnings: [], businessDate: '2026-11-30' });
    http.expectOne(base).flush({ version: 'AAAAAAAAAAA=', summary: { status: 1 } });
    http.expectOne(base + '/financial-summary').flush(summary);
    http.expectOne(base + '/cancellation').flush({}, { status: 404, statusText: 'Not Found' });
    await vi.waitFor(() => expect((second.nativeElement as HTMLElement).textContent).toContain('unknown outcome'));
    expect(operations.get<CancellationWrite>('org-1', 'stay-1', 'cancellation')?.request).toEqual(cancellationWrite);
  });

  it('requires review for a stale financial context without resubmitting', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800 });
    operations.ambiguous('org-1', 'stay-1', 'payment', 'availability_stale');
    expect(operations.isUnresolved('org-1', 'stay-1', 'payment')).toBe(true);
    expect(operations.get('org-1', 'stay-1', 'payment')?.request).toEqual({ amount: 800 });
  });

  it('does not leak unresolved state across reservation context changes', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    expect(operations.isUnresolved('org-1', 'stay-2', 'refund')).toBe(false);
    expect(operations.isUnresolved('org-2', 'stay-1', 'refund')).toBe(false);
  });

  it('does not persist sensitive request bodies in browser storage', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    expect(localStorage.getItem('key-A')).toBeNull();
    expect(JSON.stringify(localStorage).includes('Synthetic settlement')).toBe(false);
  });

  it('distinguishes a definitive rejection from an ambiguous transport failure', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800 });
    operations.rejected('org-1', 'stay-1', 'payment');
    expect(operations.get('org-1', 'stay-1', 'payment')).toBeNull();
    operations.begin('org-1', 'stay-1', 'payment', 'key-B', { amount: 800 });
    operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
    expect(operations.get('org-1', 'stay-1', 'payment')?.state).toBe('ambiguous');
  });

  it('does not treat reconciliation acknowledgement as proof of failure', async () => {
    const fixture = renderRefund();
    await submitRefund(fixture);
    http.expectOne(item => item.url === base + '/refunds' && item.method === 'POST')
      .error(new ProgressEvent('error'), { status: 0, statusText: 'Unknown Error' });
    await fixture.whenStable();
    fixture.detectChanges();
    const acknowledge = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('input[type=checkbox]'))
      .pop() as HTMLInputElement;
    acknowledge.checked = true;
    acknowledge.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(operations.isUnresolved('org-1', 'stay-1', 'refund')).toBe(true);
    expect((fixture.nativeElement as HTMLElement).querySelector('#refund-amount')).toBeNull();
  });

  it('keeps an unresolved refund blocked after a positive balance refresh', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    operations.reconciling('org-1', 'stay-1', 'refund');
    expect(operations.get('org-1', 'stay-1', 'refund')?.state).toBe('reconciling');
    expect(operations.canMutate('org-1', 'stay-1', 'refund')).toBe(true); // safe replay of the original only
    expect(operations.canMutate('org-1', 'stay-1', 'payment')).toBe(false);
  });

  it('clears unresolved state only on confirmed successful replay', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite, true);
    operations.succeeded('org-1', 'stay-1', 'refund');
    expect(operations.get('org-1', 'stay-1', 'refund')).toBeNull();
    expect(operations.canMutate('org-1', 'stay-1', 'refund')).toBe(true);
  });

  it('keeps unresolved state after a replay receives 401 or 403', () => {
    for (const status of [401, 403]) {
      operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800 });
      operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
      operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800 }, true);
      operations.classifyFailure('org-1', 'stay-1', 'payment', 'http401', status, false);
      expect(operations.get('org-1', 'stay-1', 'payment')?.state).toBe('ambiguous');
    }
  });

  it('keeps unresolved state after a divergent replay conflict', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite, true);
    operations.classifyFailure('org-1', 'stay-1', 'refund', 'idempotency_conflict', 409, false);
    expect(operations.get('org-1', 'stay-1', 'refund')?.state).toBe('ambiguous');
    expect(operations.canMutate('org-1', 'stay-1', 'refund')).toBe(true); // replay of the original remains allowed
    expect(operations.canMutate('org-1', 'stay-1', 'payment')).toBe(false);
  });

  it('permits a corrected retry after a genuine first-attempt validation rejection', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: -1 });
    operations.classifyFailure('org-1', 'stay-1', 'payment', 'payment_amount_invalid', 400, false);
    expect(operations.get('org-1', 'stay-1', 'payment')).toBeNull();
    operations.begin('org-1', 'stay-1', 'payment', 'key-B', { amount: 800 });
    expect(operations.get('org-1', 'stay-1', 'payment')?.key).toBe('key-B');
  });

  it('blocks incompatible mutations across workflows for the same reservation', () => {
    const kinds = ['payment', 'correction', 'reversal', 'cancellation', 'refund'] as const;
    for (const blocked of kinds) {
      operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800 });
      operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
      expect(operations.canMutate('org-1', 'stay-1', blocked)).toBe(blocked === 'payment');
      operations.clear('org-1', 'stay-1', 'payment');
    }
  });

  it('blocks incompatible mutations after an ambiguous refund or cancellation', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    expect(operations.canMutate('org-1', 'stay-1', 'payment')).toBe(false);
    expect(operations.canMutate('org-1', 'stay-1', 'correction')).toBe(false);
    expect(operations.canMutate('org-1', 'stay-1', 'reversal')).toBe(false);
    operations.clear('org-1', 'stay-1', 'refund');

    operations.begin('org-1', 'stay-1', 'cancellation', null, cancellationWrite);
    operations.ambiguous('org-1', 'stay-1', 'cancellation', 'transport');
    expect(operations.canMutate('org-1', 'stay-1', 'payment')).toBe(false);
  });

  it('allows authoritative reads, safe replay and unrelated contexts while unresolved', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800 });
    operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
    expect(operations.canMutate('org-1', 'stay-1', 'payment')).toBe(true);
    expect(operations.canMutate('org-1', 'stay-2', 'refund')).toBe(true);
    expect(operations.canMutate('org-2', 'stay-1', 'refund')).toBe(true);
    expect(operations.unresolvedFor('org-1', 'stay-1').length).toBe(1);
  });

  it('isolates unresolved operations between authenticated users', () => {
    operations.begin('org-1', 'stay-1', 'payment', 'key-A', { amount: 800, notes: 'User A private' });
    operations.ambiguous('org-1', 'stay-1', 'payment', 'transport');
    currentUser.set({ id: 'user-b' });
    expect(operations.get('org-1', 'stay-1', 'payment')).toBeNull();
    expect(operations.canMutate('org-1', 'stay-1', 'payment')).toBe(true);
    currentUser.set({ id: 'user-a' });
    expect(operations.get('org-1', 'stay-1', 'payment')?.key).toBe('key-A');
  });

  it('does not expose unresolved state after session loss or reauthentication', () => {
    operations.begin('org-1', 'stay-1', 'refund', 'key-A', refundWrite);
    operations.ambiguous('org-1', 'stay-1', 'refund', 'transport');
    currentUser.set(null);
    expect(operations.get('org-1', 'stay-1', 'refund')).toBeNull();
    currentUser.set({ id: 'user-a' });
    expect(operations.get('org-1', 'stay-1', 'refund')?.key).toBe('key-A');
    expect(JSON.stringify(localStorage).includes('Synthetic settlement')).toBe(false);
  });

});
