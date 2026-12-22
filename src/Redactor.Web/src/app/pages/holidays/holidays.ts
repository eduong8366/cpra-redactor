import { DatePipe } from '@angular/common';
import { afterNextRender, Component, computed, inject, Injector, signal } from '@angular/core';
import { Holiday } from '../../core/api-types';
import { toProblem } from '../../core/problem';
import { ErrorSummary, SummaryItem } from '../../shared/error-summary';
import { HolidaysService } from './holidays.service';

const nameMaxLength = 100;

/**
 * The holiday calendar for Supervisors: the dates the deadline engine does not count as business days.
 * Adding or removing one changes future calculations only; deadlines already stored on requests stay.
 */
@Component({
  selector: 'app-holidays',
  imports: [DatePipe, ErrorSummary],
  templateUrl: './holidays.html',
})
export class Holidays {
  private readonly service = inject(HolidaysService);
  private readonly injector = inject(Injector);

  protected readonly thisYear = new Date().getFullYear();
  protected readonly years = [
    this.thisYear - 1,
    this.thisYear,
    this.thisYear + 1,
    this.thisYear + 2,
  ];
  protected readonly nameMaxLength = nameMaxLength;

  protected readonly year = signal(this.thisYear);
  protected readonly holidays = signal<Holiday[] | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly announcement = signal('');

  protected readonly date = signal('');
  protected readonly name = signal('');
  protected readonly errors = signal<SummaryItem[]>([]);
  protected readonly saving = signal(false);

  /** The date whose removal is being confirmed. */
  protected readonly confirming = signal<string | null>(null);
  protected readonly removing = signal(false);

  protected readonly count = computed(() => this.holidays()?.length ?? 0);

  constructor() {
    this.load();
  }

  protected errorFor(field: string): string | null {
    return this.errors().find((e) => e.field === field)?.message ?? null;
  }

  protected onYear(event: Event): void {
    this.year.set(Number((event.target as HTMLSelectElement).value));
    this.confirming.set(null);
    this.load();
  }

  protected onDate(event: Event): void {
    this.date.set((event.target as HTMLInputElement).value);
  }

  protected onName(event: Event): void {
    this.name.set((event.target as HTMLInputElement).value);
  }

  /** "Monday, January 18, 2027": the weekday matters, since only weekday holidays move deadlines. */
  protected dateOf(holiday: Holiday): Date {
    return new Date(`${holiday.date}T00:00:00`);
  }

  protected add(event: Event): void {
    event.preventDefault();
    if (this.saving()) {
      return;
    }
    const date = this.date();
    const name = this.name().trim();
    const errors: SummaryItem[] = [];
    if (!/^\d{4}-\d{2}-\d{2}$/.test(date)) {
      errors.push({ field: 'holiday-date', message: 'Enter the date of the holiday.' });
    } else if (this.holidays()?.some((h) => h.date === date)) {
      errors.push({ field: 'holiday-date', message: 'That date is already a holiday.' });
    }
    if (name === '') {
      errors.push({ field: 'holiday-name', message: 'Enter a name for the holiday.' });
    } else if (name.length > nameMaxLength) {
      errors.push({
        field: 'holiday-name',
        message: `The name must be ${nameMaxLength} characters or fewer.`,
      });
    }
    this.errors.set(errors);
    if (errors.length > 0) {
      return;
    }

    this.saving.set(true);
    this.service.add(date, name).subscribe({
      next: (holiday) => {
        this.saving.set(false);
        this.date.set('');
        this.name.set('');
        const year = Number(holiday.date.slice(0, 4));
        if (year === this.year()) {
          this.holidays.update((list) =>
            [...(list ?? []), holiday].sort((a, b) => a.date.localeCompare(b.date)),
          );
        }
        this.announcement.set(
          `Added ${holiday.name} on ${this.longDate(holiday)}.${year === this.year() ? '' : ` It is listed under ${year}.`}`,
        );
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const p = toProblem(e);
        if (p.status === 409) {
          this.errors.set([{ field: 'holiday-date', message: 'That date is already a holiday.' }]);
          return;
        }
        const field = p.fieldErrors['Name']?.[0] ?? p.fieldErrors['name']?.[0];
        this.errors.set([
          field
            ? { field: 'holiday-name', message: field }
            : { field: 'holiday-date', message: p.detail ?? p.title },
        ]);
      },
    });
  }

  protected askRemove(holiday: Holiday): void {
    this.confirming.set(holiday.date);
    afterNextRender(() => document.getElementById(`confirm-${holiday.date}`)?.focus(), {
      injector: this.injector,
    });
  }

  protected cancelRemove(holiday: Holiday): void {
    this.confirming.set(null);
    afterNextRender(() => document.getElementById(`remove-${holiday.date}`)?.focus(), {
      injector: this.injector,
    });
  }

  protected remove(holiday: Holiday): void {
    if (this.removing()) {
      return;
    }
    this.removing.set(true);
    const list = this.holidays() ?? [];
    const index = list.findIndex((h) => h.date === holiday.date);
    this.service.remove(holiday.date).subscribe({
      next: () => {
        this.removing.set(false);
        this.confirming.set(null);
        const rest = list.filter((h) => h.date !== holiday.date);
        this.holidays.set(rest);
        this.announcement.set(`Removed ${holiday.name} on ${this.longDate(holiday)}.`);
        const next = rest[Math.min(index, rest.length - 1)];
        afterNextRender(
          () =>
            document
              .getElementById(next ? `remove-${next.date}` : 'holidays-table-heading')
              ?.focus(),
          { injector: this.injector },
        );
      },
      error: (e: unknown) => {
        this.removing.set(false);
        this.announcement.set(`${holiday.name} was not removed: ${toProblem(e).title}.`);
      },
    });
  }

  private longDate(holiday: Holiday): string {
    return this.dateOf(holiday).toLocaleDateString('en-US', {
      weekday: 'long',
      year: 'numeric',
      month: 'long',
      day: 'numeric',
    });
  }

  private load(): void {
    this.holidays.set(null);
    this.loadError.set(null);
    this.service.list(this.year()).subscribe({
      next: (list) => this.holidays.set(list),
      error: () => this.loadError.set('The holidays could not be loaded.'),
    });
  }
}
