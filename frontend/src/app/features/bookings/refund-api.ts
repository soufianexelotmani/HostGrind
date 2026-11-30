import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { PortfolioApi } from '../properties/portfolio-api';
import { FileView } from './payment-models';
import { RefundView, RefundWrite } from './refund-models';

/** Typed access to the accepted reservation refund endpoints. */
@Injectable({ providedIn: 'root' })
export class RefundApi {
  private readonly http = inject(HttpClient);
  private readonly portfolio = inject(PortfolioApi);

  private route(organization: string, reservation: string, suffix = ''): string {
    return this.portfolio.path(organization, `reservations/${encodeURIComponent(reservation)}${suffix}`);
  }

  list(organization: string, reservation: string, page = 1, size = 20): Observable<RefundView[]> {
    return this.http.get<RefundView[]>(this.route(organization, reservation, '/refunds'), {
      params: { page, size },
    });
  }

  create(organization: string, reservation: string, write: RefundWrite): Observable<RefundView> {
    return this.http.post<RefundView>(this.route(organization, reservation, '/refunds'), write);
  }

  uploadEvidence(organization: string, reservation: string, refundId: string, file: File): Observable<FileView> {
    const body = new FormData();
    body.append('file', file);
    return this.http.post<FileView>(this.route(organization, reservation, `/refunds/${refundId}/evidence`), body);
  }

  evidence(organization: string, reservation: string, refundId: string): Observable<Blob> {
    return this.http.get(this.route(organization, reservation, `/refunds/${refundId}/evidence`), {
      responseType: 'blob',
    });
  }
}
