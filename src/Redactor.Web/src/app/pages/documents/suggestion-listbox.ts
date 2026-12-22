import {
  afterRenderEffect,
  Component,
  ElementRef,
  inject,
  input,
  model,
  output,
} from '@angular/core';
import { ReviewRow, statusSymbols, statusWords } from './review-model';

export type ReviewAction = 'accept' | 'reject' | 'undo';

const defaultKeys = new Map<string, ReviewAction>([
  ['a', 'accept'],
  ['r', 'reject'],
  ['u', 'undo'],
]);

/**
 * The suggestions as a single-select listbox with a roving tabindex: one Tab stop, arrow keys, Home and
 * End move the selection, and selection follows focus. Single keys (A, R and U unless the reviewer
 * changed them) act on the selected suggestion; they only work while the list has focus and can be
 * turned off or remapped (WCAG 2.1.4).
 */
@Component({
  selector: 'app-suggestion-listbox',
  template: `
    <ul
      class="review-list"
      role="listbox"
      [attr.aria-labelledby]="labelledBy()"
      [attr.aria-describedby]="describedBy()"
    >
      @for (row of rows(); track row.id) {
        <li
          role="option"
          class="review-item"
          [class.review-item--selected]="row.id === selected()"
          [id]="optionId(row.id)"
          [attr.aria-selected]="row.id === selected() ? 'true' : 'false'"
          [attr.tabindex]="row.id === tabStop() ? 0 : -1"
          [attr.data-status]="row.suggestion.status"
          (click)="choose(row.id, $event)"
          (keydown)="onKeydown($event)"
          (focus)="selected.set(row.id)"
        >
          <span class="review-item__number">{{ row.number }}.</span>
          <span class="category-tag">
            <span class="pattern-swatch" [class]="'pattern-' + row.style.pattern"></span>
            <span aria-hidden="true">{{ row.style.label }}</span>
            <span class="visually-hidden">{{ row.suggestion.categoryName }},</span>
          </span>
          <span class="review-item__value">{{ row.value }}</span>
          <span class="review-item__page">
            Page {{ row.pageText }}<span class="visually-hidden">,</span>
          </span>
          <span class="status-tag" [class]="'status-tag--' + row.suggestion.status">
            <span aria-hidden="true">{{ symbols[row.suggestion.status] }}</span>
            {{ words[row.suggestion.status] }}
          </span>
        </li>
      }
    </ul>
  `,
})
export class SuggestionListbox {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly rows = input.required<ReviewRow[]>();
  readonly selected = model<number | null>(null);
  readonly labelledBy = input.required<string>();
  readonly describedBy = input<string | null>(null);
  /** False when the document is no longer open for review: the action keys do nothing. */
  readonly actionsEnabled = input(true);
  /** Lowercase key → action; empty when the reviewer turned single-key shortcuts off. */
  readonly keys = input<ReadonlyMap<string, ReviewAction>>(defaultKeys);
  readonly action = output<{ id: number; action: ReviewAction }>();

  protected readonly words = statusWords;
  protected readonly symbols = statusSymbols;

  constructor() {
    // When the selection changes from outside (a click on the page, moving on after a decision), keep the
    // option in view and, if focus is in the list, move focus with it.
    afterRenderEffect(() => {
      const id = this.selected();
      if (id === null) {
        return;
      }
      const option = this.option(id);
      if (!option) {
        return;
      }
      option.scrollIntoView?.({ block: 'nearest' });
      const active = document.activeElement;
      if (
        active !== option &&
        active instanceof HTMLElement &&
        this.host.nativeElement.contains(active)
      ) {
        option.focus();
      }
    });
  }

  /** The option reached with Tab: the selected one, or the first. */
  protected tabStop(): number | null {
    const rows = this.rows();
    const selected = this.selected();
    return rows.some((r) => r.id === selected) ? selected : (rows[0]?.id ?? null);
  }

  protected optionId(id: number): string {
    return `suggestion-option-${id}`;
  }

  protected choose(id: number, event: Event): void {
    this.selected.set(id);
    (event.currentTarget as HTMLElement).focus();
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.ctrlKey || event.altKey || event.metaKey) {
      return;
    }
    const rows = this.rows();
    if (rows.length === 0) {
      return;
    }
    const current = Math.max(
      0,
      rows.findIndex((r) => r.id === this.tabStop()),
    );

    let target: number;
    switch (event.key) {
      case 'ArrowDown':
        target = Math.min(current + 1, rows.length - 1);
        break;
      case 'ArrowUp':
        target = Math.max(current - 1, 0);
        break;
      case 'Home':
        target = 0;
        break;
      case 'End':
        target = rows.length - 1;
        break;
      default: {
        const action = event.shiftKey ? undefined : this.keys().get(event.key.toLowerCase());
        if (action) {
          event.preventDefault();
          if (this.actionsEnabled()) {
            this.action.emit({ id: rows[current].id, action });
          }
        }
        return;
      }
    }

    event.preventDefault();
    const id = rows[target].id;
    this.selected.set(id);
    this.option(id)?.focus();
  }

  private option(id: number): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>(`#${this.optionId(id)}`);
  }
}
