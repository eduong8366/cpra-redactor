# CPRA Redaction Assistant

A review tool for California Public Records Act (CPRA) responses. Staff upload a document, the tool flags likely sensitive items, a person accepts or rejects each one, a supervisor approves, and the exported PDF has the accepted items **permanently removed**, not just covered with a black box.

> **The software suggests; a person decides.** Nothing is redacted or released without human approval. Suggestions are not legal advice. This is a portfolio project that uses **synthetic data only**.

**Status:** in development. See the [design and implementation plan](docs/design-plan.md) and the [roadmap](docs/roadmap.md).

## Planned features (v1)
- Upload of text-based PDFs, with text extraction that keeps word-level page coordinates
- Two-layer detection: deterministic rules (SSNs, phone numbers, email addresses, …) plus a language model for context-dependent items (names, home addresses, medical mentions)
- Keyboard-accessible review screen targeting WCAG 2.1 AA
- True redaction on export, with automatic verification that the removed text cannot be extracted
- Append-only, hash-chained audit log; Staff and Supervisor roles with an approval step
- Request tracking with configurable statutory response deadlines (business days and holidays)
- An evaluation harness that measures recall and precision on about 100 labeled synthetic documents, rules-only against rules plus AI

## Tech stack
C# / ASP.NET Core (.NET 10) · Entity Framework Core · SQL Server · Angular 22 · Azure OpenAI (behind a swappable interface) · Azure App Service · GitHub Actions · xUnit · Vitest

See the [architecture decision records](docs/adr/README.md) for why each piece was chosen.

## Run locally
Prerequisites: .NET 10 SDK, Node 24 LTS, and SQL Server. On Windows, SQL Server Express LocalDB (installed with Visual Studio) works with no setup; elsewhere, set `ConnectionStrings:Redactor` to any SQL Server 2022 or later.

```bash
# Choose passwords for the two demo accounts (stored in user-secrets, outside the repository).
# Identity requires at least 12 characters with upper case, lower case, a digit and a symbol.
dotnet user-secrets set "DemoUsers:StaffPassword" "<choose one>" --project src/Redactor.Api
dotnet user-secrets set "DemoUsers:SupervisorPassword" "<choose one>" --project src/Redactor.Api

# Build the Angular app into the API's wwwroot
cd src/Redactor.Web
npm ci
npm run build

# Run the API (it also serves the UI). In Development it applies migrations and seeds the demo users.
cd ../..
dotnet run --project src/Redactor.Api --launch-profile http
# open http://localhost:5288
```

Demo accounts:

| Email | Role | Can |
|---|---|---|
| `staff@demo.test` | Staff | Create and edit records requests, see deadlines and preview them, upload PDFs, review suggestions, submit a review for approval and download an approved export |
| `supervisor@demo.test` | Supervisor | Everything Staff can, plus approve or return a review, export the redacted PDF, extend a deadline, change the holiday calendar, delete documents, and view the audit log and verify its hash chain |

For front-end development with live reload, run the API as above and start `npm start` in `src/Redactor.Web`, then open http://localhost:4200 (API calls are proxied).

Uploaded files and exports are stored under `src/Redactor.Api/.storage/documents` (gitignored). Set `Storage:Provider` to `Blob` with `Storage:BlobServiceUri` to use Azure Blob Storage with a managed identity instead.

To change the schema: `dotnet tool restore`, then
`dotnet ef migrations add <Name> --project src/Redactor.Infrastructure --startup-project src/Redactor.Api --output-dir Persistence/Migrations`.

## Audit log
Sign-ins, failed sign-ins and every change are written to `AuditEvents` in the same transaction as the change. The log holds identifiers and field names only, never request descriptions or document text. It is protected three ways:
- each row stores a SHA-256 hash over its content and the previous row's hash, and `GET /api/v1/audit/verify-chain` recomputes the whole chain;
- a trigger rejects `UPDATE` and `DELETE` on the table;
- [`grant-app-permissions.sql`](src/Redactor.Infrastructure/Persistence/Sql/grant-app-permissions.sql) gives the application's database user `INSERT` and `SELECT` only on that table, and no rights to alter it or disable the trigger.

