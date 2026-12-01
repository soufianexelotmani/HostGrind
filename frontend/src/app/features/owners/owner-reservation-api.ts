import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { catchError, Observable, of, throwError } from 'rxjs';
import { Page, PortfolioApi } from '../properties/portfolio-api';
import { FinancialSummaryView } from '../bookings/payment-models';

/** Numeric values mirror backend BookingSource. No business calculation occurs in this client. */
export type BookingSource = 0 | 1 | 2;
export type ReservationStatus = 0 | 1 | 2 | 3 | 4 | 5;
export type PaymentStatus = 0 | 1 | 2 | 3 | 4;
export type PropertyStatus = 0 | 1 | 2;
export type CancellationInitiator = 0 | 1 | 2 | 3 | 4;

export const OwnerBookingSource = { Airbnb: 0, BookingCom: 1, Direct: 2 } as const;
export const OwnerReservationStatus = { Pending: 0, Confirmed: 1, CheckedIn: 2, CheckedOut: 3, Cancelled: 4, NoShow: 5 } as const;
export const OwnerPaymentStatus = { Unpaid: 0, PartiallyPaid: 1, Paid: 2, PartiallyRefunded: 3, Refunded: 4 } as const;
export const OwnerPropertyStatus = { Active: 0, Inactive: 1, Archived: 2 } as const;
export const OwnerCancellationInitiator = { Guest: 0, Manager: 1, Owner: 2, Platform: 3, Other: 4 } as const;

export interface OwnerReservationSummary {
  id: string;
  reference: string;
  propertyId: string;
  propertyName: string;
  source: BookingSource;
  checkInDate: string;
  checkOutDate: string;
  status: ReservationStatus;
  paymentStatus: PaymentStatus;
  netAmount: number;
}

export interface OwnerPropertyView {
  id: string;
  reference: string;
  name: string;
  address: string;
  city: string;
  status: PropertyStatus;
}

export interface OwnerCancellationView {
  id: string;
  initiator: CancellationInitiator;
  cancelledAt: string;
  recordedAt: string;
  retainedFee: number;
  actualPlatformFees: number | null;
  netCancellationRevenue: number | null;
  cancellationCommission: number | null;
  outstandingBalance: number | null;
  refundPayable: number | null;
  availabilityReleasedFrom: string | null;
}

export interface OwnerReservationDetail {
  summary: OwnerReservationSummary;
  property: OwnerPropertyView;
  adults: number;
  children: number;
  nightCount: number;
  currency: 'MAD';
  originalGrossAmount: number | null;
  originalPlatformFees: number | null;
  originalNetPlatformRevenue: number | null;
  commissionRateSnapshot: number | null;
  originalCommissionAmount: number | null;
  confirmationDate: string | null;
  actualCheckInAt: string | null;
  actualCheckOutAt: string | null;
  availabilityReleasedFrom: string | null;
  financial: FinancialSummaryView;
  cancellation: OwnerCancellationView | null;
}

export interface OwnerLifecycleView {
  status: ReservationStatus;
  businessDate: string;
  confirmationDate: string | null;
  confirmedAt: string | null;
  actualCheckInAt: string | null;
  actualCheckOutAt: string | null;
  availabilityReleasedFrom: string | null;
  availabilityReleasedAt: string | null;
}

export interface OwnerLifecycleEvent {
  id: string;
  action: string | null;
  previousStatus: ReservationStatus;
  status: ReservationStatus;
  recordedAt: string;
  effectiveAt: string | null;
  releasedFrom: string | null;
}

export type PaymentMethod = 0 | 1 | 2 | 3 | 4;
export type SettlementParty = 0 | 1 | 2 | 3 | 4;

export interface OwnerPaymentView {
  id: string;
  amount: number;
  currency: 'MAD';
  paidOn: string;
  recordedAt: string;
  method: PaymentMethod;
  receiver: SettlementParty;
  isReversed: boolean;
  reversesPaymentId: string | null;
  replacedByPaymentId: string | null;
  hasEvidence: boolean;
}

