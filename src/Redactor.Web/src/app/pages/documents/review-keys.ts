import { Component, computed, inject, Injectable, signal } from '@angular/core';
import { ErrorSummary, SummaryItem } from '../../shared/error-summary';
import type { ReviewAction } from './suggestion-listbox';

export type ReviewKeyMap = Record<ReviewAction, string>;

export interface ReviewKeySettings {
  /** Off: the list only moves with the arrow keys; decisions use the buttons. */
  enabled: boolean;
  keys: ReviewKeyMap;
}

export const defaultReviewKeys: ReviewKeySettings = {
  enabled: true,
  keys: { accept: 'a', reject: 'r', undo: 'u' },
};

const storageKey = 'redactor.review-keys.v1';
const actions: ReviewAction[] = ['accept', 'reject', 'undo'];
const actionNames: Record<ReviewAction, string> = {
  accept: 'Accept',
  reject: 'Reject',
  undo: 'Undo',
};

/** A single letter or digit. Other keys (space, arrows, Home, End) already mean something in the list. */
export function isValidReviewKey(key: string): boolean {
  return /^[\p{L}\p{N}]$/u.test(key);
}

/** "Press A to accept, R to reject or U to undo a decision." */
export function reviewKeysSentence(settings: ReviewKeySettings): string {
  if (!settings.enabled) {
    return 'Single-key shortcuts are off: use the buttons under the list to decide.';
  }
  const k = settings.keys;
  return `Press ${k.accept.toUpperCase()} to accept, ${k.reject.toUpperCase()} to reject or ${k.undo.toUpperCase()} to undo a decision.`;
}

/**
 * The reviewer's single-key shortcuts, kept in this browser. WCAG 2.1.4 asks that single-character
 * shortcuts can be turned off or remapped; they also only work while the suggestion list has focus.
 */
@Injectable({ providedIn: 'root' })
export class ReviewKeys {
  private readonly state = signal<ReviewKeySettings>(load());

  readonly settings = this.state.asReadonly();

  /** Lowercase key → action, empty when the shortcuts are off. */
  readonly keyMap = computed(() => {
    const s = this.state();
    const map = new Map<string, ReviewAction>();
    if (s.enabled) {
      for (const action of actions) {
        map.set(s.keys[action].toLowerCase(), action);
      }
    }
    return map;
  });

  save(settings: ReviewKeySettings): void {
    const clean: ReviewKeySettings = {
      enabled: settings.enabled,
      keys: {
        accept: settings.keys.accept.toLowerCase(),
        reject: settings.keys.reject.toLowerCase(),
        undo: settings.keys.undo.toLowerCase(),
      },
    };
    this.state.set(clean);
    try {
      localStorage.setItem(storageKey, JSON.stringify(clean));
    } catch {
      // Storage can be off (private windows): the choice still holds for this visit.
    }
  }
}

/** Every action has a letter or digit, and no two share one. */
export function validKeyMap(keys: Partial<ReviewKeyMap>): keys is ReviewKeyMap {
  return (
    actions.every((a) => typeof keys[a] === 'string' && isValidReviewKey(keys[a])) &&
    new Set(actions.map((a) => keys[a]!.toLowerCase())).size === actions.length
  );
}

function load(): ReviewKeySettings {
  try {
    const raw = localStorage.getItem(storageKey);
    if (!raw) {
      return defaultReviewKeys;
    }
    const parsed = JSON.parse(raw) as Partial<ReviewKeySettings>;
    const keys = parsed.keys;
    if (typeof parsed.enabled === 'boolean' && keys && validKeyMap(keys)) {
      return { enabled: parsed.enabled, keys: { ...keys } };
    }
  } catch {
    // Unreadable settings fall back to the defaults.
  }
  return defaultReviewKeys;
}

