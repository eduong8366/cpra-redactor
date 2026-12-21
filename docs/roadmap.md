# Roadmap

Milestones from the [design and implementation plan](design-plan.md). v1 is complete when S13 is done; v2 (RAG citations) is optional and starts only after that.
Each milestone ends with a working demo.

| # | Milestone | Status |
|---|---|---|
| S1 | Scaffold: solution, Angular shell, CI, ADRs | ✅ Done |
| S2 | Data model, auth and roles, audit log, request CRUD | ✅ Done |
| S3 | CPRA deadline engine (verify statute first) | ✅ Done |
| S4 | Upload and text extraction with coordinates | ✅ Done |
| S5 | Synthetic dataset generator and labels | ⏭ Next |
| S6 | Rule detectors, span mapping, eval harness v0 (rules baseline) | |
| S7 | Review screen | |
| S8 | Manual redactions and accessibility hardening | |
| S9 | Approval workflow and true-redaction export with verification | |
| S10 | LLM detector (local and fake providers) | |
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

## S5 – next
- Branch `s05-synthetic-data`.
- `tools/Redactor.SyntheticData`: about 10 seeded templates (incident report, code-enforcement complaint, email thread, HR memo, permit application, 311 complaint, meeting minutes, medical-accommodation letter, invoice, multi-page case file), including tables, line-wrapped and page-spanning items, and labels as offsets into the canonical text.
- Validation that every label is found in the text PdfPig extracts (this also tests the S4 reading order on tables and columns).
- Demo: generate the dev and test splits reproducibly and show the label check passing.

## Open issues
- Docker Desktop is not installed locally. Integration tests use LocalDB here and Testcontainers (`mssql/server:2022-latest`) in CI, where they have passed since S2. Docker is also needed for SQL Server 2025 (vector support) in v2.
- The repo is on GitHub at github.com/eduong8366/cpra-redactor (public). S1's only CI run failed in the Secret scan job, not because of a finding: gitleaks-action asked for the range `d9ec7f7^..7264ce4`, and the root commit has no parent. S2 and S3 were merged in PRs #1 and #2; merge `s04-upload-extraction` once CI passes.
- AB 1821: confirm the chaptered text on leginfo in a browser (business-day definition, chapter number, operative date, any transition rule, SB 1034 sunset) and update ADR 0005. If it differs, add a rule row by migration.
- Changing the holiday table does not recalculate deadlines already stored on requests (by design, ADR 0005). Consider a Supervisor action to recalculate open requests if agencies need it.
- There is no UI for the holiday calendar yet (API only). Add a small Supervisor page, possibly with S8.
- The default holiday list is a demo default (CalHR closures). Gov. Code §6700 lists more holidays, and cities and counties set their own.
- `EnableRetryOnFailure` is off: the explicit transactions in the audit log and request service must first be wrapped in an execution strategy. Needed for Azure SQL (S12).
- The hash chain cannot by itself detect removal of the newest rows (there is no later row to break). The trigger and permissions block it for the app; to detect it after the fact, periodically record the head hash outside the database (for example in the deployment logs or Blob storage). Consider in S9 or S12.
- S12: add forwarded-headers handling for App Service so HTTPS detection and per-address rate limiting see the client, not the proxy.
- CI warns that actions/checkout@v4, setup-dotnet@v4, setup-node@v4, upload-artifact@v4 and gitleaks-action@v2 target Node 20 (the runner forces them onto Node 24). Bump them when newer majors exist.
- The UI has been checked with unit tests and HTTP smoke tests, not yet in a browser with a screen reader; the axe and Playwright pass is planned for S8.
- Optional: install gitleaks locally and add it as a pre-commit hook.
- The pdf.js page view has unit tests with a fake renderer and the worker file is served, but it has not been checked in a real browser yet. Do that at the start of S5 (`npm run build`, run the API, open a document, switch to "Page images"), and in the S8 Playwright pass.
- The Blob document store is untested against Azure (no Azurite in CI). Test it in S12 with the managed identity, add the Blob lifecycle rule as a backstop to the purge, and add a storage check to `/health/ready`.
- When a Content-Security-Policy is added (S12), allow `worker-src 'self'` for `/pdfjs/pdf.worker.min.mjs`.
- PdfPig's reading order is untested on multi-column layouts and tables; the S5 label check will show whether a different page segmenter is needed (ADR 0006).
- Deleting a request is not possible, so documents never orphan; if request deletion is added, decide what happens to their documents (the FK is `Restrict`).
