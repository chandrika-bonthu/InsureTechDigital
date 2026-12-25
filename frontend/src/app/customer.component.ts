import { CommonModule, DatePipe } from '@angular/common';
import { afterNextRender, ChangeDetectorRef, Component, OnDestroy } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { ClaimsService, CustomerClaim } from './claims.service';

@Component({
  standalone: true,
  imports: [CommonModule, DatePipe],
  template: `
    <main class="customer" [attr.aria-busy]="loading || refreshing">
      <div class="page-status">
        <p role="status" aria-live="polite" *ngIf="loading">Loading claim status...</p>
        <p role="status" aria-live="polite" *ngIf="refreshing">Refreshing claim status...</p>
        <div class="refresh-row" *ngIf="claim">
          <p>Last checked: {{ lastChecked | date:'mediumTime' }}</p>
          <button type="button" class="refresh" [disabled]="refreshing" (click)="load()">
            {{ refreshing ? 'Refreshing...' : 'Refresh status' }}
          </button>
        </div>
      </div>

      <div class="error" role="alert" *ngIf="error">
        <p>{{ error }}</p>
        <button type="button" class="refresh" (click)="load()">Try again</button>
      </div>

      <section class="card" *ngIf="claim" aria-labelledby="claim-heading">
        <p class="eyebrow">Claim status</p>
        <h1 id="claim-heading">{{ claim.id }}</h1>
        <div class="current">
          <span>Current status</span>
          <div>
            <strong>{{ statusSummary(claim.status) }}</strong>
            <small>{{ claim.status }}</small>
          </div>
        </div>
        <p class="rejected" *ngIf="claim.status === 'Rejected'">
          {{ claim.rejectionReason || 'This claim was not approved.' }}
        </p>
        <p class="claim-updated">Claim updated: {{ claim.updatedAt | date:'medium' }}</p>

        <h2>Claim progress</h2>
        <ol class="timeline" aria-label="Claim status history">
          <li *ngFor="let step of progressEvents"
              [class.current]="step.current"
              [attr.aria-current]="step.current ? 'step' : null">
            <span class="marker" aria-hidden="true"></span>
            <div class="event">
              <div class="event-heading">
                <strong>{{ statusSummary(step.status) }}</strong>
                <small *ngIf="step.current">Current</small>
              </div>
              <span>{{ step.status }}</span>
            </div>
            <time [attr.datetime]="step.changedAt">{{ step.changedAt | date:'medium' }}</time>
          </li>
        </ol>
      </section>
    </main>
  `,
  styles: [`
    .customer { max-width: 760px; margin: 32px auto; padding: 0 20px; color: #18372f; }
    .page-status, .refresh-row { display: flex; align-items: center; justify-content: space-between; gap: 16px; }
    .refresh-row p { color: #52625b; }
    .card { border: 1px solid #dde5e3; border-radius: 16px; padding: 32px; background: white; box-shadow: 0 12px 30px rgba(24, 57, 48, .07); }
    .eyebrow { color: #52645c; text-transform: uppercase; letter-spacing: .08em; font-size: 12px; font-weight: 700; }
    h1, h2 { margin-top: 4px; }
    .current { background: #edf5f2; border-radius: 10px; padding: 16px; display: flex; justify-content: space-between; align-items: center; gap: 16px; }
    .current div { text-align: right; }
    .current strong, .current small { display: block; }
    .current strong { color: #145b49; font-size: 18px; }
    .current small, .claim-updated { color: #52625b; margin-top: 5px; }
    .rejected, .error { color: #842e26; background: #f9e8e6; border-radius: 8px; padding: 12px; }
    .timeline { list-style: none; padding: 8px 0 0; margin: 0; }
    .timeline li { position: relative; display: grid; grid-template-columns: 18px minmax(0, 1fr) auto; align-items: start; gap: 0 14px; padding: 0 0 24px; color: #4b5c54; }
    .timeline li:not(:last-child)::before { content: ''; position: absolute; left: 7px; top: 16px; bottom: 0; width: 2px; background: #cbd8d2; }
    .timeline .marker { grid-column: 1; grid-row: 1; z-index: 1; width: 16px; height: 16px; border: 2px solid #62766d; border-radius: 50%; background: white; }
    .timeline li.current .marker { border-color: #176b57; background: #176b57; }
    .timeline .event { grid-column: 2; min-width: 0; }
    .event-heading { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; }
    .event-heading strong { color: #18372f; }
    .event-heading small { flex: 0 0 auto; color: #145b49; font-weight: 700; }
    .timeline .event > span { display: block; margin-top: 3px; color: #52625b; }
    .timeline time { grid-column: 3; color: #52625b; text-align: right; white-space: nowrap; }
    .refresh { border: 1px solid #176b57; border-radius: 8px; padding: 9px 13px; background: white; color: #145b49; font: inherit; font-weight: 700; cursor: pointer; }
    .refresh:disabled { opacity: .65; cursor: wait; }
    .error p { margin: 0 0 10px; }
    @media (max-width: 520px) {
      .customer { margin: 18px auto; padding: 0 12px; }
      .card { padding: 20px; }
      .refresh-row { align-items: flex-start; flex-direction: column; }
      .current { align-items: flex-start; flex-direction: column; }
      .current div { text-align: left; }
      .timeline li { grid-template-columns: 18px minmax(0, 1fr); }
      .timeline time { grid-column: 2; grid-row: 2; margin-top: 5px; text-align: left; white-space: normal; }
    }
  `]
})
export class CustomerComponent implements OnDestroy {
  claim?: CustomerClaim;
  error = '';
  loading = true;
  refreshing = false;
  lastChecked?: Date;
  private refreshTimer?: number;
  private requestInFlight = false;

