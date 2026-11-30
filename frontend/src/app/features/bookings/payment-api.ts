import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { PortfolioApi } from '../properties/portfolio-api';
import {
  FileView, FinancialSummaryView, PaymentCorrectionWrite, PaymentView, PaymentWrite,
} from './payment-models';

/** Typed access to the accepted reservation payment endpoints. No financial calculation happens here. */
@Injectable({ providedIn: 'root' })
export class PaymentApi {
  private readonly http = inject(HttpClient);
  private readonly portfolio = inject(PortfolioApi);

  private route(organization: string, reservation: string, suffix = ''): string {
    return this.portfolio.path(organization, `reservations/${encodeURIComponent(reservation)}${suffix}`);
  }

  summary(organization: string, reservation: string): Observable<FinancialSummaryView> {
    return this.http.get<FinancialSummaryView>(this.route(organization, reservation, '/financial-summary'));
  }

  list(organization: string, reservation: string, page = 1, size = 20): Observable<PaymentView[]> {
    return this.http.get<PaymentView[]>(this.route(organization, reservation, '/payments'), {
      params: new HttpParams().set('page', page).set('size', size),
    });
  }

  create(organization: string, reservation: string, write: PaymentWrite): Observable<PaymentView> {
    return this.http.post<PaymentView>(this.route(organization, reservation, '/payments'), write);
  }

  correct(organization: string, reservation: string, write: PaymentCorrectionWrite): Observable<PaymentView> {
    return this.http.post<PaymentView>(this.route(organization, reservation, `/payments/${write.paymentId}/correct`), write);
  }

  reverse(organization: string, reservation: string, paymentId: string, reason: string): Observable<void> {
    return this.http.post<void>(this.route(organization, reservation, `/payments/${paymentId}/reverse`), { reason });
  }

  uploadEvidence(organization: string, reservation: string, paymentId: string, file: File): Observable<FileView> {
    const body = new FormData();
    body.append('file', file);
    return this.http.post<FileView>(this.route(organization, reservation, `/payments/${paymentId}/evidence`), body);
  }

  evidence(organization: string, reservation: string, paymentId: string): Observable<Blob> {
    return this.http.get(this.route(organization, reservation, `/payments/${paymentId}/evidence`), {
      responseType: 'blob',
    });
  }
}
