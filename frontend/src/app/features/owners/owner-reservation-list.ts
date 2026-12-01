import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { debounceTime, distinctUntilChanged, firstValueFrom } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { DataTable, TableColumn, TableSort } from '../../shared/components/data-table';
import { ErrorState, LoadingSpinner } from '../../shared/components/feedback';
import { EmptyState, PageHeader } from '../../shared/components/page-elements';
import { PropertySummary } from '../properties/portfolio-api';
import { PortfolioContext } from '../properties/portfolio-context';
import { PortfolioPage } from '../properties/portfolio-page';
import {
  BookingSource, OwnerReservationSummary, OwnerReservationPortalApi, PaymentStatus, ReservationStatus,
} from './owner-reservation-api';

const sources = [0, 1, 2] as const;
const statuses = [0, 1, 2, 3, 4, 5] as const;
const payments = [0, 1, 2, 3, 4] as const;

@Component({
  selector: 'hg-owner-reservation-list',
  providers: [PortfolioContext],
  imports: [ReactiveFormsModule, DataTable, PageHeader, LoadingSpinner, ErrorState, EmptyState],
  styleUrl: '../properties/portfolio-page.scss',
  template: `
    <div class="portfolio-page">
      @if (ready()) {
        <hg-page-header [title]="ctx.label('myReservations')" [description]="ctx.label('ownerReservationReadOnly')"/>
        @if (organization) {
          <form class="portfolio-toolbar owner-reservation-filters" [formGroup]="controls" (ngSubmit)="applyNow()">
            <label>{{ ctx.label('property') }} <select formControlName="property">
              <option value="">{{ ctx.label('all') }}</option>
              @for (property of properties(); track property.id) { <option [value]="property.id">{{ property.name }}</option> }
            </select></label>
            <label>{{ ctx.label('source') }} <select formControlName="source">
              <option value="">{{ ctx.label('all') }}</option>
              @for (source of sourceOptions(); track source.value) { <option [value]="source.value">{{ source.label }}</option> }
            </select></label>
            <label>{{ ctx.label('status') }} <select formControlName="status">
              <option value="">{{ ctx.label('all') }}</option>
              @for (status of statusOptions(); track status.value) { <option [value]="status.value">{{ status.label }}</option> }
            </select></label>
            <label>{{ ctx.label('paymentStatus') }} <select formControlName="paymentStatus">
              <option value="">{{ ctx.label('all') }}</option>
              @for (payment of paymentOptions(); track payment.value) { <option [value]="payment.value">{{ payment.label }}</option> }
            </select></label>
            <label>{{ ctx.label('arrivalFrom') }} <input type="date" formControlName="arrivalFrom"></label>
            <label>{{ ctx.label('arrivalTo') }} <input type="date" formControlName="arrivalTo"></label>
            <label>{{ ctx.label('departureFrom') }} <input type="date" formControlName="departureFrom"></label>
            <label>{{ ctx.label('departureTo') }} <input type="date" formControlName="departureTo"></label>
            <button class="hg-secondary" type="button" (click)="clearFilters()">{{ ctx.label('clearFilters') }}</button>
          </form>
          <hg-data-table [columns]="columns()" [rows]="rows()" [trackRow]="track" [label]="ctx.label('myReservations')"
            [page]="page()" [pageSize]="pageSize()" [total]="total()" [search]="controls.controls.reference.value" [sort]="sort()"
            [state]="busy() ? 'loading' : problem() ? 'error' : 'ready'" [actionLabel]="ctx.label('open')"
            (searchChanged)="changeSearch($event)" (sortChanged)="changeSort($event)" (pageChanged)="changePage($event)"
            (retry)="reload()" (rowSelected)="open($event)"/>
          @if (!busy() && !problem() && !rows().length) {
            <hg-empty-state [title]="ctx.label(hasFilters() ? 'filteredEmpty' : 'noReservations')"
              [description]="ctx.label(hasFilters() ? 'filteredEmptyHelp' : 'noReservationsHelp')"/>
          }
          @if (problem(); as error) { <hg-error-state [message]="ctx.label(error)" (retry)="reload()"/> }
        } @else { <hg-empty-state [title]="ctx.label('noOrganization')"/> }
      } @else if (problem(); as error) { <hg-error-state [message]="ctx.label(error)" [retryable]="false"/> }
      @else { <hg-loading/> }
    </div>`,
})
export class OwnerReservationList extends PortfolioPage {
  protected readonly rows = signal<OwnerReservationSummary[]>([]);
  protected readonly properties = signal<PropertySummary[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly sort = signal<TableSort | null>(null);
  protected readonly sources = sources;
  protected readonly track = (row: OwnerReservationSummary) => row.id;
  private generation = 0;
  private readonly reservations = inject(OwnerReservationPortalApi);
  private readonly auth = inject(AuthService);
  protected readonly controls = inject(FormBuilder).nonNullable.group({
    property: '', source: '', status: '', paymentStatus: '', reference: '',
    arrivalFrom: '', arrivalTo: '', departureFrom: '', departureTo: '',
  });
  protected readonly columns = computed<TableColumn<OwnerReservationSummary>[]>(() => [
    { key: 'reference', label: this.ctx.label('reference'), value: row => row.reference, sortable: true },
    { key: 'propertyName', label: this.ctx.label('property'), value: row => row.propertyName },
    { key: 'source', label: this.ctx.label('source'), value: row => this.ctx.label(sourceKey(row.source)) },
    { key: 'arrival', label: this.ctx.label('arrival'), value: row => this.date(row.checkInDate), sortable: true },
    { key: 'departure', label: this.ctx.label('departure'), value: row => this.date(row.checkOutDate), sortable: true },
    { key: 'status', label: this.ctx.label('status'), value: row => this.ctx.label(statusKey(row.status)) },
    { key: 'paymentStatus', label: this.ctx.label('paymentStatus'), value: row => this.ctx.label(paymentStatusKey(row.paymentStatus)) },
    { key: 'net', label: this.ctx.label('netAmount'), value: row => this.money(row.netAmount, this.currency(row)) },
  ]);
  protected readonly sourceOptions = computed(() => sources.map(value => ({ value: String(value), label: this.ctx.label(sourceKey(value)) })));
  protected readonly statusOptions = computed(() => statuses.map(value => ({ value: String(value), label: this.ctx.label(statusKey(value)) })));
  protected readonly paymentOptions = computed(() => payments.map(value => ({ value: String(value), label: this.ctx.label(paymentStatusKey(value)) })));
  protected readonly hasFilters = computed(() => Object.values(this.controls.getRawValue()).some(value => value !== '') || !!this.sort());

  constructor() {
    super();
    this.controls.valueChanges.pipe(debounceTime(300), distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
      takeUntilDestroyed()).subscribe(() => { this.page.set(1); void this.reload(); });
    effect(() => {
      const organization = this.ctx.organization();
      const user = this.auth.user();
      this.ready();
      if (!organization || !user) { untracked(() => this.clearPrivate()); return; }
      untracked(() => { this.clearPrivate(); void this.loadScope(); });
    });
    void this.start(() => this.loadScope());
  }

  protected applyNow(): void { this.page.set(1); void this.reload(); }
  protected reload(): void { void this.reloadAsync(); }
  protected changePage(page: number): void { this.page.set(page); void this.reloadAsync(); }
  protected changeSearch(value: string): void { this.controls.controls.reference.setValue(value); }
  protected changeSort(value: TableSort): void { this.sort.set(value); this.page.set(1); void this.reloadAsync(); }
  protected open(row: OwnerReservationSummary): void {
    void this.router.navigate(['/owner/reservations', row.id], { queryParams: this.query });
  }
  protected clearFilters(): void { this.controls.reset(); this.sort.set(null); this.page.set(1); void this.reloadAsync(); }
  protected date(value: string | null): string { return this.formatDate(value); }

  private async loadScope(): Promise<void> {
    const organization = this.organization;
    const generation = ++this.generation;
    this.problem.set(''); this.busy.set(true);
    try {
      const [properties, reservations] = await Promise.all([
        firstValueFrom(this.api.get<{ items: PropertySummary[]; total: number; pageNumber: number; pageSize: number }>(
          organization, 'properties', { size: 100, archived: false })),
        firstValueFrom(this.reservations.list(organization, this.filters(), this.page(), this.pageSize(), this.sortParam())),
      ]);
      if (generation !== this.generation || organization !== this.organization) return;
      this.properties.set(properties.items);
      const selected = this.controls.controls.property.value;
      if (selected && !properties.items.some(property => property.id === selected)) this.controls.controls.property.setValue('', { emitEvent: false });
      this.setPage(reservations.items, reservations.total, reservations.pageNumber, reservations.pageSize);
    } catch {
      if (generation === this.generation) { this.rows.set([]); this.total.set(0); this.problem.set('error'); }
    } finally { if (generation === this.generation) this.busy.set(false); }
  }

  private async reloadAsync(): Promise<void> {
    const organization = this.organization;
    if (!organization) { this.clearPrivate(); return; }
    const generation = ++this.generation;
    this.problem.set(''); this.busy.set(true);
    try {
      const result = await firstValueFrom(this.reservations.list(organization, this.filters(), this.page(), this.pageSize(), this.sortParam()));
      if (generation !== this.generation || organization !== this.organization) return;
      this.setPage(result.items, result.total, result.pageNumber, result.pageSize);
    } catch { if (generation === this.generation) { this.rows.set([]); this.total.set(0); this.problem.set('error'); } }
    finally { if (generation === this.generation) this.busy.set(false); }
  }

  private filters(): { property?: string; source?: BookingSource; status?: ReservationStatus; paymentStatus?: PaymentStatus;
    arrivalFrom?: string; arrivalTo?: string; departureFrom?: string; departureTo?: string; reference?: string } {
    const value = this.controls.getRawValue();
    return {
      property: value.property || undefined,
      source: mapSource(value.source), status: mapStatus(value.status), paymentStatus: mapPayment(value.paymentStatus),
      arrivalFrom: value.arrivalFrom || undefined, arrivalTo: value.arrivalTo || undefined,
      departureFrom: value.departureFrom || undefined, departureTo: value.departureTo || undefined,
      reference: value.reference.trim() || undefined,
    };
  }

  private sortParam(): string | undefined {
    const sort = this.sort();
    if (!sort) return undefined;
    const key = sort.key === 'arrival' ? 'arrival' : sort.key === 'departure' ? 'departure' : sort.key === 'reference' ? 'reference' : undefined;
    if (!key) return undefined;
    const descending = sort.direction === 'desc';
    if (key === 'arrival') return descending ? '-arrival' : 'arrival';
    if (key === 'departure') return descending ? '-departure' : 'departure';
    return descending ? '-reference' : 'reference';
  }

  private setPage(items: OwnerReservationSummary[], total: number, pageNumber: number, pageSize: number): void {
    this.rows.set(items); this.total.set(total); this.page.set(pageNumber || 1); this.pageSize.set(pageSize || this.pageSize());
  }

  private clearPrivate(): void {
    this.generation++; this.rows.set([]); this.properties.set([]); this.total.set(0); this.page.set(1); this.sort.set(null);
    this.problem.set(''); this.message.set(''); this.busy.set(false);
  }

  private money(value: number | null, currency: string): string {
    if (value === null || value === undefined) return this.ctx.label('unknown');
    return new Intl.NumberFormat(this.ctx.locale, { style: 'currency', currency }).format(value);
  }

  private currency(row: OwnerReservationSummary): string { void row; return 'MAD'; }

  private formatDate(value: string | null): string {
    if (!value) return this.ctx.label('unknown');
    const date = new Date(value.includes('T') ? value : value + 'T00:00:00');
    return Number.isNaN(date.getTime()) ? this.ctx.label('unknown') : new Intl.DateTimeFormat(this.ctx.locale, { dateStyle: 'medium' }).format(date);
  }
}

function sourceKey(source: number): string { return ['airbnb', 'booking', 'direct'][source] ?? 'unknown'; }
function statusKey(status: number): string { return ['pending', 'confirmed', 'checkedIn', 'checkedOut', 'cancelled', 'noShow'][status] ?? 'unknown'; }
function paymentStatusKey(status: number): string { return ['unpaid', 'partiallyPaid', 'paid', 'partiallyRefunded', 'refunded'][status] ?? 'unknown'; }
function mapSource(value: string): BookingSource | undefined { return value === '0' || value === '1' || value === '2' ? Number(value) as BookingSource : undefined; }
function mapStatus(value: string): ReservationStatus | undefined { return ['0', '1', '2', '3', '4', '5'].includes(value) ? Number(value) as ReservationStatus : undefined; }
function mapPayment(value: string): PaymentStatus | undefined { return ['0', '1', '2', '3', '4'].includes(value) ? Number(value) as PaymentStatus : undefined; }
