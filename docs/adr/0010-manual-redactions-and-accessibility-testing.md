# ADR 0010: Manual redactions, configurable shortcuts and accessibility testing

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
The rules find numbers with a fixed format. They do not find names, home addresses or medical details, and nothing finds a signature or a photo. S8 lets a reviewer mark those by hand, in the text and on the page image, with a keyboard as well as a mouse. S8 also has to meet WCAG 2.1.4 for the review keys and check the whole UI with automated tests in CI. Suggestions still hold offsets and regions, never text (ADR 0008).

## Decisions

### Manual redactions are suggestions
- A manual redaction is a `Suggestion` with source `Manual`, no detection run, detector `manual:text` or `manual:area`, no confidence, and a fixed reason ("Selected in the text by a reviewer."). Reviewers cannot type a reason. A free-text field would invite them to copy the value into it.
- It is **accepted** when it is created, with the adding reviewer and time as the decision. Marking text is already a decision, and a manual redaction that stayed pending would only add a step.
- Because it is a suggestion, it gets everything else for free: it shows in the list, the text view and the overlay, and it counts in progress. It takes part in occurrence groups (a manual "Pat Jones" and a later AI "Pat Jones" share a group). Undo works on it, and S9 will export it.
- A manual redaction can be **removed** (`DELETE /suggestions/{id}?rowVersion=…`, audited as `suggestion.remove_manual`). A rule suggestion cannot: it is rejected instead, so its history stays in the list. The row version is in the query string because DELETE has no body.

### `POST /documents/{id}/suggestions`
- The body is `{category, ranges: [{start, end}, …]}` or `{category, area: {pageNumber, x0, y0, x1, y1}}`, never both. The category must be one of the nine codes (`GET /categories` lists them for the picker).
- **Text ranges** create one suggestion per range, up to 100 per call, so "mark all 3 matches" is one request, one transaction and one audit event. `ManualSelection.FromRange` (pure, in Detection) trims whitespace and splits a range at page breaks. `RegionBuilder` then builds the regions from the letter boxes, exactly as for the rules. The server rebuilds the `CanonicalText` from the stored text, pages, letter boxes and words to do this.
- **A box** is clamped to the page and must be at least 4 points on each side. Its region is the drawn rectangle itself, so S9 redacts what the reviewer saw, including any image or line art under it. Its segments are the letters whose centres fall inside the box (`ManualSelection.FromArea`). Letters that follow each other in reading order form one segment, so a box over a table column gives one segment per cell. A box over no text has **no segments**. It then sits at the page's first offset for ordering and forms its own occurrence group (an empty value would otherwise group every such box together).
- The same segments in the same category are not added twice. In a batch they are skipped and counted (`skipped`). If every range was already marked, the call answers 409 "Already marked". The same text in another category is a different redaction and is allowed.
- The response is the decision shape (`updated`, `skipped`, `documentStatus`, `progress`), so the client merges it like any decision. The first manual redaction starts the review (ReadyForReview → InReview), and the document must be open for review.
- The audit event `suggestion.add_manual` holds the category, kind, new ids, skipped count, pages and the number of characters covered, never the text.

### The keyboard path is a search
- Selecting text with the keyboard needs caret browsing, which most people do not know about, and a screen reader's virtual cursor does not create a DOM selection. So the keyboard and screen reader path is **"Add a redaction"**: type the text, review the matches (each with its page and some context) as checkboxes, choose a category, submit. The search ignores case. A space in the query matches any whitespace, and a line break may fall inside a word, because narrow table cells break names after a hyphen (`Kowalski-` / `Nakamura`). New matches are ticked unless they are already marked. The number of matches is announced once typing pauses.
- A mouse user can select text in the extracted text view and press **Use the selected text**. That fills the search and ticks only the selected occurrence. The other matches stay listed, so they can be added too. Every piece of text in the view carries its offset (`data-start`), and `selectionRange` maps the browser's selection back to document offsets.
- **Boxes** are drawn on the page image by dragging. For the keyboard, **Draw a redaction box** places a box in the middle of the page and focuses it. The arrow keys move it, Shift with an arrow resizes it (1% of the page per step), Enter adds it and Escape cancels. The box is a focusable `role="application"` element with a role description, so screen readers pass the arrow keys through. Its position is shown as text ("Box on page 1: 35% from the left, …") and announced when it stops moving. The drawn fraction is converted to PDF points with pdf.js's inverse viewport transform.

### Single-key shortcuts (WCAG 2.1.4)
- A, R and U still work only while the list has focus. Under **Keyboard shortcuts** they can now also be turned off or remapped to any letter or digit, with no two actions sharing a key. The choice is kept in `localStorage` for this browser only. It is a personal preference, not agency data, so it is not stored on the server. The hint above the list always states the current keys, or says that they are off.

### Accessibility testing
- `tests/Redactor.Web.E2E` holds the Playwright project. It starts the API on its own port with its own database (`RedactorE2E`) and storage folder, signs in once per role through the login page, and runs:
  - **axe** with the WCAG 2.0/2.1 A and AA rules on every page, in the states a reviewer sees (empty, with errors, with search results, with the page image, while drawing). The bar is zero violations.
  - **The S8 demo with the keyboard only**: decide suggestions with the shortcuts, find a name the rules miss and redact both occurrences, draw and size a box, and add it. Plus the mouse path (select text, use it, remove it).
  - **Reflow at 320 px and 200% zoom**: the page itself must not scroll sideways (tables may scroll inside their own region). Also **forced colors**: the selected mark keeps a visible outline of at least 3 px and its text label.
- CI runs it in an `e2e` job with SQL Server 2022 as a service container and throwaway passwords. The report and traces are uploaded when a test fails.
- Automated checks cannot judge what a screen reader says or whether it makes sense. `docs/accessibility.md` holds the manual NVDA and keyboard script and its results.

## Consequences
- Forced colors removes the category patterns (they are CSS backgrounds). The forced-colors test confirmed this: `background-image` is `none`. Outlines, the "3 Phone ?" labels and the selection ring (redrawn as a `Highlight` outline) remain, so each mark keeps its number, category, status and selection. The pattern is a redundant cue there, not the only one.
- The tests found three real problems, all fixed in S8. The search missed a name broken after its hyphen in a table cell. Visually hidden text in a wide table (absolutely positioned) escaped its scroll region and widened the page at 320 px, so `.table-scroll` is now positioned. In CI, an overlay label near the right edge stuck out past the page at 320 px, so labels of marks in the right half now grow leftwards.
- Searching runs in the browser on the text it already has. It is fine at the 30-page cap. For much larger documents it would need a server-side search that returns offsets.
- A manual box over an image produces a suggestion with no text. The list says "Box with no text (a picture or a signature)", and it never joins an occurrence group.
- "Mark every occurrence of a selection across the document" is the search plus Select all. There is no automatic propagation: a reviewer sees each match before it is redacted.
