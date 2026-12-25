import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ClaimsService, CustomerClaim } from './claims.service';
import { CustomerComponent } from './customer.component';

describe('CustomerComponent', () => {
  let fixture: ComponentFixture<CustomerComponent>;
  let getCustomer: () => Observable<CustomerClaim>;

  const claim: CustomerClaim = {
    id: 'CLM-TEST',
    status: 'Awaiting Documents',
    updatedAt: '2026-12-25T10:00:00Z',
    history: [
      { status: 'Lodged', changedAt: '2026-12-23T10:00:00Z' },
      { status: 'Under Assessment', changedAt: '2026-12-24T10:00:00Z' },
      { status: 'Awaiting Documents', changedAt: '2026-12-25T10:00:00Z' }
    ]
  };

  beforeEach(async () => {
    getCustomer = () => of(claim);
    await TestBed.configureTestingModule({
      imports: [CustomerComponent],
      providers: [
        { provide: ClaimsService, useValue: { getCustomer: (id: string) => getCustomer() } },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: { get: () => 'CLM-TEST' } } } }
      ]
    }).compileComponents();
  });

  afterEach(() => fixture?.destroy());

  async function createComponent() {
    fixture = TestBed.createComponent(CustomerComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('explains the current status and marks the matching progress step for assistive technology', async () => {
    await createComponent();

    expect(fixture.nativeElement.textContent).toContain(
      'We need more documents before we can continue.'
    );
    const currentStep = fixture.nativeElement.querySelector('[aria-current="step"]');
    expect(currentStep?.textContent).toContain('We need more documents');
    expect(currentStep?.textContent).toContain('Current');
    expect(fixture.nativeElement.textContent).toContain('Last checked');
    expect(fixture.nativeElement.querySelector('.timeline li')?.textContent)
      .toContain('We have received your claim.');
  });

  it('tracks a return to an earlier status in the actual event order', async () => {
    getCustomer = () => of({
      ...claim,
      status: 'Under Assessment',
      history: [
        { status: 'Lodged', changedAt: '2026-12-23T10:00:00Z' },
        { status: 'Under Assessment', changedAt: '2026-12-24T10:00:00Z' },
        { status: 'Awaiting Documents', changedAt: '2026-12-25T09:00:00Z' },
        { status: 'Under Assessment', changedAt: '2026-12-25T10:00:00Z' }
      ]
    });
    await createComponent();

    const events = fixture.nativeElement.querySelectorAll('.timeline li');
    expect(events.length).toBe(4);
    expect(events[2].textContent).toContain('We need more documents');
    expect(events[3].textContent).toContain('We are reviewing your claim.');
    expect(events[3].textContent).toContain('Current');
    expect(fixture.nativeElement.querySelectorAll('[aria-current="step"]').length).toBe(1);
  });

  it('distinguishes a network failure from a missing claim and offers retry', async () => {
    getCustomer = () => throwError(() => ({ status: 0 }));
    await createComponent();

    expect(fixture.nativeElement.textContent).toContain(
      'Could not load the claim. Check your connection and try again.'
    );
    expect(fixture.nativeElement.querySelector('[role="alert"]')).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Try again');
  });
});
