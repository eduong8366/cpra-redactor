import { Component, computed, effect, input, output, signal, untracked } from '@angular/core';
import { CategoryOption, DocumentText, TextRange } from '../../core/api-types';
import { ErrorSummary, SummaryItem } from '../../shared/error-summary';
import { findMatches, maxMatches, pageOfOffset, TextMatch } from './review-model';

/** How long typing must pause before the number of matches is announced. */
const announceDelayMs = 700;

export interface ManualTextRequest {
  category: string;
  ranges: TextRange[];
}

/**
 * Adds redactions for text the rules missed. The keyboard and screen reader path is the search: type the
 * text, tick the matches to redact, choose a category. A mouse user can select text in the extracted
 * text view and press "Use the selected text"; that ticks the one match selected.
 */
@Component({
  selector: 'app-manual-redaction',
  imports: [ErrorSummary],
  template: `
    <section class="manual-panel" aria-labelledby="manual-heading">
      <h3 id="manual-heading">Add a redaction</h3>
      <p class="hint">
        For text the rules missed. Search for it, or select it in the extracted text. To cover a
        picture or a signature, draw a box on the page images.
      </p>

      <app-error-summary [items]="errors()" />

      <form class="manual-form" novalidate (submit)="submit($event)">
        <div class="field" [class.field--error]="errorFor('manual-query')">
          <label for="manual-query">Text to redact</label>
          <p class="hint" id="manual-query-hint">
            Upper and lower case and line breaks are ignored.
          </p>
          @if (errorFor('manual-query'); as message) {
            <p class="field-error" id="manual-query-error">
              <span class="visually-hidden">Error:</span> {{ message }}
            </p>
          }
          <input
            id="manual-query"
            type="search"
            autocomplete="off"
            spellcheck="false"
            [value]="query()"
            [attr.aria-describedby]="
              'manual-query-hint' + (errorFor('manual-query') ? ' manual-query-error' : '')
            "
            [attr.aria-invalid]="errorFor('manual-query') ? 'true' : null"
            (input)="onQuery($event)"
          />
        </div>

        @if (selection(); as sel) {
          <p>
            <button
              type="button"
              class="button button--secondary"
              aria-describedby="manual-selection-text"
              (click)="useSelection()"
            >
              Use the selected text
            </button>
            <span class="hint" id="manual-selection-text">
              Selected on page {{ selectionPage() }}: “{{ selectionText() }}”
            </span>
          </p>
        }

        <p class="hint" role="status" aria-live="polite">{{ spokenSummary() }}</p>

        @if (matches().length > 0) {
          <fieldset class="manual-matches">
            <legend>Matches to redact</legend>
            <div class="actions">
              <button type="button" class="button button--link" (click)="checkAll(true)">
                Select all
              </button>
              <button type="button" class="button button--link" (click)="checkAll(false)">
                Clear all
              </button>
            </div>
            <ul class="manual-match-list">
              @for (m of matches(); track m.start) {
                <li>
                  <input
                    type="checkbox"
                    [id]="'manual-match-' + m.start"
                    [checked]="checked().has(m.start)"
                    (change)="toggle(m.start, $event)"
                  />
                  <label [for]="'manual-match-' + m.start">
                    Page {{ m.pageNumber }}:
                    <span class="manual-match__context">…{{ m.before }}</span
                    ><strong class="manual-match__value">{{ m.value }}</strong
                    ><span class="manual-match__context">{{ m.after }}…</span>
                    @if (m.marked) {
                      <span class="hint">(already marked)</span>
                    }
                  </label>
                </li>
              }
            </ul>
          </fieldset>
        }

        <div class="field" [class.field--error]="errorFor('manual-category')">
          <label for="manual-category">Category</label>
          @if (errorFor('manual-category'); as message) {
            <p class="field-error" id="manual-category-error">
              <span class="visually-hidden">Error:</span> {{ message }}
            </p>
          }
          <select
            id="manual-category"
            [value]="category()"
            [attr.aria-describedby]="errorFor('manual-category') ? 'manual-category-error' : null"
            [attr.aria-invalid]="errorFor('manual-category') ? 'true' : null"
            (change)="onCategory($event)"
          >
            <option value="">Choose a category</option>
            @for (c of categories(); track c.code) {
              <option [value]="c.code" [selected]="c.code === category()">
                {{ c.displayName }}
              </option>
            }
          </select>
        </div>

        <button type="submit" class="button" [attr.aria-disabled]="busy() ? 'true' : null">
          {{ submitLabel() }}
        </button>
      </form>
    </section>
  `,
})
export class ManualRedaction {
  readonly text = input.required<DocumentText>();
  readonly categories = input.required<CategoryOption[]>();
  /** The current selection in the extracted text view, if any. */
  readonly selection = input<TextRange | null>(null);
  /** Text ranges already marked, so matches that are can say so. */
  readonly marked = input<TextRange[]>([]);
  readonly busy = input(false);
  readonly add = output<ManualTextRequest>();

  protected readonly query = signal('');
  protected readonly category = signal('');
  protected readonly checked = signal(new Set<number>());
  protected readonly errors = signal<SummaryItem[]>([]);
  /** A selection that the search does not find as typed (it starts or ends inside a word). */
  private readonly extra = signal<TextMatch | null>(null);
  private readonly settledQuery = signal('');

