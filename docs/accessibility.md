# Accessibility

The target is **WCAG 2.1 level AA**. The review screen is built keyboard first. Color is never the only cue, and asynchronous results are announced in live regions. This page lists what is checked automatically, gives the manual NVDA and keyboard script, and records the results.

## Automated checks

| Check | Where | Runs |
|---|---|---|
| Template accessibility rules (angular-eslint) | `npm run lint` in `src/Redactor.Web` | CI, every push |
| Component tests: listbox keys, live-region text, focus moves, error summaries | `npm run test:ci` (Vitest) | CI, every push |
| axe, WCAG 2.0/2.1 A and AA rules, every page in the states a reviewer sees | `tests/Redactor.Web.E2E/tests/accessibility.spec.ts` | CI `e2e` job |
| The review flow with the keyboard only, including manual redactions | `tests/Redactor.Web.E2E/tests/review.spec.ts` | CI `e2e` job |
| Reflow at 320 px, 200% zoom, forced colors | `tests/Redactor.Web.E2E/tests/layout.spec.ts` | CI `e2e` job |

axe checks the signed-out pages (home, sign in with and without errors, status, not found), the request list, the new request form with errors, a request with a document, and the review screen. On the review screen it runs in the text view, with a selection, the shortcut settings and search results open, with form errors, in the page view, and while drawing a box. As a Supervisor it checks the audit log and the holiday calendar, including the removal confirmation and form errors. The bar is **zero violations**.

### Running the end-to-end tests locally
```bash
cd src/Redactor.Web && npm run build          # the SPA, into the API's wwwroot
cd ../../tests/Redactor.Web.E2E && npm ci
npx playwright install chromium               # or set E2E_CHANNEL=msedge to use the installed Edge
export E2E_STAFF_PASSWORD=...                 # any passwords that meet the Identity rules;
export E2E_SUPERVISOR_PASSWORD=...            # the test database's demo users are seeded with them
npx playwright test
```
The tests start the API on port 5299 with a separate LocalDB database (`RedactorE2E`) and storage folder, so the development data is not touched. Set `E2E_CONNECTION` to use another SQL Server, or `E2E_BASE_URL` to test a running server.

## Keyboard shortcuts

| Where | Keys |
|---|---|
| Anywhere | Tab and Shift+Tab move between controls; the first Tab reaches "Skip to main content" |
| Suggestion list | ↑ ↓ move, Home and End go to the first and last item, selection follows focus |
| Suggestion list (while it has focus) | **A** accept, **R** reject, **U** undo. They can be turned off or remapped under "Keyboard shortcuts" (WCAG 2.1.4) |
| Redaction box (page images, after "Draw a redaction box") | Arrow keys move it, Shift+arrow resizes it, Enter adds it, Escape cancels |
| Show (Extracted text / Page images) | ← → or ↑ ↓ switch views (radio buttons) |

## Manual test script (NVDA and keyboard)

Use NVDA (latest) with Firefox or Chrome on Windows, the mouse unplugged or untouched, and the synthetic file `data/synthetic/dev/dev-010.pdf`. Sign in as `staff@demo.test`. For each step, note what NVDA says and whether the expected outcome happened.

