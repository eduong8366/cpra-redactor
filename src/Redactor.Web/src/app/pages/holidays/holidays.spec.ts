import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Holidays } from './holidays';

const year = new Date().getFullYear();
const listUrl = (y: number) => `/api/v1/deadlines/holidays?year=${y}`;
const presidents = { date: `${year}-02-15`, name: "Presidents' Day" };
const lincoln = { date: `${year}-02-12`, name: "Lincoln's Birthday" };

describe('Holiday calendar', () => {
  let fixture: ComponentFixture<Holidays>;
  let http: HttpTestingController;

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [Holidays],
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(Holidays);
    document.body.appendChild(fixture.nativeElement);
    await fixture.whenStable();
  });

  afterEach(() => {
    (fixture.nativeElement as HTMLElement).remove();
    http.verify();
  });

  const el = () => fixture.nativeElement as HTMLElement;
  const status = () => el().querySelector('.confirmation')!.textContent!.trim();
  const button = (label: string) =>
    Array.from(el().querySelectorAll('button')).find((b) => b.textContent!.includes(label))!;

  async function loaded(list = [lincoln, presidents]): Promise<void> {
    http.expectOne(listUrl(year)).flush(list);
    await fixture.whenStable();
  }

  async function fill(id: string, value: string): Promise<void> {
    const input = el().querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
  }

  it("lists this year's holidays with their weekdays", async () => {
    await loaded();

    expect(el().querySelector('h1')!.textContent).toBe('Holiday calendar');
    const rows = Array.from(el().querySelectorAll('tbody tr'));
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain("Lincoln's Birthday");
    expect(rows[0].querySelector('td')!.textContent).toMatch(/^\w+day, February 12, \d{4}$/);
    expect(el().textContent).toContain(`2 holidays in ${year}.`);
  });

  it('loads another year when chosen', async () => {
    await loaded();

    const select = el().querySelector<HTMLSelectElement>('#holiday-year')!;
    select.value = String(year + 1);
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    http.expectOne(listUrl(year + 1)).flush([]);
    await fixture.whenStable();

    expect(el().textContent).toContain(`There are no holidays for ${year + 1}.`);
  });

  it('adds a holiday, keeps the list in date order and announces it', async () => {
    await loaded([presidents]);
    await fill('holiday-date', lincoln.date);
    await fill('holiday-name', `  ${lincoln.name} `);

    el().querySelector<HTMLFormElement>('form')!.requestSubmit();
    await fixture.whenStable();
    const req = http.expectOne({ method: 'POST', url: '/api/v1/deadlines/holidays' });
    expect(req.request.body).toEqual(lincoln);
    req.flush(lincoln);
    await fixture.whenStable();

    expect(
      Array.from(el().querySelectorAll('tbody tr td:nth-child(2)')).map((c) => c.textContent),
    ).toEqual([lincoln.name, presidents.name]);
    expect(status()).toMatch(/^Added Lincoln's Birthday on \w+day, February 12, \d{4}\.$/);
    expect(el().querySelector<HTMLInputElement>('#holiday-name')!.value).toBe('');
  });

  it('explains what is missing and refuses a date already listed', async () => {
    await loaded();

    el().querySelector<HTMLFormElement>('form')!.requestSubmit();
    await fixture.whenStable();
    const summary = el().querySelector('.error-summary')!;
    expect(summary.textContent).toContain('Enter the date of the holiday.');
    expect(summary.textContent).toContain('Enter a name for the holiday.');
    expect(document.activeElement).toBe(summary);

    await fill('holiday-date', presidents.date);
    await fill('holiday-name', 'Again');
    el().querySelector<HTMLFormElement>('form')!.requestSubmit();
    await fixture.whenStable();
    expect(el().querySelector('.error-summary')!.textContent).toContain(
      'That date is already a holiday.',
    );
    expect(el().querySelector('#holiday-date')!.getAttribute('aria-invalid')).toBe('true');
    http.expectNone({ method: 'POST', url: '/api/v1/deadlines/holidays' });
  });

  it('asks before removing, then removes and moves focus to the next row', async () => {
    await loaded();

    button("Remove Lincoln's Birthday").click();
    await fixture.whenStable();
    expect(document.activeElement!.id).toBe(`confirm-${lincoln.date}`);

    button("Yes, remove Lincoln's Birthday").click();
    await fixture.whenStable();
    http
      .expectOne({ method: 'DELETE', url: `/api/v1/deadlines/holidays/${lincoln.date}` })
      .flush(null, { status: 204, statusText: 'No Content' });
    await fixture.whenStable();

    expect(el().querySelectorAll('tbody tr').length).toBe(1);
    expect(status()).toContain("Removed Lincoln's Birthday");
    expect(document.activeElement!.id).toBe(`remove-${presidents.date}`);
  });

  it('returns focus to the remove button when removal is cancelled', async () => {
    await loaded();

    button("Remove Presidents' Day").click();
    await fixture.whenStable();
    button('Cancel').click();
    await fixture.whenStable();

    expect(document.activeElement!.id).toBe(`remove-${presidents.date}`);
    http.expectNone({ method: 'DELETE' });
  });
});
