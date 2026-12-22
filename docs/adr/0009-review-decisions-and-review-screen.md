# ADR 0009: Review decisions and the review screen

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
S7 lets a reviewer accept or reject each suggestion. Two reviewers may work on the same document, the same value often appears several times, and the screen has to work with a keyboard and a screen reader as well as with a mouse on the page image (WCAG 2.1 AA). Suggestions hold offsets, not text (ADR 0008), and that must stay true.

## Decisions

### Decisions on suggestions
- A suggestion is `Pending`, `Accepted` (will be redacted) or `Rejected` (will be released). A decision records who made it and when; setting `Pending` again undoes it and clears both. The audit log keeps the history.
- `PATCH /suggestions/{id}` takes `{status, rowVersion}`. The token is compared before the change and again by the database on save, so a stale token answers **409** ("changed by someone else") whether the other change came before the read or between the read and the write. Repeating the current status changes nothing and writes no audit event.
- Decisions are possible while the document is `ReadyForReview`, `InReview` or `Returned`; after submission (S9) they answer 409 "not open for review". The first decision moves the document from `ReadyForReview` to `InReview`. That is a conditional `UPDATE … WHERE Status = 'ReadyForReview'`, not a tracked change to the document row, so two reviewers' first decisions on different suggestions do not conflict over the document's row version.
- Every decision is audited (`suggestion.decide`, `suggestion.accept_all`) with the suggestion id, category, old and new status and any document status change, never the value.

### Occurrences
- The plan's `ParentSuggestionId` is not stored. Occurrence groups are computed when suggestions are read: same category, and the same value after `Occurrences.Key` normalizes it (email addresses ignore case and whitespace; everything else keeps letters and digits only, so `(916) 555-0123` and `916.555.0123` match). The server reads the values from the document text and returns only a group id (the lowest id in the group) and a count, so the client never compares sensitive values and no normalized value is stored.
- Computing groups on read means they stay right when suggestions are added later (S8 manual redactions, S10 AI suggestions) without a migration or a backfill.
- `POST /suggestions/{id}/accept-all-occurrences` accepts the suggestion and every **pending** suggestion in its group. Occurrences someone rejected stay rejected and are reported as `skipped`: a bulk action does not overturn a deliberate decision. Each row is protected by its own row version.

### Reprocessing
- A document can now be processed again while it is `ReadyForReview`, as well as after a failure. No decision exists yet in that state, so nothing is lost; it is how documents extracted before S6 get their suggestions. Once review has started, reprocessing is refused.

### The review screen
- The document page is the review screen: a list of suggestions with a detail panel and the actions, next to the text view or the page images (side by side from 64 rem wide, stacked below that).
- The list is a single-select **listbox with a roving tabindex**: one Tab stop, arrow keys, Home and End move, and selection follows focus. A, R and U accept, reject and undo while the list has focus only (WCAG 2.1.4 allows single-key shortcuts that work only while a component has focus); S8 makes them configurable. Buttons do the same, plus "Accept all N occurrences" when a value repeats.
- After an accept or reject, the selection moves on to the next pending suggestion (wrapping around), and the live region says what happened and what is left: "Accepted item 3. 12 of 40 pending. Now on item 4." A `<progress>` element and a sentence give the totals. On a 409 the list is reloaded, the selection is kept, and an alert explains why.
- **Never color alone**: on the page image each category has a fill pattern and a text label, and each status has an outline style (dashed pending, solid accepted, dotted and faded rejected), a symbol and a word; a legend lists the patterns on the page. The selected suggestion gets an extra ring. In the text view, suggestions are outlined and followed by a numbered tag.
- **Two-way sync**: selecting in the list turns the page view to the suggestion's page or scrolls its mark into view in the text view. Clicking a mark on the page or a tag in the text selects the suggestion and moves focus to it in the list, where the keys work. The overlay is `aria-hidden` and its boxes have `tabindex="-1"`. The list is the keyboard and screen reader path, and the canvas label says how many suggestions are marked on the page.
- The overlay is positioned in fractions of the page, computed with pdf.js's unscaled viewport (which applies rotation and the crop box), so it stays aligned when CSS scales the canvas.

## Consequences
- The keyboard-only demo was run in headless Edge on `dev-010.pdf` (15 suggestions): 8 Tabs from the top of the page reach the list, every suggestion was decided with single keys, U undid one, and End turned the page view to page 4 with the selection ringed. There were no console errors, and the API log held no document values.
- Occurrence groups cost one read of the document text per list or decision request. That is fine at the demo's 30-page cap; if documents grow, cache the keys per detection run.
- The text view's marks and tags make the text longer for screen reader users who read it from top to bottom. The NVDA pass in S8 should check whether that helps or gets in the way.
- Pattern fills are CSS backgrounds, which forced-colors mode (Windows high contrast) removes. Outlines, labels and symbols remain, so categories are still named; S8 should confirm this.
