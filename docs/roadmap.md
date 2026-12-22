# Roadmap

Milestones from the [design and implementation plan](design-plan.md). v1 is complete when S13 is done; v2 (RAG citations) is optional and starts only after that.
Each milestone ends with a working demo.

| # | Milestone | Status |
|---|---|---|
| S1 | Scaffold: solution, Angular shell, CI, ADRs | ✅ Done |
| S2 | Data model, auth and roles, audit log, request CRUD | ✅ Done |
| S3 | CPRA deadline engine (verify statute first) | ✅ Done |
| S4 | Upload and text extraction with coordinates | ✅ Done |
| S5 | Synthetic dataset generator and labels | ✅ Done |
| S6 | Rule detectors, span mapping, eval harness v0 (rules baseline) | ✅ Done |
| S7 | Review screen | ✅ Done |
| S8 | Manual redactions and accessibility hardening | ✅ Done |
| S9 | Approval workflow and true-redaction export with verification | ✅ Done |
| S10 | LLM detector (local and fake providers) | ⏭ Next |
| S11 | Azure setup and AI evaluation | |
| S12 | Deploy to Azure | |
| S13 | Documentation and polish (**v1 complete**) | |
| S14 | v2: CPRA corpus and retrieval evaluation | |
| S15 | v2: grounded explanations | |
| S16 | v2: polish | |

## S1 – done
- .NET 10 solution with layered projects, health endpoints (`/health/live`, `/health/ready`), `/api/v1/ping`, ProblemDetails errors, and an SPA fallback that keeps unknown `/api` routes as 404s.
- Angular 22 shell: skip link, landmarks, per-route titles, a persistent "synthetic data / not legal advice" notice, a status page with a live region.
- Lint (ESLint + template accessibility rules), Prettier, Vitest; `dotnet format` check.
- CI: backend, frontend, gitleaks.
- ADRs 0001–0004.

## S2 – done
- Branch `s02-auth-audit`.
- EF Core 10 (SQL Server) with `RecordsRequests`, `AuditEvents` and the Identity tables; migrations `InitialCreate` and `AuditEventsAppendOnly`. Request numbers (`R-2026-00001`) come from a SQL sequence. `dotnet-ef` is pinned as a local tool.
- ASP.NET Core Identity with an HttpOnly, SameSite=Strict cookie; roles Staff and Supervisor (Supervisor can do everything Staff can). Lockout after 5 failures, a per-address rate limit on login, one generic failure message. Demo users are seeded in Development from user-secrets.
- Antiforgery: `GET /auth/antiforgery` sets `XSRF-TOKEN`; middleware validates `X-XSRF-TOKEN` on every mutating `/api` request; the token is reissued on login and logout.
- `IAuditLog`: SHA-256 hash chain (canonical JSON, pure code in Domain), appends serialized with `sp_getapplock` and committed in the same transaction as the change; trigger blocking UPDATE/DELETE; `grant-app-permissions.sql`. `GET /audit` (filters, paging) and `GET /audit/verify-chain` (streamed), Supervisor only.
- Requests API: list (status filter, paging), get, create, update with `rowVersion` and 409 on conflict. Audit details hold field names and statuses, never the description.
- SPA: login, request list, create and edit form, audit log with chain verification, role-aware navigation, guards, 401 handling. Error summaries that take focus, live regions for loads, saves and verification.
- Tests: 27 domain, 49 API integration (role matrix, antiforgery, lockout, concurrency, concurrent audit appends, trigger, tamper detection, every mutating endpoint audited), 41 Vitest.
- Microsoft packages moved to 10.0.16 (10.0.12 Identity packages have security advisories).