  constructor(
    private route: ActivatedRoute,
    private claimsService: ClaimsService,
    private changeDetector: ChangeDetectorRef
  ) {
    afterNextRender(() => {
      this.load();
      this.refreshTimer = window.setInterval(() => {
        if (document.visibilityState === 'visible') this.load();
      }, 30_000);
    });
  }

  ngOnDestroy() {
    if (this.refreshTimer !== undefined) window.clearInterval(this.refreshTimer);
  }

  load() {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      this.error = 'No claim number was provided.';
      this.loading = false;
      this.changeDetector.markForCheck();
      return;
    }
    if (this.requestInFlight) return;

    this.requestInFlight = true;
    this.error = '';
    this.loading = !this.claim;
    this.refreshing = !!this.claim;
    this.claimsService.getCustomer(id).subscribe({
      next: claim => {
        this.claim = claim;
        this.lastChecked = new Date();
        this.requestInFlight = false;
        this.loading = false;
        this.refreshing = false;
        this.error = '';
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.requestInFlight = false;
        this.loading = false;
        this.refreshing = false;
        this.error = error.status === 404
          ? 'We could not find a claim with that number. Check the claim link.'
          : this.claim
            ? 'Could not refresh the status. The information shown may be out of date.'
            : 'Could not load the claim. Check your connection and try again.';
        this.changeDetector.markForCheck();
      }
    });
  }

  statusSummary(status: string): string {
    const summaries: Record<string, string> = {
      'Lodged': 'We have received your claim.',
      'Under Assessment': 'We are reviewing your claim.',
      'Awaiting Documents': 'We need more documents before we can continue.',
      'Approved': 'Your claim has been approved.',
      'Repair in Progress': 'Repairs are in progress.',
      'Settled': 'Your claim is settled.',
      'Rejected': 'Your claim was not approved.'
    };
    return summaries[status] || 'Your claim status has been updated.';
  }

  get progressEvents(): { status: string; changedAt: string; current: boolean }[] {
    if (!this.claim) return [];

    const events = this.claim.history.map(item => ({
      status: item.status,
      changedAt: item.changedAt
    }));
    const lastEvent = events[events.length - 1];
    if (!lastEvent || lastEvent.status !== this.claim.status) {
      events.push({ status: this.claim.status, changedAt: this.claim.updatedAt });
    }

    return events.map((event, index) => ({
      ...event,
      current: index === events.length - 1
    }));
  }

}
