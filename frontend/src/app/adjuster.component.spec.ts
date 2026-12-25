import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { AdjusterComponent } from './adjuster.component';
import { Claim, ClaimsService } from './claims.service';

describe('AdjusterComponent', () => {
  let claimsService: {
    list: () => Observable<Claim[]>;
    get: () => Observable<Claim>;
    getContactAddress: () => Observable<{ contactAddress: string | null }>;
    changeStatus: () => Observable<never>;
    updateContactAddress: () => Observable<Claim>;
    retryNotification: () => Observable<Claim>;
  };
  let fixture: ComponentFixture<AdjusterComponent>;

  const firstClaim: Claim = {
    id: 'CLM-TEST',
    customerName: 'Taylor Example',
    policyNumber: 'POL-TEST',
    status: 'Lodged',
    allowedStatuses: ['Under Assessment', 'Rejected'],
    version: 1,
    updatedAt: new Date().toISOString(),
    history: [],
    notifications: []
  };

  beforeEach(async () => {
    claimsService = {
      list: () => of([firstClaim]),
      get: () => of(firstClaim),
      getContactAddress: () => of({ contactAddress: null }),
      changeStatus: () => throwError(() => ({
        status: 409,
        error: { message: 'The claim changed. Refresh and try again' }
      })),
      updateContactAddress: () => of(firstClaim),
      retryNotification: () => of(firstClaim)
    };

    await TestBed.configureTestingModule({
      imports: [AdjusterComponent],
      providers: [
        { provide: ClaimsService, useValue: claimsService },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => null } } } },
        { provide: Router, useValue: { navigate: () => Promise.resolve(true) } }
      ]
    }).compileComponents();
  });

  afterEach(() => fixture?.destroy());

  async function createComponent() {
    fixture = TestBed.createComponent(AdjusterComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('uses the server-provided valid next statuses and requires a rejection reason', async () => {
    await createComponent();

    const element = fixture.nativeElement as HTMLElement;
    const options = Array.from(
      element.querySelectorAll<HTMLOptionElement>('#status option'),
      option => option.value
    );
    expect(options).toEqual(['', 'Under Assessment', 'Rejected']);

    const statusSelect = element.querySelector<HTMLSelectElement>('#status')!;
    statusSelect.value = 'Rejected';
    statusSelect.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.primary').disabled).toBe(true);

    const reason = element.querySelector<HTMLTextAreaElement>('#reason')!;
    reason.value = 'Not covered';
    reason.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.primary').disabled).toBe(false);
  });

  it('keeps the conflict message visible after refreshing the claim', async () => {
    await createComponent();
    const component = fixture.componentInstance;
    component.newStatus = 'Under Assessment';

    component.changeStatus();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain(
      'The claim changed. Refresh and try again'
    );
  });

  it('filters the claim list by claim id', async () => {
    await createComponent();

    const search = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('#claim-search')!;
    search.value = 'CLM-TEST';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelectorAll('.claim-row').length).toBe(1);
    search.value = 'not-found';
    search.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.claim-row')).toBeNull();
    expect(fixture.nativeElement.textContent).toContain('No claims match');
  });
});