  protected readonly matches = computed(() => {
    const found = findMatches(this.text(), this.query());
    const extra = this.extra();
    const all =
      extra && !found.some((m) => m.start === extra.start && m.end === extra.end)
        ? [extra, ...found].sort((a, b) => a.start - b.start)
        : found;
    const marked = this.marked();
    return all.map((m) => ({
      ...m,
      marked: marked.some((r) => r.start <= m.start && r.end >= m.end),
    }));
  });

  protected readonly checkedCount = computed(
    () => this.matches().filter((m) => this.checked().has(m.start)).length,
  );

  protected readonly selectionText = computed(() => {
    const sel = this.selection();
    return sel ? this.text().text.slice(sel.start, sel.end).replace(/\s+/g, ' ').trim() : '';
  });

  protected readonly selectionPage = computed(() => {
    const sel = this.selection();
    return sel ? pageOfOffset(this.text(), sel.start) : null;
  });

  /** Announced once typing pauses, not on every key. */
  protected readonly spokenSummary = computed(() => {
    if (this.settledQuery() !== this.query() || this.query().trim() === '') {
      return '';
    }
    const n = this.matches().length;
    if (n === 0) {
      return 'No matches in the extracted text.';
    }
    const pages = [...new Set(this.matches().map((m) => m.pageNumber))];
    const capped = n >= maxMatches ? ` Only the first ${maxMatches} are listed.` : '';
    return `${n} ${n === 1 ? 'match' : 'matches'} on ${pages.length === 1 ? 'page' : 'pages'} ${pages.join(', ')}; ${this.checkedCount()} selected to redact.${capped}`;
  });

  protected readonly submitLabel = computed(() => {
    if (this.busy()) {
      return 'Adding…';
    }
    const n = this.checkedCount();
    return n <= 1 ? 'Redact the selected match' : `Redact ${n} selected matches`;
  });

  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    // A new search ticks every match that is not already marked.
    effect(() => {
      const matches = this.matches();
      untracked(() => {
        if (this.extra() === null) {
          this.checked.set(new Set(matches.filter((m) => !m.marked).map((m) => m.start)));
        }
      });
    });
  }

  /** Clears the form after the redactions were added. */
  reset(): void {
    this.query.set('');
    this.settledQuery.set('');
    this.extra.set(null);
    this.checked.set(new Set());
    this.errors.set([]);
  }

  protected errorFor(field: string): string | null {
    return this.errors().find((e) => e.field === field)?.message ?? null;
  }

  protected onQuery(event: Event): void {
    this.extra.set(null);
    this.query.set((event.target as HTMLInputElement).value);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.settledQuery.set(this.query()), announceDelayMs);
  }

  protected onCategory(event: Event): void {
    this.category.set((event.target as HTMLSelectElement).value);
  }

  protected useSelection(): void {
    const sel = this.selection();
    if (!sel) {
      return;
    }
    const text = this.text();
    const value = text.text.slice(sel.start, sel.end);
    this.extra.set({
      start: sel.start,
      end: sel.end,
      pageNumber: pageOfOffset(text, sel.start),
      before: '',
      value: value.replace(/\s+/g, ' ').trim(),
      after: '',
    });
    this.query.set(value.replace(/\s+/g, ' ').trim());
    this.settledQuery.set(this.query());
    // Only the selected occurrence is ticked; the others are listed so they can be added too.
    const exact = this.matches().find((m) => m.start === sel.start && m.end === sel.end);
    const near = this.matches().find((m) => m.start >= sel.start && m.end <= sel.end);
    this.checked.set(new Set([(exact ?? near ?? { start: sel.start }).start]));
    document.getElementById('manual-query')?.focus();
  }

  protected toggle(start: number, event: Event): void {
    const on = (event.target as HTMLInputElement).checked;
    this.checked.update((set) => {
      const next = new Set(set);
      if (on) {
        next.add(start);
      } else {
        next.delete(start);
      }
      return next;
    });
  }

  protected checkAll(on: boolean): void {
    this.checked.set(new Set(on ? this.matches().map((m) => m.start) : []));
  }

  protected submit(event: Event): void {
    event.preventDefault();
    if (this.busy()) {
      return;
    }
    const errors: SummaryItem[] = [];
    const ranges = this.matches()
      .filter((m) => this.checked().has(m.start))
      .map((m) => ({ start: m.start, end: m.end }));
    if (this.query().trim() === '') {
      errors.push({ field: 'manual-query', message: 'Enter the text to redact.' });
    } else if (this.matches().length === 0) {
      errors.push({
        field: 'manual-query',
        message: 'The text was not found. Check the spelling against the extracted text.',
      });
    } else if (ranges.length === 0) {
      const first = this.matches()[0];
      errors.push({
        field: `manual-match-${first.start}`,
        message: 'Select at least one match to redact.',
      });
    }
    if (this.category() === '') {
      errors.push({ field: 'manual-category', message: 'Choose a category.' });
    }
    this.errors.set(errors);
    if (errors.length === 0) {
      this.add.emit({ category: this.category(), ranges });
    }
  }
}
