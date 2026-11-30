import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { PortfolioApi } from '../properties/portfolio-api';

/**
 * Public durable financial operation kind contract. String values mirror the backend
 * JsonStringEnumConverter public enum and the internal registry kinds 1-5.
 */
export type FinancialOperationKind =
  | 'RecordPayment' | 'RecordRefund' | 'CancelReservation' | 'CorrectPayment' | 'ReversePayment';

/** Public durable financial operation state contract. */
export type FinancialOperationState =
  | 'Prepared' | 'Succeeded' | 'DefinitivelyRejected' | 'AbandonedBeforeExecution';

/** Opaque server-observed financial context token binding tenant, reservation and ledger versions. */
export interface FinancialOperationContext {
  reservationVersion: string;
  latestOperationVersion?: string | null;
  latestPaymentVersion?: string | null;
  latestRefundVersion?: string | null;
}

export interface PaymentOperationIntent {
  kind: 'RecordPayment';
  amount: number;
  currency: 'MAD';
  paidOn: string;
  method: number;
  receiver: number;
  reference: string | null;
  notes: string | null;
  evidenceFileId: string | null;
  intent: number | null;
}

export interface RefundOperationIntent {
  kind: 'RecordRefund';
  amount: number;
  currency: 'MAD';
  refundedOn: string;
  method: number;
  payer: number;
  reason: string;
  reference: string | null;
  evidenceFileId: string | null;
  paymentId: string | null;
}

export interface CancellationOperationIntent {
  kind: 'CancelReservation';
  version: string;
  initiator: number;
  reason: string;
  retainedFee: number;
  actualPlatformFees: number | null;
  releaseRemainingNights: boolean;
  releaseDate: string | null;
  acknowledgedWarnings: string[];
}

export interface CorrectionReplacementIntent {
  amount: number;
  currency: 'MAD';
  paidOn: string;
  method: number;
  receiver: number;
  reference: string | null;
  evidenceFileId: string | null;
  intent: number | null;
}

export interface CorrectionOperationIntent {
  kind: 'CorrectPayment';
  paymentId: string;
  replacement: CorrectionReplacementIntent;
  reason: string;
}

export interface ReversalOperationIntent {
  kind: 'ReversePayment';
  paymentId: string;
  reason: string;
}

export type FinancialOperationIntentRequest =
  | PaymentOperationIntent
  | RefundOperationIntent
  | CancellationOperationIntent
  | CorrectionOperationIntent
  | ReversalOperationIntent;

export interface FinancialOperationPrepareRequest {
  clientRequestId: string;
  observedContext: FinancialOperationContext;
  kind: FinancialOperationKind;
  intent: FinancialOperationIntentRequest;
}

export interface FinancialOperationResult {
  paymentId?: string | null;
  refundId?: string | null;
  cancellationId?: string | null;
  originalPaymentId?: string | null;
  replacementPaymentId?: string | null;
}

export interface FinancialOperationStatusResponse {
  operationId: string;
  kind: FinancialOperationKind;
  state: FinancialOperationState;
  createdAt: string;
  completedAt: string | null;
  resultCode: string | null;
  result: FinancialOperationResult | null;
  intent?: FinancialOperationIntentRequest | null;
}

export interface FinancialOperationDiscoveryResponse {
  active: FinancialOperationStatusResponse[];
  recent: FinancialOperationStatusResponse[];
  nextCursor: string | null;
  observedContext: FinancialOperationContext;
}

/** Typed access to the approved durable financial operation recovery API. No financial calculation happens here. */
@Injectable({ providedIn: 'root' })
export class FinancialOperationsApi {
  private readonly http = inject(HttpClient);
  private readonly portfolio = inject(PortfolioApi);

  private basePath(organization: string, reservation: string): string {
    return this.portfolio.path(organization, `reservations/${encodeURIComponent(reservation)}/financial-operations`);
  }

  prepare(organization: string, reservation: string, request: FinancialOperationPrepareRequest): Observable<FinancialOperationStatusResponse> {
    return this.http.post<FinancialOperationStatusResponse>(this.basePath(organization, reservation), request);
  }

  execute(organization: string, reservation: string, operationId: string): Observable<FinancialOperationStatusResponse> {
    return this.http.post<FinancialOperationStatusResponse>(`${this.basePath(organization, reservation)}/${operationId}/execute`, {});
  }

  status(organization: string, reservation: string, operationId: string, includeIntent = false): Observable<FinancialOperationStatusResponse> {
    const params = new HttpParams().set('includeIntent', String(includeIntent));
    return this.http.get<FinancialOperationStatusResponse>(`${this.basePath(organization, reservation)}/${operationId}`, { params });
  }

  discover(organization: string, reservation: string, limit = 20, before: string | null = null): Observable<FinancialOperationDiscoveryResponse> {
    const params = new HttpParams().set('limit', String(limit));
    if (before) params.set('before', before);
    return this.http.get<FinancialOperationDiscoveryResponse>(this.basePath(organization, reservation), { params });
  }

  abandon(organization: string, reservation: string, operationId: string): Observable<FinancialOperationStatusResponse> {
    return this.http.post<FinancialOperationStatusResponse>(`${this.basePath(organization, reservation)}/${operationId}/abandon`, {});
  }
}
