import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuditLog } from './audit-log';

describe('Audit log page', () => {
  let fixture: ComponentFixture<AuditLog>;
  let http: HttpTestingController;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [AuditLog],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(AuditLog);
    await fixture.whenStable();
    http
      .expectOne((r) => r.url === '/api/v1/audit')
      .flush({
        items: [
          {
            id: 3,
            occurredAtUtc: '2026-12-01T17:00:00Z',
            actorUserId: 'u1',
            actorUserName: 'staff@demo.test',
            actorRole: 'Staff',
            action: 'request.update',
            entityType: 'RecordsRequest',
            entityId: '1',
            requestId: 1,
            documentId: null,
            detailsJson: '{"fields":["Description","Status"],"statusFrom":"Open","statusTo":null}',
            correlationId: 'c',
            hash: 'h',
          },
        ],
        page: 1,
        pageSize: 50,
        total: 1,
      });
    await fixture.whenStable();
  });

  afterEach(() => http.verify());

  const el = () => fixture.nativeElement as HTMLElement;

  function clickVerify(): void {
    Array.from(el().querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Verify audit chain'))!
      .click();
  }

  it('shows events with readable actions and compact details', () => {
    const row = el().querySelector('tbody tr')!;
    expect(row.textContent).toContain('Updated request');
    expect(row.textContent).toContain('request.update');
    expect(row.textContent).toContain('fields: Description, Status; statusFrom: Open');
    expect(row.textContent).not.toContain('statusTo');
    expect(row.querySelector('a')?.getAttribute('href')).toBe('/requests/1');
  });

  it('announces an intact chain in a live region', async () => {
    clickVerify();
    await fixture.whenStable();
    http.expectOne('/api/v1/audit/verify-chain').flush({
      isValid: true,
      checkedCount: 42,
      firstInvalidId: null,
      reason: null,
      verifiedAtUtc: '2026-12-01T17:00:00Z',
    });
    await fixture.whenStable();

    const region = el().querySelector('.verify__result')!;
    expect(region.getAttribute('role')).toBe('status');
    expect(region.textContent).toContain('Chain intact.');
    expect(region.textContent).toContain('All 42 events verified');
  });

  it('announces where a broken chain fails, in words', async () => {
    clickVerify();
    await fixture.whenStable();
    http.expectOne('/api/v1/audit/verify-chain').flush({
      isValid: false,
      checkedCount: 5,
      firstInvalidId: 5,
      reason: 'The event may have been modified.',
      verifiedAtUtc: '2026-12-01T17:00:00Z',
    });
    await fixture.whenStable();

    const text = el().querySelector('.verify__result')!.textContent;
    expect(text).toContain('Chain broken at event 5.');
    expect(text).toContain('The event may have been modified.');
  });
});