## Tests
```bash
dotnet test                      # backend (unit and API integration tests)
cd src/Redactor.Web
npm run lint && npm run test:ci  # frontend
```

The Playwright and axe suite in `tests/Redactor.Web.E2E` starts the API with its own database and checks every page for WCAG 2.1 AA violations, the review flow with the keyboard only, the approval and export flow, reflow at 320 px and forced colors. See [docs/accessibility.md](docs/accessibility.md) for how to run it and for the manual NVDA script.

API integration tests create a throwaway database for each test fixture. They use LocalDB on Windows, a Testcontainers SQL Server elsewhere (CI), or the server in `REDACTOR_TEST_SQL` (a connection string, or `container` to force Docker).

## License
[AGPL-3.0](LICENSE). The redaction engine (iText pdfSweep) is AGPL-licensed; see [ADR 0002](docs/adr/0002-pdf-libraries-and-licensing.md).

## Response deadlines
Each request stores its determination deadline under Gov. Code §7922.535, calculated from the date received by the rule in force on that date. See [ADR 0005](docs/adr/0005-cpra-deadline-rules.md) for the sources and the counting rules.

| Received | Rule | Period | Extension |
|---|---|---|---|
| Before 2027-01-01 | `CPRA-CALENDAR` | 10 calendar days; a deadline on a weekend or holiday moves to the next business day | up to 14 more days |
| From 2027-01-01 | `CPRA-AB1821` | 10 business days (AB 1821) | up to 14 more business days |

- The holiday calendar starts with California state office closures and can be changed by a Supervisor (`/api/v1/deadlines/holidays`).
- `GET /api/v1/deadlines/preview?receivedDate=…` shows the deadline a date would get and the holidays it skips. The new-request form uses it.
- A Supervisor can grant one extension per request, with one of the unusual circumstances in §7922.535(c), up to the original deadline.
- The request list can be filtered to requests due within three days or overdue, and shows the time left as text.

The AB 1821 rule is based on two law-firm summaries; the chaptered text still has to be checked (ADR 0005).

## Documents
Staff upload PDFs to a request. Each upload is checked before anything is stored:

| Check | Limit or rule |
|---|---|
| File type | Must start with the PDF signature (the file name does not matter) |
| Size | 10 MB (`Documents:MaxFileBytes`) |
| Pages | 30 (`Documents:MaxPages`) |
| Encryption | Password-protected or encrypted PDFs are refused |
| Text layer | Refused if no page has text (a scan), or if any page has images but no text (a scanned page inside a text PDF). Blank pages are fine |

An accepted file is stored and a job is queued in the database. A background worker extracts the text with PdfPig into the **canonical text** (words in reading order, `' '` between words, `'\n'` at line ends, `'\f'` between pages) and stores every word's and letter's position. The document page shows that text page by page, which is also the accessible view, and the page images rendered with pdf.js. Failed processing can be retried; documents and everything derived from them are deleted 7 days after upload. See [ADR 0006](docs/adr/0006-canonical-text-and-document-processing.md).

## Synthetic dataset
`data/synthetic` holds 100 generated PDFs (70 `dev`, 30 held-out `test`) from ten templates (incident report, code-enforcement complaint, email thread, HR memo, permit application, 311 request, meeting minutes, medical-accommodation letter, invoice, multi-page case file) and 1,551 labels: 983 values to redact and 568 look-alikes to release, such as officials acting in their role, department phone numbers, and case numbers shaped like SSNs. Every name, number and address is made up.

```bash
dotnet run --project tools/Redactor.SyntheticData -- --count 100 --seed 42   # regenerate (byte-identical for the same seed)
dotnet run --project tools/Redactor.SyntheticData -- verify                  # re-extract every PDF and check every label
dotnet run --project tools/Redactor.SyntheticData -- show dev-010            # a document's extracted text with its labels marked
```