export interface OwnerRefundView {
  id: string;
  amount: number;
  currency: 'MAD';
  refundedOn: string;
  recordedAt: string;
  payer: SettlementParty;
  method: PaymentMethod;
  isReversed: boolean;
  reversedByRefundId: string | null;
  hasEvidence: boolean;
}

export interface OwnerReservationFilter {
  property?: string;
  source?: BookingSource;
  status?: ReservationStatus;
  paymentStatus?: PaymentStatus;
  arrivalFrom?: string;
  arrivalTo?: string;
  departureFrom?: string;
  departureTo?: string;
  reference?: string;
}

/** Dedicated read-only Owner reservation portal API. No Manager DTOs, no financial mutations, no evidence upload. */
@Injectable({ providedIn: 'root' })
export class OwnerReservationPortalApi {
  private readonly portfolio = inject(PortfolioApi);
  private readonly http = inject(HttpClient);

  list(organization: string, filter: OwnerReservationFilter = {}, page = 1, size = 20, sort?: string): Observable<Page<OwnerReservationSummary>> {
    return this.portfolio.get<Page<OwnerReservationSummary>>(organization, 'owner/reservations', {
      ...filter,
      page: Math.max(1, page),
      size: Math.min(100, Math.max(1, size)),
      sort,
    });
  }

  detail(organization: string, id: string): Observable<OwnerReservationDetail> {
    return this.portfolio.get<OwnerReservationDetail>(organization, 'owner/reservations/' + encodeURIComponent(id));
  }

  lifecycle(organization: string, id: string): Observable<OwnerLifecycleView> {
    return this.portfolio.get<OwnerLifecycleView>(organization, `owner/reservations/${encodeURIComponent(id)}/lifecycle`);
  }

  lifecycleHistory(organization: string, id: string, page = 1, size = 50): Observable<Page<OwnerLifecycleEvent>> {
    return this.portfolio.get<Page<OwnerLifecycleEvent>>(organization, `owner/reservations/${encodeURIComponent(id)}/lifecycle/history`, { page, size });
  }

  financialSummary(organization: string, id: string): Observable<FinancialSummaryView> {
    return this.portfolio.get<FinancialSummaryView>(organization, `owner/reservations/${encodeURIComponent(id)}/financial-summary`);
  }

  payments(organization: string, id: string, page = 1, size = 20): Observable<Page<OwnerPaymentView>> {
    return this.portfolio.get<Page<OwnerPaymentView>>(organization, `owner/reservations/${encodeURIComponent(id)}/payments`, {
      page: Math.max(1, page), size: Math.min(100, Math.max(1, size)),
    });
  }

  refunds(organization: string, id: string, page = 1, size = 20): Observable<Page<OwnerRefundView>> {
    return this.portfolio.get<Page<OwnerRefundView>>(organization, `owner/reservations/${encodeURIComponent(id)}/refunds`, {
      page: Math.max(1, page), size: Math.min(100, Math.max(1, size)),
    });
  }

  cancellation(organization: string, id: string): Observable<OwnerCancellationView | null> {
    return this.portfolio.get<OwnerCancellationView | null>(organization, `owner/reservations/${encodeURIComponent(id)}/cancellation`)
      .pipe(catchError(error => error instanceof HttpErrorResponse && error.status === 404 ? of(null) : throwError(() => error)));
  }

  paymentEvidence(organization: string, reservationId: string, paymentId: string): Observable<Blob> {
    return this.http.get(
      `/api/v1/organizations/${encodeURIComponent(organization)}/reservations/${encodeURIComponent(reservationId)}/payments/${encodeURIComponent(paymentId)}/evidence`,
      { responseType: 'blob' });
  }

  refundEvidence(organization: string, reservationId: string, refundId: string): Observable<Blob> {
    return this.http.get(
      `/api/v1/organizations/${encodeURIComponent(organization)}/reservations/${encodeURIComponent(reservationId)}/refunds/${encodeURIComponent(refundId)}/evidence`,
      { responseType: 'blob' });
  }
}
