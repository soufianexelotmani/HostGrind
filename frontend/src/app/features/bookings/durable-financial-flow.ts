import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

import { FinancialOperationCoordinator, FinancialOperationKind as LocalKind } from './financial-operation-coordinator';
import {
  FinancialOperationDiscoveryResponse, FinancialOperationsApi, FinancialOperationContext,
  FinancialOperationKind, FinancialOperationPrepareRequest, FinancialOperationStatusResponse,
} from './financial-operations-api';

export interface DurableExecution {
  readonly operationId: string;
  readonly status: FinancialOperationStatusResponse;
  readonly prepare: FinancialOperationStatusResponse;
}

/** Maps the public backend kind contract onto the local coordinator kind. */
export function localKind(kind: FinancialOperationKind): LocalKind {
  return ({
    RecordPayment: 'payment', RecordRefund: 'refund', CancelReservation: 'cancellation',
    CorrectPayment: 'correction', ReversePayment: 'reversal',
  } as Record<FinancialOperationKind, LocalKind>)[kind];
}

/**
 * Shared preparation + explicit execution boundary. Components submit typed intents only;
 * the exact prepared identity is executed here, once, and the authoritative result is adopted
 * into the coordinator. No component may resend modified financial content to execute.
 */
@Injectable({ providedIn: 'root' })
export class DurableFinancialFlow {
  private readonly api = inject(FinancialOperationsApi);
  private readonly operations = inject(FinancialOperationCoordinator);

  discover(organization: string, reservation: string): Promise<FinancialOperationDiscoveryResponse> {
    return firstValueFrom(this.api.discover(organization, reservation));
  }

  async context(organization: string, reservation: string, provided: FinancialOperationContext | null = null): Promise<FinancialOperationContext> {
    if (provided?.reservationVersion) return provided;
    return (await this.discover(organization, reservation)).observedContext;
  }

  async prepare(organization: string, reservation: string, request: FinancialOperationPrepareRequest): Promise<FinancialOperationStatusResponse> {
    const kind = localKind(request.kind);
    this.operations.begin(organization, reservation, kind, request.clientRequestId, request.intent);
    try {
      const prepared = await firstValueFrom(this.api.prepare(organization, reservation, request));
      this.operations.adopt(organization, reservation, kind, prepared);
      return prepared;
    } catch (error) {
      this.classify(organization, reservation, kind, error);
      throw error;
    }
  }

  /** Executes the exact server-prepared identity. Never accepts modified financial content. */
  async execute(organization: string, reservation: string, prepared: FinancialOperationStatusResponse): Promise<FinancialOperationStatusResponse> {
    const kind = localKind(prepared.kind);
    try {
      const executed = await firstValueFrom(this.api.execute(organization, reservation, prepared.operationId));
      this.operations.adopt(organization, reservation, kind, executed);
      this.operations.succeeded(organization, reservation, kind);
      return executed;
    } catch (error) {
      this.classify(organization, reservation, kind, error);
      throw error;
    }
  }

  async run(organization: string, reservation: string, request: FinancialOperationPrepareRequest,
    observed: FinancialOperationContext | null = null): Promise<DurableExecution> {
    const prepared = await this.prepare(organization, reservation, {
      ...request, observedContext: await this.context(organization, reservation, observed),
    });
    const executed = await this.execute(organization, reservation, prepared);
    return { operationId: prepared.operationId, prepare: prepared, status: executed };
  }

  async verify(organization: string, reservation: string, operationId: string, kind: FinancialOperationKind,
    includeIntent: boolean): Promise<FinancialOperationStatusResponse> {
    const status = await firstValueFrom(this.api.status(organization, reservation, operationId, includeIntent));
    this.operations.adopt(organization, reservation, localKind(kind), status);
    return status;
  }

  async abandon(organization: string, reservation: string, operationId: string,
    kind: FinancialOperationKind): Promise<FinancialOperationStatusResponse> {
    const status = await firstValueFrom(this.api.abandon(organization, reservation, operationId));
    this.operations.adopt(organization, reservation, localKind(kind), status);
    this.operations.clear(organization, reservation, localKind(kind));
    return status;
  }

  private classify(organization: string, reservation: string, kind: LocalKind, error: unknown): void {
    const http = error instanceof HttpErrorResponse ? error : null;
    const code = http?.error && typeof http.error === 'object' ? (http.error as { code?: unknown }).code : null;
    this.operations.classifyFailure(organization, reservation, kind, typeof code === 'string' ? code : null,
      http?.status ?? 0, !!http && (http.status === 0 || http.status >= 500));
  }
}
