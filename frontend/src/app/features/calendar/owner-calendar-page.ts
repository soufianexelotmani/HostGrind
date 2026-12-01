import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { toObservable, toSignal, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { catchError, EMPTY, map, of, switchMap } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { Preferences } from '../../core/config/preferences';
import { ErrorState, LoadingSpinner } from '../../shared/components/feedback';
import { PageHeader } from '../../shared/components/page-elements';
import { Page, PortfolioApi, PropertySummary } from '../properties/portfolio-api';
import { PortfolioContext } from '../properties/portfolio-context';
import { PortfolioPage } from '../properties/portfolio-page';
import { calendarCopy } from './calendar-copy';
import { addDates, businessToday, CalendarEvent, CalendarHold, CalendarSummary, CalendarView, calendarReasons,
  DateWindow, indicators, validIsoDate } from './calendar-models';
import { PropertyCalendar } from './property-calendar';

type CalendarFilters = { search: string; bookingSource: string; reservationStatus: string;
  includeCancelledReservations: boolean; includeCancelledBlocks: boolean; page: number; size: number };
type CalendarProblem = '' | 'error' | 'forbidden' | 'unauthorized' | 'missing';

@Component({
  selector: 'hg-owner-calendar-page',
  providers: [PortfolioContext],
  imports: [FormsModule, PageHeader, LoadingSpinner, ErrorState, PropertyCalendar],
  template: `
    <div class="portfolio-page">
      <hg-page-header [title]="c('portfolio')" [description]="ctx.label('ownerReservationReadOnly')" />
      <p class="owner-readonly-note" role="note">{{ ctx.label('ownerReservationReadOnly') }}</p>

      <form class="calendar-filters" aria-label="{{ ctx.label('filters') }}">
        <label>{{ ctx.label('property') }}
          <select [ngModel]="requestedPropertyId()" name="property" (ngModelChange)="changeProperty($event)">
            <option value="">{{ c('all') }}</option>
            @for (property of properties(); track property.id) { <option [value]="property.id">{{ property.name }}</option> }
          </select>
        </label>
        <label>{{ c('search') }}<input [ngModel]="filters().search" name="search" maxlength="120"
          (ngModelChange)="setFilter('search', $event)" /></label>
        <label>{{ c('source') }}
          <select [ngModel]="filters().bookingSource" name="source" (ngModelChange)="setFilter('bookingSource', $event)">
            <option value="">{{ c('all') }}</option><option value="0">{{ ctx.label('airbnb') }}</option>
            <option value="1">{{ ctx.label('booking') }}</option><option value="2">{{ ctx.label('direct') }}</option>
          </select>
        </label>
        <label>{{ c('status') }}
          <select [ngModel]="filters().reservationStatus" name="status" (ngModelChange)="setFilter('reservationStatus', $event)">
            <option value="">{{ c('all') }}</option>
            @for (status of statuses; track status) { <option [value]="status">{{ ctx.label(statusKey(status)) }}</option> }
          </select>
        </label>
        <label>{{ c('start') }}<input type="date" [ngModel]="window().startDate" name="start"
          (ngModelChange)="changeStart($event)" /></label>
        <label>{{ c('end') }}<input type="date" [ngModel]="window().endDate" name="end"
          (ngModelChange)="changeEnd($event)" /></label>
        <label>{{ ctx.label('pageSize') }}<input type="number" min="1" max="100" [ngModel]="filters().size" name="size"
          (ngModelChange)="setSize($event)" /></label>
        <label class="calendar-check"><input type="checkbox" [ngModel]="filters().includeCancelledReservations" name="cancelled"
          (ngModelChange)="setFilter('includeCancelledReservations', $event)" />{{ c('cancelled') }}</label>
        <label class="calendar-check"><input type="checkbox" [ngModel]="filters().includeCancelledBlocks" name="cancelledBlocks"
          (ngModelChange)="setFilter('includeCancelledBlocks', $event)" />{{ c('cancelledBlocks') }}</label>
        <button type="button" class="hg-secondary" (click)="refresh()">{{ c('refresh') }}</button>
      </form>

      <p class="calendar-range-note">{{ ctx.label('startDate') }}: {{ date(window().startDate) }} · {{ ctx.label('endDate') }}: {{ date(window().endDate) }}</p>

      @if (summaryError()) { <p role="alert">{{ c('failure') }}</p> }
      @if (summaryLoading()) { <hg-loading /> } @else if (summary(); as daily) {
        <section class="calendar-summary" aria-label="{{ c('summary') }}">
          @for (indicator of indicators; track indicator) { <div><span>{{ c(indicator) }}</span><bdi>{{ daily[indicator] }}</bdi></div> }
        </section>
      }

      @if (propertiesError()) { <p role="alert">{{ problemLabel(propertiesError()) }}</p> }
      @if (feedLoading()) { <hg-loading /> } @else if (feedError(); as error) { <hg-error-state [message]="problemLabel(error)" (retry)="refresh()" /> }
      @else if (data(); as calendar) {
        <section class="dashboard-panel" aria-label="{{ c('agenda') }}">
          @defer (on immediate) {
            <hg-property-calendar [day]="day()" [language]="preferences.language()" [events]="events()" [holds]="holds()"
              [readonly]="true" (windowChanged)="onWindowChanged($event)" (eventSelected)="openReservation($event)" />
          } @loading { <hg-loading /> }
        </section>

        <section class="calendar-agenda" aria-label="{{ c('agenda') }}">
          @for (event of events(); track event.id) {
            <article class="calendar-event">
              <button type="button" (click)="openReservation(event)">{{ event.title }}</button>
              <small>{{ event.startDate }} → {{ event.endDate }}</small>
            </article>
          } @empty { <p>{{ c('noEvents') }}</p> }
        </section>

        <section class="dashboard-panel" aria-label="{{ ctx.label('propertyInformation') }}">
          @for (property of calendar.properties.items; track property.id) { <div>{{ property.name }}</div> }
          @empty { <p>{{ c('empty') }}</p> }
          <nav class="calendar-pagination" aria-label="{{ ctx.label('page') }}">
            <button type="button" class="hg-secondary" [disabled]="calendar.properties.pageNumber <= 1" (click)="changePage(-1)">{{ ctx.label('previous') }}</button>
            <span>{{ ctx.label('page') }} {{ calendar.properties.pageNumber }} · {{ calendar.properties.total }}</span>
            <button type="button" class="hg-secondary" [disabled]="calendar.properties.pageNumber * calendar.properties.pageSize >= calendar.properties.total"
              (click)="changePage(1)">{{ ctx.label('next') }}</button>
          </nav>
        </section>
      }
    </div>`,
  styles: [`
    .calendar-filters { display: grid; grid-template-columns: repeat(auto-fit,minmax(12rem,1fr)); gap: .75rem; margin-block: 1rem; }
    .calendar-filters label { display: grid; gap: .25rem; } .calendar-filters input, .calendar-filters select { min-width: 0; }
    .calendar-check { display: flex !important; align-items: center; gap: .5rem; } .calendar-range-note { opacity: .8; }
    .calendar-summary { display: grid; grid-template-columns: repeat(auto-fit,minmax(10rem,1fr)); gap: .5rem; margin-block-end: 1rem; }
    .calendar-summary div, .calendar-event { display: grid; gap: .25rem; padding: .75rem; border: 1px solid var(--hg-border, #d8d8d8); border-radius: .5rem; }
    .calendar-agenda { display: grid; gap: .5rem; margin-block: 1rem; } .calendar-pagination { display: flex; flex-wrap: wrap; align-items: center; gap: .75rem; margin-block-start: 1rem; }
    .owner-readonly-note { opacity: .8; } .calendar-event { overflow-wrap: anywhere; }
  `],
})
export class OwnerCalendarPage extends PortfolioPage {
  protected readonly canManage = false;
  protected readonly preferences = inject(Preferences);
  private readonly auth = inject(AuthService);
  protected readonly requestedPropertyId = toSignal(this.route.paramMap.pipe(map(parameters => parameters.get('propertyId'))), { initialValue: null });
  protected readonly properties = signal<PropertySummary[]>([]);
  protected readonly propertiesReady = signal(false);
  protected readonly propertiesError = signal<CalendarProblem>('');
  protected readonly day = signal(businessToday());
  protected readonly window = signal<DateWindow>({ startDate: businessToday(), endDate: addDates(businessToday(), 30) });
  protected readonly filters = signal<CalendarFilters>({ search: '', bookingSource: '', reservationStatus: '',
    includeCancelledReservations: false, includeCancelledBlocks: false, page: 1, size: 30 });
  protected readonly data = signal<CalendarView | null>(null);
  protected readonly summary = signal<CalendarSummary | null>(null);
  protected readonly feedLoading = signal(false);
  protected readonly summaryLoading = signal(false);
  protected readonly feedError = signal<CalendarProblem>('');
  protected readonly summaryError = signal(false);
  protected readonly indicators = indicators;
  protected readonly statuses = [0, 1, 2, 3, 4, 5] as const;
  private readonly refreshVersion = signal(0);
  private generation = 0;
  private summaryGeneration = 0;

  protected readonly effectivePropertyId = computed(() => {
    const requested = this.requestedPropertyId();
    if (!requested || !this.propertiesReady()) return null;
    return this.properties().some(property => property.id === requested) ? requested : null;
  });
  protected readonly events = computed<CalendarEvent[]>(() => {
    const calendar = this.data();
    if (!calendar) return [];
    return [
      ...calendar.reservations.map(row => ({ id: 'reservation-' + row.id, propertyId: row.propertyId, startDate: row.checkInDate,
        endDate: row.checkOutDate, tone: 'source-' + row.source, reservation: row,
        title: `${row.reference} · ${this.ctx.label(this.sourceKey(row.source))} · ${this.ctx.label(this.statusKey(row.status))}` })),
      ...calendar.blocks.map(row => ({ id: 'block-' + row.id, propertyId: row.propertyId, startDate: row.startDate, endDate: row.endDate,
        tone: 'block-event', block: row, title: `${this.blockLabel(row.reason)} · ${this.ctx.label(row.status === 0 ? 'active' : 'cancelled')}` })),
    ].sort((left, right) => left.startDate.localeCompare(right.startDate));
  });
  protected readonly holds = computed<CalendarHold[]>(() => {
    const calendar = this.data();
    return calendar ? [...calendar.reservationHolds, ...calendar.blockHolds] : [];
  });

  constructor() {
    super();
    const propertyFeed = computed(() => ({ organization: this.ctx.organization(), session: this.auth.user()?.id ?? '' }));
    toObservable(propertyFeed).pipe(switchMap(({ organization, session }) => {
      this.clearPrivate(); this.properties.set([]); this.propertiesError.set('');
      if (!organization || !session) return EMPTY;
      return this.api.get<Page<PropertySummary>>(organization, 'properties', { size: 100, archived: false }).pipe(
        map(result => result.items),
        catchError(error => { this.propertiesError.set(problem(error)); return of([]); }),
      );
    }), takeUntilDestroyed()).subscribe(items => { this.properties.set(items); this.propertiesReady.set(true); });

    const feed = computed(() => ({ organization: this.ctx.organization(), session: this.auth.user()?.id ?? '',
      propertyId: this.effectivePropertyId(), requestedPropertyId: this.requestedPropertyId(), stay: this.window(),
      filters: this.filters(), version: this.refreshVersion(), propertiesReady: this.propertiesReady() }));
    toObservable(feed).pipe(switchMap(value => {
      this.clearPrivate();
      if (!value.organization || !value.session || !value.propertiesReady || !validWindow(value.stay)) return EMPTY;
      if (value.requestedPropertyId && !value.propertyId) { this.feedLoading.set(false); return EMPTY; }
      this.feedLoading.set(true);
      return this.api.get<CalendarView>(value.organization, 'calendar', {
        ...value.stay, ...this.calendarQuery(value.filters), propertyId: value.propertyId ?? undefined,
      }).pipe(catchError(error => { this.feedError.set(problem(error)); return of(null); }));
    }), takeUntilDestroyed()).subscribe(result => { this.data.set(result); this.feedLoading.set(false); });

    const summaryFeed = computed(() => ({ organization: this.ctx.organization(), session: this.auth.user()?.id ?? '',
      propertyId: this.effectivePropertyId(), requestedPropertyId: this.requestedPropertyId(), day: this.day(),
      search: this.filters().search, propertiesReady: this.propertiesReady(), version: this.refreshVersion() }));
    toObservable(summaryFeed).pipe(switchMap(value => {
      const generation = ++this.summaryGeneration;
      this.summary.set(null); this.summaryError.set(false);
      if (!value.organization || !value.session || !value.propertiesReady || !validIsoDate(value.day)) return EMPTY;
      if (value.requestedPropertyId && !value.propertyId) return EMPTY;
      this.summaryLoading.set(true);
      return this.api.get<CalendarSummary>(value.organization, 'calendar/summary', {
        date: value.day, propertyId: value.propertyId ?? undefined, search: value.search.trim() || undefined,
      }).pipe(
        map(result => { if (generation === this.summaryGeneration) this.summary.set(result); return result; }),
        catchError(() => { if (generation === this.summaryGeneration) this.summaryError.set(true); return of(null); }),
      );
    }), takeUntilDestroyed()).subscribe(() => { this.summaryLoading.set(false); });
    void this.start(() => Promise.resolve());
  }

  protected c(key: keyof typeof calendarCopy.en): string { return calendarCopy[this.preferences.language()][key]; }
  protected problemLabel(error: CalendarProblem): string {
    if (error === 'forbidden') return this.ctx.label('forbidden');
    if (error === 'unauthorized') return this.ctx.label('unauthorized');
    if (error === 'missing') return this.ctx.label('missing');
    return this.c('failure');
  }
  protected statusKey(status: number): string { return ['pending', 'confirmed', 'checkedIn', 'checkedOut', 'cancelled', 'noShow'][status] ?? 'unknown'; }
  protected sourceKey(source: number): string { return ['airbnb', 'booking', 'direct'][source] ?? 'unknown'; }
  protected blockLabel(reason: number | null): string {
    if (reason === null) return this.c('legacy');
    const key = calendarReasons[reason];
    return key ? this.c(key) : this.ctx.label('unknown');
  }
  protected date(value: string): string {
    if (!validIsoDate(value)) return this.ctx.label('unknown');
    return new Intl.DateTimeFormat(this.ctx.locale, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(value + 'T00:00:00Z'));
  }
  protected setFilter<K extends keyof CalendarFilters>(key: K, value: CalendarFilters[K]): void {
    this.filters.update(current => ({ ...current, [key]: value, page: 1 }));
  }
  protected setSize(value: number | string): void { this.setFilter('size', clampSize(value)); }
  protected changeProperty(value: string): void { void this.router.navigate(value ? ['/owner/calendar', value] : ['/owner/calendar'], { queryParams: this.query }); }
  protected changeStart(value: string): void { if (!validIsoDate(value)) return; this.window.update(current => ({ ...current, startDate: value })); this.setFilter('page', 1); }
  protected changeEnd(value: string): void { if (!validIsoDate(value)) return; this.window.update(current => ({ ...current, endDate: value })); this.setFilter('page', 1); }
  protected changePage(delta: number): void { this.filters.update(current => ({ ...current, page: Math.max(1, current.page + delta) })); }
  protected refresh(): void { this.refreshVersion.update(value => value + 1); }
  protected onWindowChanged(value: DateWindow): void {
    if (!validIsoDate(value.startDate) || !validIsoDate(value.endDate) || value.endDate <= value.startDate) return;
    this.window.set(value); this.setFilter('page', 1); this.day.set(value.startDate);
  }
  protected openReservation(event: CalendarEvent): void {
    const id = event.reservation?.id;
    if (!id || !this.organization) return;
    void this.router.navigate(['/owner/reservations', id], { queryParams: this.query });
  }
  private clearPrivate(): void {
    this.generation++; this.data.set(null); this.summary.set(null); this.feedError.set(''); this.summaryError.set(false);
    this.feedLoading.set(false); this.summaryLoading.set(false);
  }
  private calendarQuery(filters: CalendarFilters) {
    return { search: filters.search.trim() || undefined, bookingSource: filters.bookingSource || undefined,
      reservationStatus: filters.reservationStatus || undefined, includeCancelledReservations: filters.includeCancelledReservations,
      includeCancelledBlocks: filters.includeCancelledBlocks, page: Math.max(1, filters.page), size: clampSize(filters.size) };
  }
}

function validWindow(value: DateWindow): boolean { return validIsoDate(value.startDate) && validIsoDate(value.endDate) && value.endDate > value.startDate; }
function clampSize(value: number | string): number { const number = Number(value); return Number.isFinite(number) ? Math.min(100, Math.max(1, Math.trunc(number))) : 30; }
function problem(error: unknown): CalendarProblem {
  if (!(error instanceof HttpErrorResponse)) return 'error';
  if (error.status === 401) return 'unauthorized';
  if (error.status === 403) return 'forbidden';
  if (error.status === 404) return 'missing';
  return 'error';
}