Labels are offsets into the text the application's own extractor produces. Generation fails if any value cannot be found there. Values that wrap across lines, break inside a table cell or continue on the next page are tagged, so the evaluation can report them separately. See the [labeling guide](docs/labeling-guide.md) and [ADR 0007](docs/adr/0007-synthetic-dataset-and-gold-labels.md).

## Detection and evaluation
After extraction, the worker runs pattern rules for Social Security, phone, card, bank account, routing and driver's license numbers, email addresses and dates of birth. Checksums (Luhn, ABA), validity checks and nearby labels (just before the value, to its left, or the table column header) keep look-alikes such as case numbers out. Each suggestion stores offsets and page rectangles built from letter boxes, never the text; the document page lists them. Names, home addresses and medical details are left to the AI detector (S10). See [ADR 0008](docs/adr/0008-rule-detection-and-evaluation.md).

```bash
dotnet run --project tools/Redactor.Eval -- --split dev   # writes docs/eval/rules-only-dev.md and .json
```

The rules-only baseline on the `dev` split: in the categories the rules cover, recall 100%, precision 66.8% (the false positives are offices' phone numbers and staff emails, which the labeling guide releases) and no leaked characters; over all categories, recall 40.9%. The full [report](docs/eval/rules-only-dev.md) lists every miss and false positive. The `test` split is held out for S11.

## Review
The document page is the review screen. Suggestions are listed in text order as a listbox: Tab reaches it once, the arrow keys, Home and End move, and A, R and U accept, reject or undo while it has focus (buttons do the same). After each decision the screen moves on to the next pending item and announces what is left ("Accepted item 3. 12 of 40 pending."). "Accept all occurrences" accepts the pending repeats of a value and leaves deliberate rejections alone. On the page images, every suggestion is drawn with a pattern and label for its category and an outline style and symbol for its status, never color alone. Selecting in the list, the text or the page selects in the others. Decisions use row versions (409 when someone else changed the suggestion first) and are audited without the values. See [ADR 0009](docs/adr/0009-review-decisions-and-review-screen.md).

Reviewers add what the rules miss under **Add a redaction**: search for the text (case and line breaks ignored), tick the matches and choose a category. A mouse user can also select the text in the extracted text view. On the page images, **Draw a redaction box** covers a signature or a photo; the box is dragged with the mouse or moved and sized with the arrow keys. Manual redactions are accepted when added and can be removed. The single-key shortcuts can be turned off or remapped. See [ADR 0010](docs/adr/0010-manual-redactions-and-accessibility-testing.md).

## Accessibility
The target is WCAG 2.1 AA. axe runs on every page in CI with zero violations allowed. The keyboard shortcuts, the manual NVDA and keyboard test script and its results are in [docs/accessibility.md](docs/accessibility.md).

Supervisors manage the holiday calendar that the deadline engine skips under **Holidays**.

## Approval and export
When every suggestion is decided, the reviewer submits the review. A supervisor approves it, or returns it with a comment saying what to change. The person who submitted cannot approve their own review (`Workflow:RequireSeparateApprover`). An approved document is exported in four steps:

1. Everything under the accepted redactions, manual boxes included, is **removed from the file** with iText pdfSweep: glyphs, vector paths and image pixels. A black box is drawn in its place.
2. The file is rebuilt from page content and resources only. Metadata, comments, form fields, bookmarks, attachments, scripts, layers and alternate text are left behind, and the file is written as one revision.
3. Nine checks run on the result. Two extractors (PdfPig and iText) and a raw-byte scan must not find any redacted value. No character may remain under a box, and no hidden structure may survive. The file must have one revision, every box must be drawn, and text away from the boxes must be kept.
4. The file is stored and offered for download **only if every check passes**. A failed export keeps its report, which names the failed checks and the suggestions involved, never the values.

Each download is audited. Returning a document withdraws its export. Exports are deleted with their document after 7 days. The leak test runs the same checks on all 100 synthetic documents with every sensitive item redacted. See [ADR 0011](docs/adr/0011-approval-workflow-and-verified-export.md). Redacting an image needs a Windows host (System.Drawing). Elsewhere, a box over an image fails the export instead of leaving the pixels.
