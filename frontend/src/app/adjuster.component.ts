import { CommonModule, DatePipe } from '@angular/common';
import { afterNextRender, ChangeDetectorRef, Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Claim, ClaimsService } from './claims.service';

@Component({
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, DatePipe],
  template: `
    <main class="workspace">
      <section class="claim-list" aria-labelledby="claims-heading">
        <div class="section-heading">
          <div>
            <p class="eyebrow">Adjuster workspace</p>
            <h1 id="claims-heading">Claims</h1>
          </div>
          <button class="secondary" type="button" (click)="load()">Refresh</button>
        </div>
        <label for="claim-search">Find a claim</label>
        <input
          id="claim-search"
          type="search"
          [(ngModel)]="searchQuery"
          placeholder="Search number, name, or policy"
          aria-label="Search claims by number, customer, or policy">
        <div class="loading" role="status" aria-live="polite" *ngIf="loading">Loading claims...</div>
        <p class="error" role="alert" *ngIf="error && !selected">{{ error }}</p>
        <p class="muted" *ngIf="!loading && !error && !claims.length">No claims are available.</p>
        <p class="muted" *ngIf="!loading && claims.length && !filteredClaims.length">
          No claims match “{{ searchQuery }}”.
        </p>
        <button
          class="claim-row"
          type="button"
          *ngFor="let claim of filteredClaims"
          [class.active]="selected?.id === claim.id"
          (click)="openClaim(claim.id)">
          <span>
            <strong>{{ claim.id }}</strong>
            <small>{{ claim.customerName }}</small>
          </span>
          <span class="status" [class.terminal]="claim.status === 'Rejected' || claim.status === 'Settled'">
            {{ claim.status }}
          </span>
        </button>
      </section>

      <section class="claim-detail" *ngIf="selected" aria-labelledby="claim-heading">
        <div class="detail-header">
          <div>
            <p class="eyebrow">Claim {{ selected.id }}</p>
            <h2 id="claim-heading">{{ selected.customerName }}</h2>
            <p class="muted">{{ selected.policyNumber }}</p>
          </div>
          <span class="status large">{{ selected.status }}</span>
        </div>

        <p class="error" role="alert" *ngIf="conflictMessage">{{ conflictMessage }}</p>

        <div class="panel-grid">
          <div class="panel">
            <h3>Change status</h3>
            <label for="adjuster">Demo adjuster</label>
            <select id="adjuster" [(ngModel)]="adjusterId">
              <option value="adjuster-1">Adjuster 1</option>
              <option value="adjuster-2">Adjuster 2</option>
            </select>
            <label for="status">New status</label>
            <select id="status" [(ngModel)]="newStatus">
              <option value="">Select a status</option>
              <option *ngFor="let status of selected.allowedStatuses" [value]="status">{{ status }}</option>
            </select>
            <label for="reason" *ngIf="newStatus === 'Rejected'">Rejection reason</label>
            <textarea
              *ngIf="newStatus === 'Rejected'"
              id="reason"
              [(ngModel)]="rejectionReason"
              rows="3"
              maxlength="500"
              required
              aria-required="true"
              [attr.aria-invalid]="!rejectionReason.trim()"
              aria-describedby="reason-help"></textarea>
            <small id="reason-help" *ngIf="newStatus === 'Rejected'">A reason is required.</small>
            <button
              class="primary"
              type="button"
              [disabled]="saving || !newStatus || (newStatus === 'Rejected' && !rejectionReason.trim())"
              (click)="changeStatus()">
              {{ saving ? 'Saving...' : 'Apply change' }}
            </button>
            <p class="error" role="alert" *ngIf="error">{{ error }}</p>
          </div>

          <div class="panel">
            <h3>Customer contact</h3>
            <label for="contact-address">Email address</label>
            <input id="contact-address" type="email" [(ngModel)]="contactAddress">
            <button class="secondary" type="button" [disabled]="savingContact" (click)="saveContact()">
              {{ savingContact ? 'Saving...' : 'Save contact' }}
            </button>
            <p class="muted" *ngIf="!contactAddress">
              Notifications will fail until a valid contact is added.
            </p>
            <p class="error" role="alert" *ngIf="contactError">{{ contactError }}</p>
          </div>

          <div class="panel">
            <h3>Customer notifications</h3>
            <p class="muted" *ngIf="!selected.notifications.length">No notifications queued.</p>
            <div class="notification" *ngFor="let notification of selected.notifications">
              <strong>{{ notification.state }}</strong>
              <p>{{ notification.transition }}</p>
              <small>Attempts: {{ notification.attemptCount }}. Queued: {{ notification.queuedAt | date:'medium' }}</small>
              <small *ngIf="notification.nextAttemptAt">
                Retry scheduled: {{ notification.nextAttemptAt | date:'medium' }}
              </small>
              <small *ngIf="notification.deliveredAt">
                Sent: {{ notification.deliveredAt | date:'medium' }}
              </small>
              <small class="failure" *ngIf="notification.error">{{ notification.error }}</small>
              <button
                class="secondary"
                type="button"
                *ngIf="notification.state === 'Failed'"
                [disabled]="retryingNotificationId === notification.id || !contactAddress"
                (click)="retryNotification(notification.id)">
                {{ retryingNotificationId === notification.id ? 'Retrying...' : 'Retry notification' }}
              </button>
            </div>
          </div>
        </div>

        <div class="panel history-panel">
          <h3>Status history</h3>
          <ol class="timeline">
            <li *ngFor="let item of selected.history">
              <span class="dot"></span>
              <div>
                <strong>{{ item.fromStatus ? item.fromStatus + ' -> ' + item.toStatus : item.toStatus }}</strong>
                <small>{{ item.changedBy }} at {{ item.changedAt | date:'medium' }}</small>
                <p *ngIf="item.reason">{{ item.reason }}</p>
              </div>
            </li>
          </ol>
        </div>
        <a class="customer-link" [routerLink]="['/customer', selected.id]" target="_blank">
          Open customer view
        </a>
      </section>
    </main>
  `,
  styles: [`
    .workspace { max-width: 1180px; margin: 0 auto; display: grid; grid-template-columns: 300px 1fr; min-height: calc(100vh - 64px); }
    .claim-list { border-right: 1px solid #dde5e3; padding: 28px 20px; }
    .claim-detail { padding: 28px 36px; }
    .section-heading, .detail-header { display: flex; justify-content: space-between; align-items: center; }
    h1, h2, h3, p { margin-top: 0; }
    .eyebrow { color: #64766f; text-transform: uppercase; letter-spacing: .08em; font-size: 12px; font-weight: 700; }
    .claim-row { width: 100%; border: 1px solid transparent; background: transparent; border-radius: 10px; padding: 13px; display: flex; justify-content: space-between; align-items: center; text-align: left; cursor: pointer; }
    .claim-row:hover, .claim-row.active { background: #edf5f2; border-color: #c7dcd5; }
    .claim-row strong, .claim-row small { display: block; }
    .claim-row small { color: #6b7772; margin-top: 4px; }
    .status { border-radius: 999px; padding: 5px 9px; background: #e4eee9; color: #316353; font-size: 12px; font-weight: 700; white-space: nowrap; }
    .status.large { font-size: 14px; padding: 8px 12px; }
    .status.terminal { background: #f9e8e6; color: #9d3e34; }
    .panel-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin: 24px 0; }
    .panel { border: 1px solid #dde5e3; border-radius: 12px; padding: 20px; background: #fff; }
    label { display: block; font-weight: 700; margin: 14px 0 7px; }
    select, textarea, input { width: 100%; box-sizing: border-box; border: 1px solid #bcc9c5; border-radius: 8px; padding: 10px; font: inherit; }
    button.primary, button.secondary { border-radius: 8px; padding: 10px 14px; font-weight: 700; cursor: pointer; }
    button.primary { background: #176b57; color: white; border: 0; margin-top: 14px; }
    button.secondary { background: white; border: 1px solid #bcc9c5; color: #31443d; }
    button:disabled { opacity: .55; cursor: not-allowed; }
    .error { color: #a23c31; margin: 12px 0 0; }
    .muted { color: #6b7772; }
    #reason-help { display: block; color: #596761; margin-top: 6px; }
    .notification { border-top: 1px solid #edf1ef; padding: 12px 0; }
    .notification p, .notification small { display: block; margin: 5px 0; }
    .notification small { color: #6b7772; }
    .notification small.failure { color: #a23c31; }
    .timeline { list-style: none; padding: 0; }
    .timeline li { display: grid; grid-template-columns: 18px 1fr; position: relative; padding-bottom: 18px; }
    .timeline li:not(:last-child)::before { content: ''; position: absolute; left: 5px; top: 11px; bottom: -1px; border-left: 1px solid #ccd8d4; }
    .dot { width: 11px; height: 11px; border: 3px solid #fff; background: #4c8875; border-radius: 50%; box-sizing: border-box; box-shadow: 0 0 0 1px #4c8875; z-index: 1; }
    .timeline strong, .timeline small { display: block; }
    .timeline small { color: #6b7772; }
    .customer-link { display: inline-block; margin-top: 16px; color: #176b57; font-weight: 700; }
    @media (max-width: 800px) { .workspace { grid-template-columns: 1fr; } .claim-list { border-right: 0; border-bottom: 1px solid #dde5e3; } .claim-detail { padding: 24px 18px; } .panel-grid { grid-template-columns: 1fr; } }
  `]
})
export class AdjusterComponent {
  claims: Claim[] = [];
  selected?: Claim;
  loading = true;
  saving = false;
  error = '';
  conflictMessage = '';
  searchQuery = '';
  contactError = '';
  contactAddress = '';
  savingContact = false;
  retryingNotificationId = '';
  newStatus = '';
  rejectionReason = '';
  adjusterId = 'adjuster-1';