## S3 – done
- Branch `s03-deadlines`.
- [ADR 0005](adr/0005-cpra-deadline-rules.md): leginfo and LegiScan refuse automated requests (HTTP 403), so AB 1821 was checked against two law-firm alerts (Liebert Cassidy Whitmore, Nov 5 2026; Best Best & Krieger, Dec 15 2026). They agree: 10 business days to determine, extension up to 14 business days, signed Sept 30 2026, effective Jan 1 2027.
- Pure `DeadlineCalculator` and `BusinessCalendar` in Domain; effective-dated `DeadlineRules` (`CPRA-CALENDAR` from 2000, `CPRA-AB1821` from 2027) added by migration; `Holidays` seeded on startup from a CalHR-style default list (Sunday holidays observed Monday), one year at a time so agency edits survive.
- `RecordsRequest` stores `DeadlineRuleId`, `DeterminationDueDate`, `ExtendedDueDate`, `ExtensionReason`, `ExtendedOn` and `DueDate`. Migration `DeadlineEngine` backfills existing rows (weekends only, since holidays are seeded after it runs); checked on a scratch database.
- API: `POST /requests/{id}/extension` (Supervisor, audited, once, on or before the original deadline), `GET /requests/{id}/deadline-preview`, `GET /deadlines/preview`, `GET /deadlines/rules`, holiday list/add/remove (changes Supervisor only, audited), `deadline=DueSoon|Overdue` on the request list (sorted by due date).
- SPA: deadline badges with text ("Due in 2 days", "Overdue by 3 days"), a Due column and deadline filter on the list, a live-region deadline preview on the new-request form, and a deadline panel with the extension form for Supervisors.
- Tests: 71 domain (table-driven: weekends, holidays, year boundaries, the rule changeover, extensions), 76 API integration (the agency date is fixed at Wed 2027-01-20), 59 Vitest.

## S4 – done
- Branch `s04-upload-extraction`.
- [ADR 0006](adr/0006-canonical-text-and-document-processing.md): canonical text format, text stored once (`DocumentTexts`), words without a text column, letter boxes as one Brotli blob per page, upload checks, the database queue.
- `Redactor.Detection`: `CanonicalText` and the pure `CanonicalTextBuilder` (separators `' '`, `'\n'`, `'\f'`; whitespace and control characters dropped from letters so every other character maps to one word and one letter).
- PdfPig extractor (nearest-neighbour words, Docstrum lines, unsupervised reading order) and an inspector for upload checks: signature, 10 MB, 30 pages, encryption, no text at all (scan), image-only pages inside a text PDF. Blank pages are accepted. Invalid files are never stored.
- `IDocumentStore`: filesystem (development, `.storage/documents`, keys checked against path traversal) and Blob (managed identity, no overwrite).
- `ProcessingJobs` queue: atomic claim with `READPAST` and a 5-minute lease, an in-process wake-up signal plus 5 s polling, retries at 10 s, 40 s, 90 s, permanent failure for unreadable or missing files. The worker also purges documents after 7 days. Migration `DocumentsAndJobs`.
- API: upload (multipart, 413 above the cap under Kestrel), list, get, file (attachment, `nosniff`, `no-store`), text, reprocess, delete (Supervisor). All audited; the file name is not logged; the worker's events use the System role. Logs carry ids, counts and exception types only (checked in a smoke run).
- SPA: documents section on the request page (upload with limits stated up front, status in words, live-region announcements when processing finishes), document page with the extracted text by page (default, accessible view) and pdf.js page images (lazy chunk, loaded on demand), reprocess, and delete with a confirmation step. Fixed the S3 request page, which rendered the deadline panel above the heading and a stray attribute line as text.
- Tests: 92 domain, 17 detection, 29 PDF (extractor, codec, storage), 107 API integration (31 new: upload checks, worker, queue claims, lease expiry, retries, purge, audit), 78 Vitest.

## S5 – done
- Branch `s05-synthetic-data`.
- [ADR 0007](adr/0007-synthetic-dataset-and-gold-labels.md) and the [labeling guide](labeling-guide.md): what is redacted and what is released (officials in their role, department contacts, public places, code-violation and permit sites, public-comment speakers, SSN-shaped case numbers), spans, tags and the file format.
- `Redactor.Detection`: `Categories` (9 codes), `GoldLabel`, `LabelTags`, `CharRange`.
- `tools/Redactor.SyntheticData`: ten QuestPDF templates with Bogus and curated fake data (fictional city, 555-01xx phones, `example` domains, Luhn and ABA-valid numbers). Commands: `generate` (default), `verify`, `show <id>`. Each template labels values as it writes them; the generator reads every PDF back with `PdfPigExtractor` and locates the labels in that canonical text. A value that is not found fails generation; a collision redraws that one document (at most 5 times; none were needed with seed 42).
- `data/synthetic`: 100 PDFs, 70 dev / 30 test stratified by template, 1,551 labels (983 redact, 568 release), `manifest.json` with per-file hashes and a dataset hash. Byte-identical for the same seed (Lato only, system fonts off, fixed metadata dates).
- Findings: reading order held on tables, the two-column form and address blocks (no segmenter change needed). A page-spanning value is interrupted by the footer and next header, so labels have `segments`. Narrow table cells break long emails mid-word (`word-break`, 24 labels).
- Tests: 29 in `Redactor.SyntheticData.Tests` (locator rules, split, reproducibility, values well-formed, the committed dataset verifies and regenerates to the same hash). The regeneration test passes on the Linux CI runner too, so the files are identical across operating systems.
- Browser check of the S4 pdf.js page view, carried over from S4: headless Edge (puppeteer-core, run from a scratch folder) signed in as Staff, uploaded `dev-010.pdf`, waited for processing and rendered pages 1 and 3 with no console errors or failed requests. The API log held ids and counts only.

