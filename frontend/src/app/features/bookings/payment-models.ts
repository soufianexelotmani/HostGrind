// Numeric values mirror the accepted backend enums. They are transport constants, not business calculations.
export const PaymentMethod = { Cash: 0, BankTransfer: 1, Card: 2, Other: 3, PlatformPayout: 4 } as const;
export const SettlementParty = { Manager: 0, Owner: 1, Guest: 2, Platform: 3, Vendor: 4 } as const;
export const PaymentIntent = { NewGuestReceipt: 0, ExistingFundsTransfer: 1 } as const;
export const PaymentStatus = {
  Unpaid: 0, PartiallyPaid: 1, Paid: 2, PartiallyRefunded: 3, Refunded: 4,
} as const;

export const paymentMethods = [
  PaymentMethod.Cash, PaymentMethod.BankTransfer, PaymentMethod.Card,
  PaymentMethod.Other, PaymentMethod.PlatformPayout,
] as const;
export const fundHolders = [SettlementParty.Manager, SettlementParty.Owner, SettlementParty.Platform] as const;

export interface PaymentView {
  id: string;
  amount: number;
  currency: string;
  paidOn: string;
  recordedAt: string;
  recordedBy: string;
  method: number;
  receiver: number;
  reference: string | null;
  notes: string | null;
  evidenceFileId: string | null;
  isReversed: boolean;
  reversesPaymentId: string | null;
  replacedByPaymentId: string | null;
  rowVersion: string;
}

export interface FinancialSummaryView {
  originalGrossAmount: number | null;
  originalPlatformFees: number | null;
  originalNetPlatformRevenue: number | null;
  commissionRateSnapshot: number | null;
  originalCommissionAmount: number | null;
  currentNetPlatformRevenue: number | null;
  commissionAmount: number | null;
  ownerShareBeforeCharges: number | null;
  currentGuestAmountDue: number | null;
  totalPaymentsReceived: number;
  totalRefundsExecuted: number;
  netCashReceived: number;
  outstandingBalance: number | null;
  refundPayable: number | null;
  paymentStatus: number;
  balanceVerified: boolean;
  verificationNote: string | null;
}

export interface PaymentWrite {
  amount: number;
  currency: 'MAD';
  paidOn: string;
  method: number;
  receiver: number;
  reference: string | null;
  notes: string | null;
  evidenceFileId: string | null;
  idempotencyKey: string | null;
  intent: number | null;
}

export interface PaymentCorrectionWrite {
  paymentId: string;
  replacement: PaymentWrite;
  reason: string;
}

export interface FileView {
  id: string;
  name: string;
  contentType: string;
  sizeBytes: number;
  uploadedAt: string;
  scanStatus: number;
  readable: boolean;
}

export function methodKey(method: number): string {
  return ({
    [PaymentMethod.Cash]: 'cash', [PaymentMethod.BankTransfer]: 'bankTransfer', [PaymentMethod.Card]: 'card',
    [PaymentMethod.Other]: 'other', [PaymentMethod.PlatformPayout]: 'platformPayout',
  } as Record<number, string>)[method] ?? 'unknown';
}

export function holderKey(holder: number): string {
  return ({
    [SettlementParty.Manager]: 'manager', [SettlementParty.Owner]: 'owner', [SettlementParty.Guest]: 'guest',
    [SettlementParty.Platform]: 'platform', [SettlementParty.Vendor]: 'vendor',
  } as Record<number, string>)[holder] ?? 'unknown';
}

export function statusKey(status: number): string {
  return ({
    [PaymentStatus.Unpaid]: 'unpaid', [PaymentStatus.PartiallyPaid]: 'partiallyPaid', [PaymentStatus.Paid]: 'paid',
    [PaymentStatus.PartiallyRefunded]: 'partiallyRefunded', [PaymentStatus.Refunded]: 'refunded',
  } as Record<number, string>)[status] ?? 'unknown';
}
