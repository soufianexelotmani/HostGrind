import { Injectable, inject, signal } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';

/** Backend durable financial operation kinds (public string contract). */
export type FinancialOperationKind = 'payment' | 'correction' | 'reversal' | 'cancellation' | 'refund';

/** Durable backend operation states retained from authoritative server responses. */
export type FinancialOperationDurableState =
  | 'Prepared' | 'Succeeded' | 'DefinitivelyRejected' | 'AbandonedBeforeExecution';

/** Local coordination states. They are never persisted and are never exposed as backend states. */
export type FinancialOperationLocalState = 'idle' | 'submitting' | 'ambiguous' | 'reconciling';

/** Typed durable outcome references returned by the authoritative status. */
export interface FinancialOperationResultRef {
  paymentId?: string | null;
  refundId?: string | null;
  cancellationId?: string | null;
  originalPaymentId?: string | null;
  replacementPaymentId?: string | null;
}

export interface FinancialOperationRecord<T = unknown> {
  readonly scope: string;
  readonly organization: string;
  readonly reservation: string;
  readonly kind: FinancialOperationKind;
  readonly key: string | null;
  readonly request: T;
  readonly durableState: FinancialOperationDurableState | null;
  readonly state: FinancialOperationLocalState;
  readonly errorCode: string | null;
  readonly resultCode: string | null;
  readonly result: FinancialOperationResultRef | null;
  readonly replay: boolean;
  readonly updatedAt: number;
}

/** Endpoint kinds whose accepted replay contract permits retrying the exact original request. */
const SAFE_REPLAY: readonly FinancialOperationKind[] = ['payment', 'refund', 'cancellation'];

/**
 * In-memory coordination registry for financial operations. Durable backend states are adopted
 * from authoritative status responses; local states track submission, uncertainty and recovery.
 * The registry is intentionally process-scoped: a full browser reload reconciles through discovery
 * and never through persisted browser state.
 */
@Injectable({ providedIn: 'root' })
export class FinancialOperationCoordinator {
  private readonly auth = inject(AuthService, { optional: true });
  private readonly records = new Map<string, FinancialOperationRecord<unknown>>();
  private readonly version = signal(0);

  readonly snapshot = () => {
    this.version();
    return Array.from(this.records.values());
  };

  scope(organization: string, reservation: string, kind: FinancialOperationKind): string {
    const user = this.auth?.user()?.id ?? 'anonymous';
    return `${user}|${organization}|${reservation}|${kind}`;
  }

  get<T = unknown>(organization: string, reservation: string, kind: FinancialOperationKind): FinancialOperationRecord<T> | null {
    const record = this.records.get(this.scope(organization, reservation, kind));
    return (record as FinancialOperationRecord<T> | undefined) ?? null;
  }

  isUnresolved(organization: string, reservation: string, kind: FinancialOperationKind): boolean {
    const record = this.get(organization, reservation, kind);
    if (!record) return false;
    if (record.state !== 'idle' && (record.state === 'submitting' || record.state === 'ambiguous' || record.state === 'reconciling')) {
      return true;
    }
    // An adopted Prepared operation is unresolved until it reaches a terminal durable state.
    return record.durableState === 'Prepared';
  }

  begin<T>(organization: string, reservation: string, kind: FinancialOperationKind, key: string | null,
    request: T, replay = false): void {
    this.put(this.scope(organization, reservation, kind), {
      scope: this.scope(organization, reservation, kind), organization, reservation, kind, key,
      request, durableState: 'Prepared', state: 'submitting', errorCode: null, resultCode: null, result: null,
      replay, updatedAt: Date.now(),
    });
  }

  ambiguous(organization: string, reservation: string, kind: FinancialOperationKind, errorCode: string): void {
    this.update(this.scope(organization, reservation, kind), record => ({ ...record, state: 'ambiguous', errorCode }));
  }

  rejected(organization: string, reservation: string, kind: FinancialOperationKind): void {
    this.clear(organization, reservation, kind);
  }

  succeeded(organization: string, reservation: string, kind: FinancialOperationKind): void {
    this.clear(organization, reservation, kind);
  }

