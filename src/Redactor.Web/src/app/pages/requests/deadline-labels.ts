import { DayType, DeadlineFilter, ExtensionReason } from '../../core/api-types';

/** Due today or within this many days counts as "due soon" (matches the API's filter). */
export const dueSoonDays = 3;

export type DeadlineTone = 'overdue' | 'soon' | 'ok' | 'closed';

export interface DeadlineState {
  tone: DeadlineTone;
  /** Full text for the badge. Color only reinforces it. */
  label: string;
}

const days = (n: number) => `${n} ${n === 1 ? 'day' : 'days'}`;

export function deadlineState(daysRemaining: number | null): DeadlineState {
  if (daysRemaining === null) {
    return { tone: 'closed', label: 'Closed' };
  }
  if (daysRemaining < 0) {
    return { tone: 'overdue', label: `Overdue by ${days(-daysRemaining)}` };
  }
  if (daysRemaining === 0) {
    return { tone: 'soon', label: 'Due today' };
  }
  if (daysRemaining <= dueSoonDays) {
    return { tone: 'soon', label: `Due in ${days(daysRemaining)}` };
  }
  return { tone: 'ok', label: `${days(daysRemaining)} left` };
}

export const extensionReasons: readonly ExtensionReason[] = [
  'FieldFacilities',
  'VoluminousRecords',
  'Consultation',
  'DataCompilation',
  'StateOfEmergency',
];

/** The unusual circumstances of Gov. Code §7922.535(c), in plain language. */
export function extensionReasonLabel(reason: ExtensionReason): string {
  switch (reason) {
    case 'FieldFacilities':
      return 'Records are at field facilities or other separate locations';
    case 'VoluminousRecords':
      return 'A large number of separate records must be searched and reviewed';
    case 'Consultation':
      return 'Another agency or department with a substantial interest must be consulted';
    case 'DataCompilation':
      return 'Data must be compiled or a program written to extract the records';
    case 'StateOfEmergency':
      return 'A state of emergency affects the agency’s ability to respond';
  }
}

export function dayTypeLabel(dayType: DayType, count: number): string {
  return `${count} ${dayType === 'Business' ? 'business' : 'calendar'} ${count === 1 ? 'day' : 'days'}`;
}

export const deadlineFilters: readonly DeadlineFilter[] = ['DueSoon', 'Overdue'];

export function deadlineFilterLabel(filter: DeadlineFilter): string {
  return filter === 'DueSoon' ? `Due within ${dueSoonDays} days` : 'Overdue';
}
