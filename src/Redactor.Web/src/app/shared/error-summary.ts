import {
  afterRenderEffect,
  Component,
  ElementRef,
  input,
  untracked,
  viewChild,
} from '@angular/core';

export interface SummaryItem {
  /** The id of the form control the message refers to. */
  field: string;
  message: string;
}

/**
 * A list of problems shown above a form after a failed submit. It takes focus when it appears, so
 * screen-reader and keyboard users hear it and can follow a link straight to each field.
 */
@Component({
  selector: 'app-error-summary',
  template: `
    @if (items().length > 0) {
      <div
        #box
        class="error-summary"
        role="alert"
        tabindex="-1"
        aria-labelledby="error-summary-title"
      >
        <h2 id="error-summary-title" class="error-summary__title">{{ heading() }}</h2>
        <ul class="error-summary__list">
          @for (item of items(); track item.field + item.message) {
            <li>
              <a [href]="'#' + item.field" (click)="focusField($event, item.field)">{{
                item.message
              }}</a>
            </li>
          }
        </ul>
      </div>
    }
  `,
})
export class ErrorSummary {
  readonly items = input.required<SummaryItem[]>();
  readonly heading = input('There is a problem');

  private readonly box = viewChild<ElementRef<HTMLElement>>('box');

  constructor() {
    afterRenderEffect(() => {
      const box = this.box();
      if (this.items().length > 0 && box) {
        untracked(() => box.nativeElement.focus());
      }
    });
  }

  protected focusField(event: Event, id: string): void {
    event.preventDefault();
    document.getElementById(id)?.focus();
  }
}
