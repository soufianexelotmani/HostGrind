import { PaymentView } from './payment-models';

export interface RefundWrite {
  amount: number;
  currency: 'MAD';
  refundedOn: string;
  method: number;
  payer: number;
  reason: string;
  reference: string | null;
  evidenceFileId: string | null;
  paymentId: string | null;
  idempotencyKey: string | null;
}

export interface RefundView {
  id: string;
  amount: number;
  currency: string;
  refundedOn: string;
  recordedAt: string;
  recordedBy: string;
  payer: number;
  method: number;
  reason: string;
  reference: string | null;
  evidenceFileId: string | null;
  isReversed: boolean;
  reversedByRefundId: string | null;
  rowVersion: string;
}

export interface RefundCandidate {
  payment: PaymentView;
  label: string;
}

export function eligibleRefundPayments(payments: readonly PaymentView[]): PaymentView[] {
  return payments.filter(payment => !payment.isReversed && payment.amount > 0);
}
