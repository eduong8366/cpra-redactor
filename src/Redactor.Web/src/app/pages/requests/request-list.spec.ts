import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RequestList } from './request-list';

describe('Request list', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [RequestList],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render(status?: string) {
    const fixture = TestBed.createComponent(RequestList);
    if (status) {
      fixture.componentRef.setInput('status', status);
    }
    await fixture.whenStable();
    return fixture;
  }

  it('announces the number of requests and lists them with text statuses', async () => {
    const fixture = await render();
    http
      .expectOne((r) => r.url === '/api/v1/requests')
      .flush({
        items: [
          {
            id: 1,
            requestNumber: 'R-2026-00001',
            description: 'Emails',
            receivedDate: '2026-12-01',
            status: 'InProgress',
            createdByUserName: 'staff@demo.test',
          },
        ],
        page: 1,
        pageSize: 25,
        total: 1,
      });
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role="status"]')?.textContent).toContain(
      'Showing 1–1 of 1 requests.',
    );
    expect(el.querySelector('tbody th a')?.textContent).toContain('R-2026-00001');
    expect(el.querySelector('.badge')?.textContent).toContain('In progress');
  });

  it('passes the status filter from the URL to the API', async () => {
    const fixture = await render('Closed');
    const req = http.expectOne((r) => r.url === '/api/v1/requests');
    expect(req.request.params.get('status')).toBe('Closed');
    req.flush({ items: [], page: 1, pageSize: 25, total: 0 });
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role="status"]')?.textContent).toContain('No closed requests.');
    expect(el.querySelector<HTMLSelectElement>('#status-filter')!.value).toBe('Closed');
  });

  it('ignores an unknown status in the URL', async () => {
    await render('Bogus');
    const req = http.expectOne((r) => r.url === '/api/v1/requests');
    expect(req.request.params.has('status')).toBe(false);
    req.flush({ items: [], page: 1, pageSize: 25, total: 0 });
  });
});
