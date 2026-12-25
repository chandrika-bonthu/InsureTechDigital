import { HttpClient } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable, timeout } from 'rxjs';

export interface HistoryEntry {
  fromStatus: string | null;
  toStatus: string;
  changedAt: string;
  changedBy: string;
  reason?: string;
}

export interface NotificationJob {
  id: string;
  transition: string;
  state: string;
  attemptCount: number;
  queuedAt: string;
  deliveredAt?: string;
  nextAttemptAt?: string;
  error?: string;
}

export interface Claim {
  id: string;
  customerName: string;
  policyNumber: string;
  status: string;
  allowedStatuses: string[];
  rejectionReason?: string;
  version: number;
  updatedAt: string;
  history: HistoryEntry[];
  notifications: NotificationJob[];
}

export interface CustomerClaim {
  id: string;
  status: string;
  rejectionReason?: string;
  updatedAt: string;
  history: { status: string; changedAt: string }[];
}

@Injectable({ providedIn: 'root' })
export class ClaimsService {
  private readonly baseUrl = 'http://localhost:5110/api';

  constructor(private http: HttpClient) {}

  list() {
    return this.withTimeout(this.http.get<Claim[]>(`${this.baseUrl}/claims`));
  }

  get(id: string) {
    return this.withTimeout(this.http.get<Claim>(`${this.baseUrl}/claims/${encodeURIComponent(id)}`));
  }

  getCustomer(id: string) {
    return this.withTimeout(
      this.http.get<CustomerClaim>(`${this.baseUrl}/claims/${encodeURIComponent(id)}/customer`)
    );
  }

  changeStatus(
    id: string,
    status: string,
    version: number,
    rejectionReason: string | undefined,
    adjusterId: string
  ) {
    return this.withTimeout(this.http.patch<Claim>(
      `${this.baseUrl}/claims/${encodeURIComponent(id)}/status`,
      { status, version, rejectionReason },
      { observe: 'response', headers: { 'X-Demo-Adjuster': adjusterId } }
    ));
  }

  updateContactAddress(id: string, contactAddress: string, adjusterId: string) {
    return this.withTimeout(this.http.patch<Claim>(
      `${this.baseUrl}/claims/${encodeURIComponent(id)}/contact`,
      { contactAddress },
      { headers: { 'X-Demo-Adjuster': adjusterId } }
    ));
  }

  getContactAddress(id: string, adjusterId: string) {
    return this.withTimeout(this.http.get<{ contactAddress: string | null }>(
      `${this.baseUrl}/claims/${encodeURIComponent(id)}/contact`,
      { headers: { 'X-Demo-Adjuster': adjusterId } }
    ));
  }

  retryNotification(id: string, notificationId: string, adjusterId: string) {
    return this.withTimeout(this.http.post<Claim>(
      `${this.baseUrl}/claims/${encodeURIComponent(id)}/notifications/${encodeURIComponent(notificationId)}/retry`,
      {},
      { headers: { 'X-Demo-Adjuster': adjusterId } }
    ));
  }

  private withTimeout<T>(request: Observable<T>): Observable<T> {
    return request.pipe(timeout({ first: 10_000 }));
  }
}
