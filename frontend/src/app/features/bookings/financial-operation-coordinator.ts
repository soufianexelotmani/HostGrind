import { Injectable, inject, signal } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';

export type FinancialOperationKind = 'payment' | 'correction' | 'reversal' | 'cancellation' | 'refund';
export type FinancialOperationState = 'submitting' | 'success' | 'rejected' | 'ambiguous' | 'reconciling';

export interface FinancialOperationRecord<T = unknown> {
  readonly scope: string;
  readonly organization: string;
  readonly reservation: string;
  readonly kind: FinancialOperationKind;
  readonly key: string | null;
  readonly request: T;
  readonly state: FinancialOperationState;
  readonly errorCode: string | null;
  readonly replay: boolean;
  readonly updatedAt: number;
}

/** Endpoints whose accepted replay contract permits retrying the exact original request. */
const SAFE_REPLAY: readonly FinancialOperationKind[] = ['payment', 'refund', 'cancellation'];

/**
 * In-memory registry for financial writes whose outcome is not yet definitive.
 * It is intentionally process-scoped: a full browser reload cannot be reconciled
 * from the accepted API and must be reported as a limitation.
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
    return (this.records.get(this.scope(organization, reservation, kind)) as FinancialOperationRecord<T> | undefined) ?? null;
  }

  isUnresolved(organization: string, reservation: string, kind: FinancialOperationKind): boolean {
    const state = this.get(organization, reservation, kind)?.state;
    return state === 'submitting' || state === 'ambiguous' || state === 'reconciling';
  }

  begin<T>(organization: string, reservation: string, kind: FinancialOperationKind, key: string | null,
    request: T, replay = false): void {
    this.put(this.scope(organization, reservation, kind), {
      scope: this.scope(organization, reservation, kind), organization, reservation, kind, key,
      request, state: 'submitting', errorCode: null, replay, updatedAt: Date.now(),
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

  unresolvedFor(organization: string, reservation: string): FinancialOperationRecord<unknown>[] {
    this.version();
    const prefix = this.scope(organization, reservation, 'payment').split('|payment')[0] + '|';
    return Array.from(this.records.values()).filter(record => record.scope.startsWith(prefix) &&
      (record.state === 'submitting' || record.state === 'ambiguous' || record.state === 'reconciling'));
  }

  /** Blocks incompatible mutations for one reservation while any outcome is unresolved. */
  canMutate(organization: string, reservation: string, kind: FinancialOperationKind): boolean {
    const unresolved = this.unresolvedFor(organization, reservation);
    if (!unresolved.length) return true;
    if (unresolved.length === 1 && unresolved[0].kind === kind && SAFE_REPLAY.includes(kind)) return true;
    return false;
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

  reconciling(organization: string, reservation: string, kind: FinancialOperationKind): void {
    this.update(this.scope(organization, reservation, kind), record => ({ ...record, state: 'reconciling' }));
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
