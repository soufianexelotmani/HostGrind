import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { PortfolioApi } from '../properties/portfolio-api';
import { CancellationView, CancellationWrite } from './cancellation-models';

/** Typed access to the accepted cancellation contract. No preview endpoint exists. */
@Injectable({ providedIn: 'root' })
export class CancellationApi {
  private readonly http = inject(HttpClient);
  private readonly portfolio = inject(PortfolioApi);

  private route(organization: string, reservation: string, suffix = ''): string {
    return this.portfolio.path(organization, `reservations/${encodeURIComponent(reservation)}${suffix}`);
  }

  submit(organization: string, reservation: string, write: CancellationWrite): Observable<CancellationView> {
    return this.http.post<CancellationView>(this.route(organization, reservation, '/cancel'), write);
  }

  details(organization: string, reservation: string): Observable<CancellationView> {
    return this.http.get<CancellationView>(this.route(organization, reservation, '/cancellation'));
  }
}
