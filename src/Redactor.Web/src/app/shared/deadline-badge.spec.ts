import { TestBed } from '@angular/core/testing';
import { deadlineState } from '../pages/requests/deadline-labels';
import { DeadlineBadge } from './deadline-badge';

describe('Deadline state', () => {
  it.each([
    [-3, 'overdue', 'Overdue by 3 days'],
    [-1, 'overdue', 'Overdue by 1 day'],
    [0, 'soon', 'Due today'],
    [1, 'soon', 'Due in 1 day'],
    [3, 'soon', 'Due in 3 days'],
    [4, 'ok', '4 days left'],
    [null, 'closed', 'Closed'],
  ] as const)('%s days remaining is %s: "%s"', (days, tone, label) => {
    expect(deadlineState(days)).toEqual({ tone, label });
  });
});

describe('Deadline badge', () => {
  it('says the state in text and marks overdue with a hidden symbol', async () => {
    const fixture = TestBed.createComponent(DeadlineBadge);
    fixture.componentRef.setInput('daysRemaining', -2);
    await fixture.whenStable();

    const badge = (fixture.nativeElement as HTMLElement).querySelector('.badge')!;
    expect(badge.textContent?.trim()).toBe('! Overdue by 2 days');
    expect(badge.classList).toContain('deadline-badge--overdue');
    expect(badge.querySelector('[aria-hidden="true"]')?.textContent).toContain('!');
  });
});