## S6 – done
- Branch `s06-rules-eval`. [ADR 0008](adr/0008-rule-detection-and-evaluation.md).
- `Redactor.Detection` (pure): eight rule detectors (SSN with issuable parts and a case-number exclusion, NANP phone, email, date of birth, CA driver's license, card with Luhn, routing with ABA, account number). Values without a check digit need a label, found before the value, to its left on the same row, or in the table column header (nearest digit-free line above).
- `TextLayout`, `PageFurniture` and `TextView`: rules run over a body view without running headers and footers, and matches map back to segments, so a page-spanning value gets several ranges (S5 finding). Emails broken inside narrow table cells are rejoined when the layout shows a cell continuation (S5 finding).
- `SpanMerger`, `RegionBuilder` (letter boxes, one rectangle per line), `SpanLocator` for S10 (normalized exact match, context for repeats, ignore case, fuzzy within 10%), `Scorer` (item and character level).
- `tools/Redactor.Eval`: checks the dataset against the manifest, runs the application's extractor and rules, writes [rules-only-dev.md](eval/rules-only-dev.md) and `.json` (commit, rule set `rules-1`, dataset hash). `test` is refused without `--allow-test`.
- **Baseline on dev**: rule categories recall 100%, precision 66.8%, F2 0.910, character leak 0%; all categories recall 40.9%, leak 60.6%. 140 of 399 released labels flagged, all office phone numbers (77) and staff or office emails (63); no SSN look-alike flagged. Tuned on dev (two fixes from its misses: a wrapped date under a column header, an email split as `example.co` / `m`), so optimistic.
- App: the extraction job runs the rules and saves a `DetectionRun`, `Suggestions` (offsets and segments, no text) and `SuggestionRegions` in the same transaction, with a `document.detect` audit event holding counts per category. Migration `RuleSuggestions` (also a `Categories` lookup seeded from the detection codes). `GET /documents/{id}/suggestions` (Staff, no-store). The document page lists the suggestions (category, value read from the text by offset, pages, reason, confidence).
- Smoke run against the local API with `dev-010.pdf`: 15 suggestions, rejoined emails, page-4 regions; the API log held ids and counts only.
- Tests: 84 detection (rules, look-alikes, wrapped and broken values, furniture, regions, locator, scorer), 3 eval (a fresh dev run reproduces the committed summary; `test` refused), 112 API integration (4 new: suggestions point into the text, audit has counts only, 404, delete removes suggestions), 81 Vitest.

## S7 – done
- Branch `s07-review`. [ADR 0009](adr/0009-review-decisions-and-review-screen.md).
- Domain: `Suggestion.Decide` (who and when; Pending undoes), `Document.CanReview` (ReadyForReview, InReview, Returned) and the first decision moving a document to InReview. Reprocessing is now allowed while a document is ReadyForReview (no decision yet), which is how documents extracted before S6 get suggestions; once review starts it is refused.
- `Redactor.Detection.Occurrences`: the normalized key that groups repeats of a value (emails ignore case and whitespace; other values keep letters and digits only). Groups are computed on read from the text; only a group id and count are served, nothing is stored.
- API: `PATCH /suggestions/{id}` (`{status, rowVersion}`) and `POST /suggestions/{id}/accept-all-occurrences` (pending repeats only; rejected ones are kept and counted as skipped). Both check the row version before and on save (409), refuse documents no longer open for review (409), move the document to InReview with a conditional update, and are audited (`suggestion.decide`, `suggestion.accept_all`) with ids, categories and statuses only. The list now carries the document status, `canReview`, progress, row versions, decider and time, and occurrence groups. Row-version decoding moved to a shared helper. No schema change.
- SPA: the document page is the review screen. A listbox with a roving tabindex (arrows, Home, End; A, R, U while focused), a detail panel with Accept, Reject, Accept all N occurrences and Undo, a `<progress>` and a sentence of totals, live-region announcements that move on to the next pending item, and a reload with an alert on 409. The text view outlines and numbers each suggestion (the tag selects it in the list); the page view draws them over the pdf.js canvas as percentage-positioned boxes (pattern and label per category, outline and symbol per status, a legend, a ring on the selection). Selecting anywhere syncs the other views. Read-only once a document is submitted; a "Check it with the rules" button for documents processed before S6.
- Browser check in headless Edge (puppeteer-core from a scratch folder) on `dev-010.pdf`: 8 Tabs reach the list, all 15 suggestions decided with single keys, every decision announced, U undid one, End turned the page view to page 4. No console errors or failed requests, and the API log held no values. The check found that the page image rendered at 300 px (measured on the wrapper instead of the column) and that solid outlines hid accepted values; both fixed.
- Tests: 112 domain (16 new: decisions, review states, reprocessing), 90 detection (6 new: occurrence keys), 123 API integration (12 new: accept, change and undo, stale token, malformed input, unknown id, submitted document, occurrence groups, accept all keeping rejections, audit without values, reprocessing before and after review starts), 104 Vitest (23 new: review model, listbox keyboard behavior, review screen flows, overlay, conflict, read-only).

## S8 – done
- Branch `s08-manual-a11y`. [ADR 0010](adr/0010-manual-redactions-and-accessibility-testing.md), [accessibility.md](accessibility.md).
- Manual redactions: `POST /documents/{id}/suggestions` with text ranges (one suggestion per range, up to 100) or a box on a page; `DELETE /suggestions/{id}?rowVersion=` removes a manual one (rule suggestions are rejected instead); `GET /categories` for the picker. Source Manual, accepted by the reviewer who adds it, fixed reason, no confidence. Pure `ManualSelection` in Detection (trim, split at page breaks; letters inside a box, one segment per run). Regions come from the letter boxes for text and are the drawn rectangle for a box. A box over no text has no segments and its own occurrence group. Duplicates in the same category are skipped or answer 409. Audited as `suggestion.add_manual` and `suggestion.remove_manual` without text. No schema change.
- SPA: **Add a redaction** (the keyboard path): search the extracted text (case ignored, whitespace and in-word line breaks tolerated), tick the matches, choose a category; or select text with the mouse and "Use the selected text". **Draw a redaction box** on the page images: drag, or arrow keys to move, Shift+arrows to resize, Enter to add, Escape to cancel; converted to PDF points with pdf.js. Remove button for manual items. Text pieces carry their offsets; overlapping suggestions keep their tags.
- WCAG 2.1.4: the A, R, U shortcuts can be turned off or remapped (letters or digits, no clashes), kept in `localStorage`; the hint states the current keys.
- Holiday calendar page for Supervisors (`/holidays`): list by year with weekdays, add, remove with confirmation and focus management.
- Forced-colors stylesheet: outlines in system colors, the selection ring (a shadow) redrawn as a `Highlight` outline, bordered labels. Confirmed in a test that the patterns are removed and the outline and label remain.
- `tests/Redactor.Web.E2E` (Playwright 1.66, axe 4.14): axe with WCAG 2.0/2.1 A and AA rules on every page and review state (zero violations), the S8 demo with the keyboard only, the mouse selection path, reflow at 320 px and 640 px (200%), forced colors. Runs against its own database and port; a CI `e2e` job with SQL Server 2022 as a service container. The root `.gitignore`'s `*.e2e` matched the folder, so it has an exception.
- The tests found and S8 fixed: the search missed a name broken after its hyphen in a table cell (dev-010); visually hidden text in a wide table escaped its scroll region and widened the page at 320 px (`.table-scroll` is now positioned); and, in CI only, an overlay label near the right edge stuck out past the page at 320 px (labels in the right half now grow leftwards).
- Tests: 115 domain (3 new), 99 detection (9 new: selections and boxes), 145 API integration (22 new: text and box redactions, trimming, batches and occurrence groups, duplicates, clamping, validation, refusals, removal, stale tokens, audit without text, categories), 130 Vitest (26 new: search, pieces with offsets, selection mapping, manual add/remove, errors, shortcuts off and remapped, keyboard box drawing, holiday page), 16 Playwright (all passing locally in Edge against LocalDB).

## S9 – done
- Branch `s09-approval-export`. [ADR 0011](adr/0011-approval-workflow-and-verified-export.md).
- Workflow: `POST /documents/{id}/submit` (nothing pending), `approve` (Supervisor; not the submitter, `Workflow:RequireSeparateApprover`), `return` (Supervisor, comment required; withdraws an approval and its export), `GET /documents/{id}/workflow` (history, exports, what the user may do). `Approval` rows keep the history and the comment; the audit events (`document.submit|approve|return`) do not hold the comment. Migration `ApprovalsAndExports`.
- Export: `POST /documents/{id}/exports` (Supervisor) pins text positions, runs pdfSweep on every accepted region (manual boxes included), rebuilds the file from page content and resources (`PdfSanitizer`) and runs nine checks (`ExportVerifier`: both extractors, glyphs under boxes, raw bytes in every encoding and font code, hidden structures, one revision, boxes drawn, text kept). The file is stored only if every check passes; a failed export keeps its report (counts, pages, suggestion ids; never values). `GET /exports/{id}` (report), `GET /exports/{id}/file` (latest passing export of an Exported document; each download audited as `export.download`). The purge deletes exports and their files.
- SPA: an "Approval and export" panel on the document page: submit, approve, return with a required comment (inline error, focus moves to it), export, the report as a table with Passed/Failed in words and symbols, the download link, and the history. Focus moves to the heading or the report after each step; a live region announces the outcome.
- The verifier found two real defects while it was being built, both fixed: pdfSweep drops the advance of a `Tj` it removes whole, so the next text slid under the box (every text-show operation now gets an absolute `Tm` first, `TextPositionNormalizer`); and PdfPig reports rotated pages in display space, so nothing was redacted on them (the extractor now stores unrotated user space, as ADR 0006 always said).
- Tests: 128 domain (13 new: the state machine, separation of duties, comments), 99 detection, 148 PDF plus 1 skipped by platform (107 new: the leak test over all 100 synthetic documents, the hiding-places fixture, an unredacted file failing every leak check, reports never quoting values, an incremental update, rotated pages, a box over no text, an image under a box, the counting rules, rotated extraction), 164 API integration (19 new: the workflow, role matrix, separation of duties, comments kept out of the audit log, export refused before approval, a verified export and its download, a return withdrawing it, purge of export files), 140 Vitest (10 new: the panel), 17 Playwright (1 new: the S9 demo with the keyboard and axe on four panel states). All passing locally (Edge, LocalDB).

## S10 – next
- Branch `s10-llm-detector`.
- `IContextualDetector` on `IChatClient` with a versioned prompt and JSON schema; chunker, validation, repair retry, resilience, cache, token accounting and the daily budget guard; Fake and Ollama providers; fuzzy locating, unlocatable reporting and the AI-incomplete banner (design plan, S10).
- Run the NVDA script in `docs/accessibility.md` (now steps 1–26) and record the results.

## Open issues
- **Image redaction needs Windows.** pdfSweep for .NET is built for .NET Framework only (NU1701 suppressed) and clears image pixels with System.Drawing, which .NET supports on Windows only. On Linux a box over an image fails the export (safely, with a message). S12: host on Windows App Service, or accept the limit and say so in the UI. CI (Ubuntu) runs only the refusal test; the image test runs on Windows.
- The PdfPig-made test fixtures use Helvetica with `/StandardEncoding`, which iText looks up as a .NET encoding name; a small provider maps it to Latin-1. Real PDFs with symbols in StandardEncoding (curly quotes, dashes) may get slightly wrong glyph widths in pdfSweep; the verifier's `text.kept` and `glyphs.under-boxes` checks would catch a visible effect.
- `TextPositionNormalizer` reads iText's text-render events to pin positions before pdfSweep. If an iText upgrade changes pdfSweep's handling of removed `Tj` operations, the step may become unnecessary; the PdfPig-fixture tests show whether it is.
- Exports run synchronously in the request (well under a second for the synthetic documents). Move them to the job queue if large documents or many concurrent exports make requests slow.
- No rendering check: `boxes.drawn` checks the drawing operations, and pixel clearing under boxes is left to pdfSweep. Add a PDFium render check if an agency needs it.
- The suggestion service does not re-check, inside its transaction, that the document is still open; a decision racing with a submit could leave a pending suggestion on a submitted document. Approval and export both refuse while anything is pending, so nothing is released, but the reviewer would need a return.
- Docker Desktop is not installed locally. Integration tests use LocalDB here and Testcontainers (`mssql/server:2022-latest`) in CI, where they have passed since S2. Docker is also needed for SQL Server 2025 (vector support) in v2.
- The repo is on GitHub at github.com/eduong8366/cpra-redactor (public). S1's only CI run failed in the Secret scan job, not because of a finding: gitleaks-action asked for the range `d9ec7f7^..7264ce4`, and the root commit has no parent. S2–S9 were merged in PRs #1–#8 (S9: `s09-approval-export`, CI green on all four jobs).
- AB 1821: confirm the chaptered text on leginfo in a browser (business-day definition, chapter number, operative date, any transition rule, SB 1034 sunset) and update ADR 0005. If it differs, add a rule row by migration.
- Changing the holiday table does not recalculate deadlines already stored on requests (by design, ADR 0005). Consider a Supervisor action to recalculate open requests if agencies need it.
- The default holiday list is a demo default (CalHR closures). Gov. Code §6700 lists more holidays, and cities and counties set their own.
- `EnableRetryOnFailure` is off: the explicit transactions in the audit log and request service must first be wrapped in an execution strategy. Needed for Azure SQL (S12).
- The hash chain cannot by itself detect removal of the newest rows (there is no later row to break). The trigger and permissions block it for the app; to detect it after the fact, periodically record the head hash outside the database (for example in the deployment logs or Blob storage). Do it in S12, with the storage account.
- S12: add forwarded-headers handling for App Service so HTTPS detection and per-address rate limiting see the client, not the proxy.
- CI warns that actions/checkout@v4, setup-dotnet@v4, setup-node@v4, upload-artifact@v4 and gitleaks-action@v2 target Node 20 (the runner forces them onto Node 24). Bump them when newer majors exist.
- The UI is checked by axe, Playwright keyboard runs, unit tests and forced-colors and reflow tests (S8, S9), but **not yet with a screen reader**. The NVDA script in `docs/accessibility.md` (steps 1–26) needs a person to run it and record what NVDA says; its results row is marked "Not run yet".
- Optional: install gitleaks locally and add it as a pre-commit hook.
- The `e2e` CI job ran green on the S8 pull request. The S9 test exports a document in CI on Linux; dev-010 has no images, so pdfSweep needs no System.Drawing there.
- The manual text search runs in the browser over the document text. Fine at the 30-page cap; larger documents would need a server-side search that returns offsets.
- Manual redactions have no "propagate to every occurrence" action: the search plus "Select all" covers it, so a reviewer sees each match first. Reconsider with S10 if AI suggestions make it common.
- The Blob document store is untested against Azure (no Azurite in CI). Test it in S12 with the managed identity, add the Blob lifecycle rule as a backstop to the purge, and add a storage check to `/health/ready`.
- When a Content-Security-Policy is added (S12), allow `worker-src 'self'` for `/pdfjs/pdf.worker.min.mjs`.
- PdfPig reading order held on every S5 layout (tables, a two-column form, address blocks). It is still untested on multi-column flowing text and on PDFs from other producers (Word, OCR), since all synthetic files come from QuestPDF.
- Deleting a request is not possible, so documents never orphan; if request deletion is added, decide what happens to their documents (the FK is `Restrict`).
- Changing a template rewrites all 100 PDFs (about 4.6 MB). Regenerate only when a template or the extractor changes, and record the new dataset hash in eval reports.
- The local development database has check requests with synthetic uploads (S5 browser check, S6 smoke run, three S7 review runs); the documents purge after 7 days.
- Rules flag every phone number and email, so offices' numbers and staff emails are 140 of the dev false positives. An agency allow-list (own email domain, published numbers) would remove most of them; it is left out of the rules-only baseline on purpose (ADR 0008). Revisit after S11.
- The rule heuristics (page furniture, cell continuation, column headers) are only tested on QuestPDF output. Try a few Word-exported and multi-column PDFs before S11.
- Change `RuleEngine.Version` (now `rules-1`) whenever a rule changes after this merge, and rerun the eval in the same commit (a test enforces the summary).
- Bulk decisions (`POST /documents/{id}/suggestions/bulk` in the plan) are not built; Accept all occurrences covers the repeated-value case. Add them if reviewers ask for "accept all of this category".
- Occurrence groups read the document text on each list or decision request. Fine at the 30-page cap; cache the keys per detection run if documents grow.
- The review overlay and redaction assume PdfPig, pdf.js and iText agree on the page origin. Rotation is now handled (S9, tested at 90/180/270); a MediaBox or CropBox with a non-zero origin is still untested. Check one with the Word-exported samples.