/** The form that turns the shortcuts off or changes them. */
@Component({
  selector: 'app-review-key-settings',
  imports: [ErrorSummary],
  template: `
    <details class="key-settings">
      <summary>Keyboard shortcuts</summary>
      <app-error-summary [items]="errors()" />
      <form novalidate (submit)="save($event)">
        <p class="hint">
          The shortcuts only work while the suggestion list has focus. Turn them off if they get in
          the way of speech input or other keyboard tools.
        </p>
        <div class="checkbox-field">
          <input
            id="keys-enabled"
            type="checkbox"
            [checked]="draft().enabled"
            (change)="setEnabled($event)"
          />
          <label for="keys-enabled">Use single-key shortcuts in the suggestion list</label>
        </div>
        @if (draft().enabled) {
          <div class="key-fields">
            @for (action of actions; track action) {
              <div class="field" [class.field--error]="errorFor('key-' + action)">
                <label [for]="'key-' + action">{{ names[action] }} key</label>
                @if (errorFor('key-' + action); as message) {
                  <p class="field-error" [id]="'key-' + action + '-error'">
                    <span class="visually-hidden">Error:</span> {{ message }}
                  </p>
                }
                <input
                  [id]="'key-' + action"
                  type="text"
                  maxlength="1"
                  autocomplete="off"
                  spellcheck="false"
                  [value]="draft().keys[action].toUpperCase()"
                  [attr.aria-invalid]="errorFor('key-' + action) ? 'true' : null"
                  [attr.aria-describedby]="
                    errorFor('key-' + action) ? 'key-' + action + '-error' : null
                  "
                  (input)="setKey(action, $event)"
                />
              </div>
            }
          </div>
        }
        <div class="actions">
          <button type="submit" class="button button--secondary">Save shortcuts</button>
          <button type="button" class="button button--link" (click)="restore()">
            Restore A, R and U
          </button>
        </div>
        <p class="confirmation" role="status" aria-live="polite">{{ message() }}</p>
      </form>
    </details>
  `,
})
export class ReviewKeySettingsForm {
  private readonly store = inject(ReviewKeys);

  protected readonly actions = actions;
  protected readonly names = actionNames;
  protected readonly draft = signal<ReviewKeySettings>(structuredClone(this.store.settings()));
  protected readonly errors = signal<SummaryItem[]>([]);
  protected readonly message = signal('');

  protected errorFor(field: string): string | null {
    return this.errors().find((e) => e.field === field)?.message ?? null;
  }

  protected setEnabled(event: Event): void {
    const enabled = (event.target as HTMLInputElement).checked;
    this.draft.update((d) => ({ ...d, enabled }));
  }

  protected setKey(action: ReviewAction, event: Event): void {
    const value = (event.target as HTMLInputElement).value.trim();
    this.draft.update((d) => ({ ...d, keys: { ...d.keys, [action]: value } }));
  }

  protected restore(): void {
    this.draft.set(structuredClone(defaultReviewKeys));
    this.errors.set([]);
    this.store.save(defaultReviewKeys);
    this.message.set(`Shortcuts restored. ${reviewKeysSentence(defaultReviewKeys)}`);
  }

  protected save(event: Event): void {
    event.preventDefault();
    const d = this.draft();
    const errors: SummaryItem[] = [];
    if (d.enabled) {
      const seen = new Map<string, ReviewAction>();
      for (const action of actions) {
        const key = d.keys[action];
        if (!isValidReviewKey(key)) {
          errors.push({
            field: `key-${action}`,
            message: `Enter one letter or digit for ${actionNames[action]}.`,
          });
          continue;
        }
        const other = seen.get(key.toLowerCase());
        if (other) {
          errors.push({
            field: `key-${action}`,
            message: `${actionNames[action]} and ${actionNames[other]} need different keys.`,
          });
        }
        seen.set(key.toLowerCase(), action);
      }
    }
    this.errors.set(errors);
    if (errors.length > 0) {
      this.message.set('');
      return;
    }
    // Turned off with half-edited keys: keep the last good keys for when they are turned back on.
    this.store.save(
      d.enabled || validKeyMap(d.keys) ? d : { enabled: false, keys: this.store.settings().keys },
    );
    this.message.set(`Shortcuts saved. ${reviewKeysSentence(this.store.settings())}`);
  }
}
