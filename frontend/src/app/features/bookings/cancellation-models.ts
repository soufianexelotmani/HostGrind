export const CancellationInitiator = {
  Guest: 0, Manager: 1, Owner: 2, Platform: 3, Other: 4,
} as const;

export const cancellationInitiators = [
  CancellationInitiator.Guest, CancellationInitiator.Manager, CancellationInitiator.Owner,
  CancellationInitiator.Platform, CancellationInitiator.Other,
] as const;

export interface CancellationWrite {
  version: string;
  initiator: number | null;
  reason: string;
  retainedFee: number;
  actualPlatformFees: number | null;
  releaseRemainingNights: boolean;
  releaseDate: string | null;
  acknowledgedWarnings: string[];
}

export interface CancellationView {
  id: string;
  initiator: number;
  reason: string;
  cancelledAt: string;
  recordedAt: string;
  recordedBy: string;
  retainedFee: number;
  actualPlatformFees: number | null;
  netCancellationRevenue: number | null;
  cancellationCommission: number | null;
  outstandingBalance: number | null;
  refundPayable: number | null;
  availabilityReleasedFrom: string | null;
}

export interface LifecycleState {
  actions: string[];
  warnings: string[];
  businessDate: string;
}

export interface CancellationContext {
  reference: string;
  propertyName: string;
  checkInDate: string;
  checkOutDate: string;
  status: number;
  version: string;
}

export function initiatorKey(value: number): string {
  return ({
    [CancellationInitiator.Guest]: 'guest', [CancellationInitiator.Manager]: 'manager',
    [CancellationInitiator.Owner]: 'owner', [CancellationInitiator.Platform]: 'platform',
    [CancellationInitiator.Other]: 'other',
  } as Record<number, string>)[value] ?? 'unknown';
}