| # | Step | Expected |
|---|---|---|
| 1 | Load the home page and press Tab once | "Skip to main content, link" is announced; Enter moves focus to the main content |
| 2 | Sign in with a wrong password | The error summary takes focus and is read; each message links to its field |
| 3 | Create a request, upload `dev-010.pdf` from the request page | The upload limits are read before the file input; "Text extracted" (or the failure reason) is announced when processing ends, without moving focus |
| 4 | Open the document. Press H or 1 to find the headings | Headings: the file name, Review suggestions, Extracted text, the page headings |
| 5 | Tab to the suggestion list | "Review suggestions, list box", then the first item: number, category, value, page, status, then "1 of 15" (or similar) and the key hint |
| 6 | Arrow down twice, then press A | "Accepted item 3. 14 of 15 pending. Now on item 4." is announced; focus is on item 4 |
| 7 | Press R, then Up, then U | Rejection announced; "Item 4 is pending again." |
| 8 | Open "Keyboard shortcuts", turn them off, save | "Shortcuts saved. Single-key shortcuts are off…" is announced; A in the list does nothing; the hint above the list says they are off |
| 9 | Turn them back on with Accept on K | K accepts; A does nothing |
| 10 | Tab to "Text to redact", type `Hana Kowalski-Nakamura` | After a pause: "2 matches on page 1; 2 selected to redact." |
| 11 | Tab through the matches, choose "Name of a private person", submit | "Added 2 redactions as Name of a private person, accepted. It is item … in the list." |
| 12 | Submit the form empty | The error summary takes focus; each link moves to its field |
| 13 | Select the new item; find "Remove this redaction" | Removal is announced and focus returns to the list |
| 14 | Switch to Page images (arrow keys on the radio buttons) | The canvas is read as an image with its page and the number of marks; page navigation buttons and the page select are reachable |
| 15 | Press "Draw a redaction box" | Focus moves to "New redaction box"; NVDA switches to focus mode; the position and key help are read |
| 16 | Move the box with the arrow keys, resize with Shift+arrows | After each pause the new position is announced |
| 17 | Press Enter without a category | "Choose a category for the box." appears and focus moves to Category |
| 18 | Choose Medical information, Tab to "Add the box", press Enter | "Added a redaction as Medical information, accepted." is announced; focus returns to "Draw a redaction box" |
| 19 | As `supervisor@demo.test`, open Holidays | The table is read with its column headers; Remove asks for confirmation and focus moves to the confirm button; Cancel returns focus |
| 20 | Zoom the browser to 200%, then to 400% at 1280 px wide | No sideways scrolling of the page; all controls stay usable |
| 21 | Turn on a Windows contrast theme and open Page images | Marks keep their outlines and "N Category ?" labels; the selected mark stands out |
| 22 | Decide every suggestion, then find "Approval and export" (H) and press "Submit for approval" | "Submitted for approval." is announced; focus moves to the "Approval and export" heading; the list says decisions can no longer be changed |
| 23 | As `supervisor@demo.test`, open the document and press "Return for more review" with no comment | "Say what the reviewer should change." is read; focus moves to the Comment field, which is reported as invalid |
| 24 | Press "Approve" | "Approved. The document can now be exported." is announced |
| 25 | Press "Export the redacted PDF" | "Redacting and checking the export…", then "Export ready. Every check passed…"; focus moves to the report heading ("Verification of the export of …: passed") |
| 26 | Read the report table, then Tab to "Download the redacted PDF" and press Enter | Each row is read with its column headers and "Passed" or "Failed" in words; the browser downloads `…-redacted.pdf` |

### Results

| Date | Who | Browser and screen reader | Steps | Result |
|---|---|---|---|---|
| 2026-12-21 | Automated (Playwright) | Installed Edge locally, Chromium in CI; no screen reader | Keyboard parts of 5–7, 10–11, 15–18; 20 (as 320 px and 640 px viewports); 21 (emulated forced colors) | Pass. axe: 0 violations on every page and state listed above |
| 2026-12-21 | Automated (Playwright, S9) | Installed Edge locally; no screen reader | Keyboard parts of 22–26 | Pass. axe: 0 violations on the approval panel ready to submit, awaiting a decision, with a comment error, and on the export report |
| — | — | NVDA | 1–26 | **Not run yet.** Needs a person listening; record the results here |

### Notes from the automated pass
- Under forced colors the category patterns are removed (`background-image: none`). The outline, label, symbol and selection remain, so no information is lost. The forced-colors stylesheet redraws the selection ring, which is a shadow, as a `Highlight` outline.
- At 320 px the holiday table first widened the page: visually hidden text in its Remove buttons is absolutely positioned and escaped the table's scroll region. Fixed by positioning `.table-scroll`.
- In CI (Chromium on Linux, with different font metrics) a page-overlay label near the right edge stuck out 5 px past the page at 320 px. Labels of marks in the right half of the page now grow leftwards from the box's right edge.
- The text search first missed `Kowalski-` / `Nakamura` split across two lines of a table cell. The search now accepts a line break inside a word.