  reconciling(organization: string, reservation: string, kind: FinancialOperationKind): void {
    this.update(this.scope(organization, reservation, kind), record => ({ ...record, state: 'reconciling' }));
  }

  /**
   * Adopts an authoritative durable status response into the coordination registry. Terminal
   * adopted states stay queryable; only local coordination may clear them optimistically.
   */
  adopt(organization: string, reservation: string, kind: FinancialOperationKind, status: {
    state: FinancialOperationDurableState; resultCode?: string | null; result?: FinancialOperationResultRef | null;
  }): void {
    const scope = this.scope(organization, reservation, kind);
    const existing = this.records.get(scope);
    const resultRef: FinancialOperationResultRef | null = status.result ?? null;
    const record: FinancialOperationRecord<unknown> = {
      scope, organization, reservation, kind,
      key: existing?.key ?? resultRef?.paymentId ?? resultRef?.refundId ?? resultRef?.cancellationId
        ?? resultRef?.originalPaymentId ?? resultRef?.replacementPaymentId ?? null,
      request: existing?.request ?? {},
      durableState: status.state, state: 'idle', errorCode: null,
      resultCode: status.resultCode ?? null, result: resultRef, replay: false, updatedAt: Date.now(),
    };
    this.records.set(scope, record);
    this.version.update(value => value + 1);
  }

  unresolvedFor(organization: string, reservation: string): FinancialOperationRecord<unknown>[] {
    this.version();
    const prefix = this.scope(organization, reservation, 'payment').split('|payment')[0] + '|';
    return Array.from(this.records.values()).filter(record => record.scope.startsWith(prefix) &&
      this.isRecordUnresolved(record));
  }

  /** Blocks incompatible mutations for one reservation while any outcome is unresolved. */
  canMutate(organization: string, reservation: string, kind: FinancialOperationKind): boolean {
    const unresolved = this.unresolvedFor(organization, reservation);
    if (!unresolved.length) return true;
    const sameKind = unresolved.filter(record => record.kind === kind);
    if (sameKind.length !== 1) return false;
    return SAFE_REPLAY.includes(kind);
  }

  /**
   * Classifies a failed attempt without treating a 4xx replay response as proof that
   * the original write never committed. Only a confirmed successful replay clears state.
   */
  classifyFailure(organization: string, reservation: string, kind: FinancialOperationKind,
    errorCode: string | null, status: number, ambiguousTransport: boolean): void {
    const record = this.get(organization, reservation, kind);
    if (!record) return;
    if (record.replay || ambiguousTransport || status === 401 || status === 403) {
      this.update(this.scope(organization, reservation, kind), current => ({
        ...current, state: 'ambiguous', errorCode: errorCode ?? 'replay_failed',
      }));
      return;
    }
    this.clear(organization, reservation, kind);
  }

  clear(organization: string, reservation: string, kind: FinancialOperationKind): void {
    this.records.delete(this.scope(organization, reservation, kind));
    this.version.update(value => value + 1);
  }

  clearReservation(organization: string, reservation: string): void {
    const prefix = this.scope(organization, reservation, 'payment').split('|payment')[0] + '|';
    for (const key of Array.from(this.records.keys())) if (key.startsWith(prefix)) this.records.delete(key);
    this.version.update(value => value + 1);
  }

  private isRecordUnresolved(record: FinancialOperationRecord<unknown>): boolean {
    if (record.state !== 'idle' && (record.state === 'submitting' || record.state === 'ambiguous' || record.state === 'reconciling')) {
      return true;
    }
    return record.durableState === 'Prepared';
  }

  private put(scope: string, record: FinancialOperationRecord<unknown>): void {
    this.records.set(scope, record);
    this.version.update(value => value + 1);
  }

  private update(scope: string, change: (record: FinancialOperationRecord<unknown>) => FinancialOperationRecord<unknown>): void {
    const existing = this.records.get(scope);
    if (!existing) return;
    this.records.set(scope, { ...change(existing), updatedAt: Date.now() });
    this.version.update(value => value + 1);
  }
}
