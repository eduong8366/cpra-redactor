import { Component, computed, input } from '@angular/core';
import { deadlineState } from '../pages/requests/deadline-labels';

/**
 * Days remaining as text ("Due in 2 days", "Overdue by 3 days"). The color and the symbol repeat what
 * the text says, so nothing depends on color alone (WCAG 1.4.1).
 */
@Component({
  selector: 'app-deadline-badge',
  template: `<span class="badge deadline-badge" [class]="'deadline-badge--' + state().tone"
    ><span aria-hidden="true">{{ symbol() }} </span>{{ state().label }}</span
  >`,
})
export class DeadlineBadge {
  readonly daysRemaining = input.required<number | null>();

  protected readonly state = computed(() => deadlineState(this.daysRemaining()));

  protected readonly symbol = computed(() => {
    switch (this.state().tone) {
      case 'overdue':
        return '!';
      case 'soon':
        return '⏱';
      default:
        return '';
    }
  });
}
