import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Suggestion } from '../../core/api-types';
import { categoryStyle, ReviewRow } from './review-model';
import { ReviewAction, SuggestionListbox } from './suggestion-listbox';

function row(id: number, status: Suggestion['status'] = 'Pending'): ReviewRow {
  return {
    id,
    number: id,
    value: `value ${id}`,
    pages: [id],
    pageText: `${id}`,
    confidence: '90%',
    style: categoryStyle('PHONE'),
    suggestion: {
      id,
      category: 'PHONE',
      categoryName: 'Personal phone number',
      source: 'Rule',
      detectorId: 'rule:phone',
      charStart: 0,
      charEnd: 1,
      segments: [{ start: 0, end: 1 }],
      reason: 'Phone number format.',
      confidence: 0.9,
      status,
      decidedByUserName: null,
      decidedAtUtc: null,
      occurrenceGroupId: id,
      occurrenceCount: 1,
      rowVersion: 'AAAAAAAAB9E=',
      regions: [],
    },
  };
}

@Component({
  imports: [SuggestionListbox],
  template: `
    <h2 id="list-label">Suggestions</h2>
    <app-suggestion-listbox
      [rows]="rows()"
      [(selected)]="selected"
      labelledBy="list-label"
      [actionsEnabled]="enabled()"
      (action)="actions.push($event)"
    />
  `,
})
class Host {
  readonly rows = signal([row(1), row(2, 'Accepted'), row(3, 'Rejected')]);
  readonly selected = signal<number | null>(null);
  readonly enabled = signal(true);
  readonly actions: { id: number; action: ReviewAction }[] = [];
}

describe('Suggestion listbox', () => {
  let fixture: ComponentFixture<Host>;

  beforeEach(async () => {
    fixture = TestBed.createComponent(Host);
    document.body.appendChild(fixture.nativeElement);
    await fixture.whenStable();
  });

  afterEach(() => (fixture.nativeElement as HTMLElement).remove());

  const el = () => fixture.nativeElement as HTMLElement;
  const options = () => Array.from(el().querySelectorAll<HTMLElement>('[role="option"]'));
  const host = () => fixture.componentInstance;

  async function press(key: string, init: KeyboardEventInit = {}): Promise<void> {
    (document.activeElement as HTMLElement).dispatchEvent(
      new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init }),
    );
    await fixture.whenStable();
  }

  it('is a labeled listbox with one tab stop', () => {
    const list = el().querySelector('[role="listbox"]')!;
    expect(list.getAttribute('aria-labelledby')).toBe('list-label');
    expect(options().map((o) => o.getAttribute('tabindex'))).toEqual(['0', '-1', '-1']);
    expect(options().every((o) => o.getAttribute('aria-selected') === 'false')).toBe(true);
  });

  it('names each option with its number, category, value, page and status, not color alone', () => {
    const text = options()[1].textContent!.replace(/\s+/g, ' ').trim();

    expect(text).toContain('2.');
    expect(text).toContain('Personal phone number,');
    expect(text).toContain('value 2');
    expect(text).toContain('Page 2');
    expect(text).toContain('Accepted');
    expect(options()[1].querySelector('.status-tag [aria-hidden="true"]')!.textContent).toBe('✓');
  });

  it('selects an option when it receives focus, and moves with the arrow keys, Home and End', async () => {
    options()[0].focus();
    await fixture.whenStable();
    expect(host().selected()).toBe(1);
    expect(options()[0].getAttribute('aria-selected')).toBe('true');

    await press('ArrowDown');
    expect(host().selected()).toBe(2);
    expect(document.activeElement).toBe(options()[1]);
    expect(options().map((o) => o.getAttribute('tabindex'))).toEqual(['-1', '0', '-1']);

    await press('End');
    expect(document.activeElement).toBe(options()[2]);
    await press('ArrowDown');
    expect(host().selected()).toBe(3);

    await press('Home');
    expect(document.activeElement).toBe(options()[0]);
    await press('ArrowUp');
    expect(host().selected()).toBe(1);
  });

  it('acts on the selected option with A, R and U, ignoring modified keys', async () => {
    options()[1].focus();
    await fixture.whenStable();

    await press('a');
    await press('R');
    await press('u');
    await press('a', { ctrlKey: true });
    await press('A', { shiftKey: true });

    expect(host().actions).toEqual([
      { id: 2, action: 'accept' },
      { id: 2, action: 'reject' },
      { id: 2, action: 'undo' },
    ]);
  });

  it('does not act when the document is closed for review', async () => {
    host().enabled.set(false);
    await fixture.whenStable();
    options()[0].focus();

    await press('a');

    expect(host().actions).toEqual([]);
  });

  it('moves focus with the selection when it changes from outside while the list has focus', async () => {
    options()[0].focus();
    await fixture.whenStable();

    host().selected.set(3);
    await fixture.whenStable();

    expect(document.activeElement).toBe(options()[2]);
  });

  it('selects and focuses an option on click', async () => {
    options()[2].click();
    await fixture.whenStable();

    expect(host().selected()).toBe(3);
    expect(document.activeElement).toBe(options()[2]);
  });
});