  constructor(
    private claimsService: ClaimsService,
    private route: ActivatedRoute,
    private router: Router,
    private changeDetector: ChangeDetectorRef
  ) {
    afterNextRender(() => this.load());
  }

  load(preserveConflict = false) {
    this.loading = true;
    this.error = '';
    if (!preserveConflict) this.conflictMessage = '';
    this.claimsService.list().subscribe({
      next: claims => {
        this.claims = claims;
        this.loading = false;
        const id = this.selected?.id || this.route.snapshot.paramMap.get('id') || claims[0]?.id;
        if (id) this.openClaim(id, preserveConflict);
        else this.selected = undefined;
        this.changeDetector.markForCheck();
      },
      error: () => {
        this.loading = false;
        this.error = 'Unable to load claims.';
        this.changeDetector.markForCheck();
      }
    });
  }

  openClaim(id: string, preserveConflict = false) {
    this.router.navigate(['/adjuster', id], { replaceUrl: false });
    this.claimsService.get(id).subscribe({
      next: claim => {
        this.selected = claim;
        if (!preserveConflict) this.conflictMessage = '';
        this.contactAddress = '';
        this.contactError = '';
        this.newStatus = '';
        this.rejectionReason = '';
        this.error = '';
        this.claimsService.getContactAddress(claim.id, this.adjusterId).subscribe({
          next: contact => {
            if (this.selected?.id === claim.id)
              this.contactAddress = contact.contactAddress || '';
            this.changeDetector.markForCheck();
          },
          error: () => {
            if (this.selected?.id === claim.id) {
              this.contactError = 'Unable to load contact details.';
              this.changeDetector.markForCheck();
            }
          }
        });
        this.changeDetector.markForCheck();
      },
      error: () => {
        this.error = 'Unable to load this claim.';
        this.changeDetector.markForCheck();
      }
    });
  }

  changeStatus() {
    if (!this.selected) return;
    this.saving = true;
    this.error = '';
    this.claimsService.changeStatus(
      this.selected.id,
      this.newStatus,
      this.selected.version,
      this.rejectionReason,
      this.adjusterId
    ).subscribe({
      next: response => {
        const claim = response.body;
        if (claim) {
          this.selected = claim;
          const index = this.claims.findIndex(c => c.id === claim.id);
          if (index >= 0) this.claims[index] = claim;
          this.conflictMessage = '';
        }
        this.saving = false;
        this.newStatus = '';
        this.rejectionReason = '';
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.saving = false;
        if (error.status === 409) {
          this.conflictMessage = error.error?.message || 'This claim changed. Its latest status has been refreshed.';
          this.load(true);
        } else {
          this.error = error.error?.message || 'Status change failed.';
        }
        this.changeDetector.markForCheck();
      }
    });
  }

  saveContact() {
    if (!this.selected) return;
    this.contactAddress = this.contactAddress.trim();
    this.savingContact = true;
    this.contactError = '';
    this.claimsService.updateContactAddress(
      this.selected.id,
      this.contactAddress,
      this.adjusterId
    ).subscribe({
      next: claim => {
        this.selected = claim;
        this.updateClaimInList(claim);
        this.savingContact = false;
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.savingContact = false;
        this.contactError = error.error?.message || 'Unable to save contact details.';
        this.changeDetector.markForCheck();
      }
    });
  }

  retryNotification(notificationId: string) {
    if (!this.selected) return;
    this.retryingNotificationId = notificationId;
    this.contactError = '';
    this.claimsService.retryNotification(
      this.selected.id,
      notificationId,
      this.adjusterId
    ).subscribe({
      next: claim => {
        this.selected = claim;
        this.updateClaimInList(claim);
        this.retryingNotificationId = '';
        this.changeDetector.markForCheck();
      },
      error: error => {
        this.retryingNotificationId = '';
        this.contactError = error.error?.message || 'Unable to retry notification.';
        this.changeDetector.markForCheck();
      }
    });
  }

  private updateClaimInList(claim: Claim) {
    const index = this.claims.findIndex(item => item.id === claim.id);
    if (index >= 0) this.claims[index] = claim;
  }

  get filteredClaims(): Claim[] {
    const query = this.searchQuery.trim().toLowerCase();
    if (!query) return this.claims;
    return this.claims.filter(claim =>
      [claim.id, claim.customerName, claim.policyNumber]
        .some(value => value.toLowerCase().includes(query)));
  }
}
