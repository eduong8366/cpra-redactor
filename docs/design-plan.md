# Design and implementation plan

This is the plan the project is built against. Progress is tracked in [roadmap.md](roadmap.md), and individual decisions are recorded in [adr/](adr/README.md).

## Context
California public agencies answer California Public Records Act (CPRA) requests. Before a document is released, staff must remove information the law exempts, such as private personal details. Reading every page by hand is slow and error-prone. Missing an item leaks private information; over-redacting hides information the public is entitled to see.

This application lets a staff member upload a text-based PDF. Deterministic rules and a language model suggest likely sensitive items, a person accepts or rejects each one, a supervisor approves, and the app exports a PDF where the accepted items are **truly removed**. Every step is recorded in an audit log.

**Core principle: the AI suggests and the human decides.** Nothing is redacted or released without human approval, in line with the City of Sacramento's requirement that generative-AI output be reviewed by a person. The application does not give legal advice.

The project's central measurement compares rules-only detection against rules plus AI on about 100 labeled synthetic documents. An optional v2 adds retrieval-grounded CPRA citations beside each flagged item.

**Non-goals:** training or fine-tuning a model, OCR of scanned documents (v1), handling real government records, automatic release without human approval, and legal conclusions.

---

## 1. Key decisions

| Area | Choice | Why |
|---|---|---|
| Shape | Modular monolith: one ASP.NET Core app that also serves the Angular build | One App Service, same-origin cookies, no CORS, simple and free to host. See [ADR 0004](adr/0004-modular-monolith.md). |
| PDF extraction | **UglyToad.PdfPig** (Apache-2.0) | Letter- and word-level boxes, reading-order word extraction, font information. Free. |
| True redaction | **iText Core + pdfSweep** (AGPL-3.0 or commercial), behind `IPdfRedactor` | Removes glyphs, vector paths and image pixels under a region instead of drawing a box on top. The repository is AGPL-3.0 to satisfy the license; an agency would buy a commercial license or swap in another implementation. See [ADR 0002](adr/0002-pdf-libraries-and-licensing.md). |
| Rejected PDF options | Aspose and Syncfusion (paid, or a community license needing per-user keys); PDFsharp (MIT, no redaction, so hand-rewriting content streams is high risk); MuPDF.NET (AGPL, less mature .NET bindings) | |
| Page rendering in UI | **pdf.js** (`pdfjs-dist`, Apache-2.0) canvas with an absolutely positioned highlight overlay | |
| Synthetic PDFs | **Bogus** (MIT) for fake data, **QuestPDF** (Community license, free below $1M revenue) for layout | |
| LLM abstraction | **Microsoft.Extensions.AI `IChatClient`** with a project `IContextualDetector` on top | The standard .NET swap point. Implementations: Azure OpenAI, Ollama (free local development) and Fake (tests). See [ADR 0003](adr/0003-llm-abstraction.md). |
| LLM output | Structured outputs (`json_schema`, strict), validated again with JsonSchema.Net plus domain checks | |
| Resilience | `Microsoft.Extensions.Http.Resilience` (Polly): timeout, retry with backoff that honors `Retry-After`, circuit breaker | |
| Auth | ASP.NET Core Identity, cookie auth plus antiforgery, roles `Staff` and `Supervisor`, seeded demo users | Microsoft Entra ID is a stretch goal. |
| Vector store (v2) | **SQL Server 2025 / Azure SQL native `VECTOR` type** with exact `VECTOR_DISTANCE` | The corpus is small (a few thousand chunks), so exact search is fast, and it stays in the same database with no extra service. Azure AI Search's free tier is the fallback if the vector type is unavailable on the free SQL tier. |
| Tests | xUnit, Shouldly, Testcontainers for SQL Server, Vitest for Angular, Playwright plus `@axe-core/playwright` for end-to-end and accessibility | |
| IaC / CI | Bicep in `infra/`; GitHub Actions with OIDC federated credentials (no Azure secrets stored in GitHub); gitleaks secret scan | |

### CPRA deadline: verified, not hardcoded
- Gov. Code **§7922.535** has required a determination within **10 days**, extendable by written notice by **up to 14 days** for "unusual circumstances" (defined in the same section and expanded by SB 1034 for emergencies).
- A November 2026 law-firm update reports that **AB 1821 changes these periods to *business* days.** Milestone S3 confirms the chaptered text and effective date on leginfo.legislature.ca.gov before any rule is seeded.
- Design: `DeadlineRule` rows are **effective-dated**, so the rule in force on the received date applies. Each row holds `InitialDays`, `ExtensionDays`, `DayType` (Calendar or Business), a roll-forward flag for non-business days, the statutory citation and notes. A `Holiday` table is seeded with California state holidays and can be edited per agency. For calendar-day rules, the calculation follows CCP §12/§12a: day 0 is excluded, and a deadline falling on a weekend or holiday rolls forward. Table-driven tests cover each edge case.

---

## 2. Architecture and repository layout

```
/
  LICENSE                       # AGPL-3.0
  README.md
  Redactor.slnx
  src/
    Redactor.Domain/            # entities, workflow state machine, DeadlineCalculator (pure)
    Redactor.Detection/         # canonical text model, rule detectors, chunker, SpanLocator,
                                #   RegionBuilder, merge/dedupe (pure, no I/O; used by app + eval)
    Redactor.Application/       # use cases, interfaces (IDocumentStore, IPdfExtractor,
                                #   IPdfRedactor, IContextualDetector, IAuditLog, IClock)
    Redactor.Infrastructure/    # EF Core DbContext/migrations, PdfPig extractor, iText redactor +
                                #   sanitizer, LLM detectors, blob/file storage, job queue worker
    Redactor.Api/               # ASP.NET Core: endpoints, auth, ProblemDetails, OpenAPI, serves SPA
    Redactor.Web/               # Angular app
  tools/
    Redactor.SyntheticData/     # console: generates PDFs + labels.jsonl (seeded, reproducible)
    Redactor.Eval/              # console: runs the pipeline over the dataset, writes reports
  tests/
    Redactor.Domain.Tests/  Redactor.Detection.Tests/  Redactor.Pdf.Tests/ (leak tests)
    Redactor.Api.IntegrationTests/ (WebApplicationFactory + Testcontainers)
    Redactor.Web.E2E/ (Playwright + axe)
  data/synthetic/{dev,test}/    # generated PDFs + labels (committed, small)
  docs/  design-plan.md  roadmap.md  design.md  db-diagram.md (Mermaid ER)  api.md
         user-guide.md  privacy.md  accessibility.md  labeling-guide.md  adr/  eval/
  infra/  main.bicep + modules
  .github/workflows/  ci.yml  deploy.yml  eval.yml (manual dispatch)
```

**Processing pipeline:**
1. Upload, then validate: magic bytes, size and page caps; encrypted files and pages with no text layer are rejected.
2. Store the file and enqueue a `ProcessingJob`. The queue lives in the database and a `BackgroundService` drains it.
3. Extract text with PdfPig into the **canonical text**: words in reading order, `' '` between words, `'\n'` at line ends and `'\f'` at page breaks. Every word and letter keeps its `[CharStart, CharEnd)` offsets and bounding box.
4. Run the rule detectors, then the LLM detector on chunks, then merge and dedupe.
5. Store suggestions with their page regions.
6. Human review, then supervisor approval.
7. Redact, sanitize and **verify**, then export.

**Mapping text back to the page (the hard part):**
1. Rules return offsets into the canonical text directly.
2. The LLM returns `{category, text, context_before?, reason, confidence}` per chunk. `SpanLocator` normalizes both sides: it collapses whitespace and newlines, unifies quotes and dashes, and rejoins line-end hyphenation while keeping an offset map back to the original. It then looks for an exact match in the chunk, using `context_before` to choose between duplicates. If there is no exact match, it tries a bounded fuzzy match (edit distance ≤ 10%). A span that still can't be found is recorded as **unlocatable**: it is logged, counted in the evaluation and shown to the reviewer as a warning.
3. When the same sensitive string appears elsewhere in the document, the extra suggestions are grouped under one parent so the reviewer can "accept all occurrences".
4. `RegionBuilder` maps offsets to the overlapping letters, using letter boxes rather than word boxes so that `SSN:123-45-6789` is cut precisely. It groups them by page and line and emits one rectangle per line segment, so spans that cross lines or pages naturally produce several `SuggestionRegion` rows.
5. Chunking: page-aligned chunks of about 2,000 tokens with about 200 tokens of overlap. Duplicates from the overlap are removed by offset.

**LLM failure handling:**
- Temperature 0.
- Schema plus domain validation: category in the allowed set, confidence between 0 and 1, text found in the source.
- Malformed output gets one "repair" retry; after that the chunk is marked failed.
- A document with failed chunks shows a **"AI detection incomplete for pages X–Y — review manually"** banner and cannot be submitted until the reviewer acknowledges it. Failures are never silent.

**Cost control:**
- A mini-tier model, with rules running first.
- Results cached by `(chunkHash, promptVersion, model)`.
- Per-document page and token caps, and a daily token budget enforced in code.
- Azure budget alerts at $5 and $10.
- Token usage recorded on each `DetectionRun`.

---

## 3. Database schema (EF Core, SQL Server)

Identity tables (`AspNetUsers` and related) hold users and roles.

| Table | Key columns | Notes |
|---|---|---|
| `RecordsRequest` | Id, RequestNumber (unique), Description, ReceivedDate, DeadlineRuleId FK, DeterminationDueDate, ExtendedDueDate?, ExtensionReason?, Status, CreatedByUserId, RowVersion | Due dates are computed and stored, and recomputed if the rule or holidays change before determination |
| `DeadlineRule` | Id, Name, InitialDays, ExtensionDays, DayType, RollForwardNonBusiness, EffectiveFrom, EffectiveTo?, Citation, Notes | Effective-dated |
| `Holiday` | Date (PK with Jurisdiction), Name, Jurisdiction | |
| `Document` | Id, RequestId FK, OriginalFileName, StorageKey, Sha256, SizeBytes, PageCount, Status (Uploaded/Processing/ReadyForReview/InReview/Submitted/Approved/Returned/Exported/Failed), FailureReason, AiIncomplete flag, UploadedByUserId, UploadedAt, ProcessedAt, PurgeAfter, RowVersion | |
| `DocumentText` | DocumentId PK, Text | The canonical text, stored once (ADR 0006) |
| `DocumentPage` | DocumentId+PageNumber PK, Width, Height, Rotation, CharStart, CharEnd, LetterBoxes | Letter boxes are one compressed blob per page, to keep row counts manageable (ADR 0006) |
| `DocumentWord` | Id bigint, DocumentId, PageNumber, LineIndex, CharStart, CharEnd, X0, Y0, X1, Y1 | Index on (DocumentId, CharStart). No text column: the word is a slice of `DocumentText` |
| `DetectionRun` | Id, DocumentId, Kind (Rules/Llm), RulesVersion, Provider, Model, PromptVersion, StartedAt, CompletedAt, Status, ChunkCount, FailedChunks, InputTokens, OutputTokens, EstCostUsd | |
| `Category` | Code PK, DisplayName, Description, Layer (Rule/Llm/Both) | SSN, PHONE, EMAIL, PERSON_NAME, HOME_ADDRESS, MEDICAL, DOB, DL_NUMBER, FINANCIAL_ACCT, … |
| `Suggestion` | Id, DocumentId, DetectionRunId? (null for manual), ParentSuggestionId?, Source (Rule/Llm/Manual), CategoryCode FK, CharStart, CharEnd, Reason, Confidence?, Status (Pending/Accepted/Rejected), DecidedByUserId?, DecidedAt?, RowVersion | Stores **offsets, not the sensitive text**. The text is read from the document when needed |
| `SuggestionRegion` | Id, SuggestionId FK, PageNumber, X0, Y0, X1, Y1 | One row per line segment |
| `Approval` | Id, DocumentId, SupervisorUserId, Decision (Approved/Returned), Comment, DecidedAt | Any suggestion change after approval resets it. Optional separation-of-duties rule: the approver must differ from the last reviewer |
| `Export` | Id, DocumentId, ApprovalId FK, StorageKey, Sha256, CreatedByUserId, CreatedAt, VerificationPassed, VerificationReportJson | Download is blocked unless verification passed |
| `AuditEvent` | Id bigint, OccurredAtUtc, ActorUserId, ActorRole, Action, EntityType, EntityId, RequestId?, DocumentId?, DetailsJson, CorrelationId, PrevHash, Hash | **Append-only**: the app's database login has INSERT and SELECT only, a trigger blocks UPDATE and DELETE, and a SHA-256 hash chain makes tampering evident (with a verification endpoint). DetailsJson never contains the sensitive text |
| `ProcessingJob` | Id, DocumentId, Type, Status, Attempts, NextAttemptAt, LockedUntil, LastError, CreatedAt, CompletedAt | Database-backed queue, claimed with READPAST and a lease (ADR 0006) |
| `LlmCacheEntry` | Key (hash) PK, ResponseJson, CreatedAt | Purged with documents |
| *(v2)* `CorpusSource` | Id, Title, Url, RetrievedAt, License/Notes | |
| *(v2)* `CorpusChunk` | Id, SourceId FK, SectionNumber, Heading, Text, Embedding `VECTOR(1536)`, TokenCount | |
| *(v2)* `Explanation` | Id, SuggestionId FK, ChunkIdsJson, Text, Abstained flag, Model, PromptVersion, CreatedAt | |

`db-diagram.md` will hold a Mermaid `erDiagram` of this schema.

---

## 4. API endpoints (`/api/v1`, ProblemDetails errors, OpenAPI with a Scalar UI in development)

**Auth:** `POST /auth/login`, `POST /auth/logout`, `GET /auth/me`, `GET /auth/antiforgery`

**Requests:**
- `GET /requests` (filter by status or due soon)
- `POST /requests`
- `GET /requests/{id}`
- `PUT /requests/{id}`
- `POST /requests/{id}/extension` (reason required)
- `GET /requests/{id}/deadline-preview?receivedDate=`

**Documents:**
- `POST /requests/{id}/documents` (multipart upload)
- `GET /requests/{id}/documents`
- `GET /documents/{id}` (status and AI-incomplete information)
- `GET /documents/{id}/file` (the original, for pdf.js)
- `GET /documents/{id}/text` (canonical text plus word map, for the accessible text view)
- `POST /documents/{id}/reprocess`
- `DELETE /documents/{id}` (Supervisor only)

**Suggestions:**
- `GET /documents/{id}/suggestions`
- `POST /documents/{id}/suggestions` (manual: charStart/charEnd *or* page plus rectangle)
- `PATCH /suggestions/{id}` (`{status, rowVersion}`; returns 409 on conflict)
- `POST /suggestions/{id}/accept-all-occurrences`
- `POST /documents/{id}/suggestions/bulk` (accept or reject a list)

**Workflow:** `POST /documents/{id}/submit` (Staff); `POST /documents/{id}/approve` and `POST /documents/{id}/return` (Supervisor, with a comment)

**Export:**
- `POST /documents/{id}/exports` (Supervisor; redacts, sanitizes and verifies)
- `GET /exports/{id}` (verification report)
- `GET /exports/{id}/file`

**Audit:** `GET /audit?requestId=&documentId=&from=&to=` (Supervisor), `GET /audit/verify-chain`

**Admin and configuration:** `GET` and `POST /admin/deadline-rules`; `GET`, `POST` and `DELETE /admin/holidays`; `GET /admin/usage` (token spend)

**v2:** `GET /suggestions/{id}/explanation` (generated, then cached), `GET /corpus/search?q=` (debugging, Supervisor only)

**Operations:** `GET /health/live`, `GET /health/ready`

---

## 5. Milestones

Each milestone ends with a working demo and an update to [roadmap.md](roadmap.md). Milestones after S1 are developed on a short-lived branch, merged once CI passes.

### Phase A: Foundation
**S1 – Scaffold.** *(Done.)* Solution and projects, Angular app (standalone components, strict mode), SPA served by the API, CI (build, test, lint, gitleaks), `.editorconfig`, AGPL license, roadmap, ADRs 0001–0004, user-secrets.
*Demo:* `dotnet run` serves an accessible Angular shell (skip link, landmarks), `/health` responds, CI passes.

**S2 – Data, auth, audit, requests.** *(Done.)* EF Core model and migrations for the core tables; Identity with roles and seeded demo users; login UI; `IAuditLog` with a hash chain plus the trigger and permission script; request create, read and update in the UI and API; integration tests with Testcontainers.
*Demo:* log in as Staff and create a request; view the audit trail as Supervisor; run the chain verification.

**S3 – Deadline engine.** *(Done. leginfo could not be read automatically; AB 1821 was confirmed from two law-firm summaries, see ADR 0005.)* Verify §7922.535 and the status of AB 1821 on leginfo, and record the findings in an ADR. Then build `DeadlineRule` and `Holiday`, a pure `DeadlineCalculator`, and table-driven tests (weekends, holidays, year boundaries, rule changeover dates, extensions). Add the extension endpoint and a "days remaining" badge in the UI.
*Demo:* create requests on tricky dates and see the computed deadlines and extension.

### Phase B: Document pipeline and rules baseline
**S4 – Upload and extraction.** Upload validation; `IDocumentStore` (filesystem in development, Blob in production); job queue worker; PdfPig extraction into the canonical text and word/letter model; persistence; an accessible text view in the UI; pdf.js page rendering.
*Demo:* upload a PDF and see its pages and extracted text; a scanned PDF is rejected with a clear message.

**S5 – Synthetic dataset.** `tools/Redactor.SyntheticData` with about 10 templates: incident report, code-enforcement complaint, email thread, HR memo, permit application, 311 complaint, meeting minutes, medical-accommodation letter, invoice and multi-page case file.
- Fixed random seed; the same seed gives byte-identical files. Labels go in `labels.jsonl` (document, category, sensitive, text, occurrence, offsets and segments in the canonical text, pages, hard-case tags), with a `manifest.json` holding per-file hashes and a dataset hash. See the [labeling guide](labeling-guide.md) and [ADR 0007](adr/0007-synthetic-dataset-and-gold-labels.md).
- Hard cases are included on purpose:
  - line-wrapped and page-spanning addresses
  - hyphenated names, and names that are also common words
  - look-alike numbers, such as case numbers shaped like SSNs
  - city department phone numbers, and public officials acting in an official capacity (labeled not sensitive under the dataset's labeling guide, which is not a legal ruling)
- A **70 development / 30 held-out test** split.
- A validation step asserts that every label is found in the extracted text.

*Demo:* `dotnet run --project tools/Redactor.SyntheticData -- --count 100 --seed 42`, then open a sample document next to its labels.

**S6 – Rule detection and evaluation harness v0.**
- Detectors: SSN (with area/group/serial validity), NANP phone, email, credit card (Luhn), California driver's license, date of birth (keyword context), bank account and routing numbers (ABA checksum), and a few more.
- The `SpanLocator`, `RegionBuilder` and merge/dedupe steps.
- `tools/Redactor.Eval`: item-level recall, precision and F2 per category and per hard-case tag, character-level leak rate, false positives on the labeled look-alikes (`sensitive: false`), and a list of missed items. Reports are written as Markdown and JSON, with the git SHA, configuration and dataset hash.

*Demo:* an uploaded document shows rule suggestions; `docs/eval/rules-only-dev.md` records the **rules-only baseline**.

### Phase C: Human review, approval and export (complete rules-only product)
**S7 – Review screen.**
- pdf.js canvas with an overlay that marks highlights by category with a pattern and a label, never color alone.
- A suggestion listbox with roving tabindex, and Accept, Reject and Accept-all-occurrences actions.
- Two-way sync between the list, the page and the text view.
- Live-region announcements ("Accepted. 12 of 40 pending"), optimistic concurrency with 409 handling, and a progress indicator.

*Demo:* review a whole document using only the keyboard.

**S8 – Manual redactions and accessibility hardening.**
- Add a manual redaction by selecting text in the text view (works with the keyboard) or by drawing a box on the page (mouse, with a keyboard equivalent).
- Single-key shortcuts can be turned off or remapped (WCAG 2.1.4).
- Focus management, zoom to 200% and reflow at 320 px, contrast checks.
- Playwright and axe tests in CI.
- `docs/accessibility.md` with the manual NVDA and keyboard test script and its results.

*Demo:* add a manual redaction with the keyboard; axe reports zero violations.

**S9 – Approval workflow and true-redaction export.**
- Submit, approve and return state machine.
- The iText pdfSweep `IPdfRedactor`.
- A sanitizer that rebuilds the document with only page content and resources. It drops the Info dictionary and XMP metadata, annotations, form fields, outlines, embedded files, JavaScript, optional-content layers, structure-tree ActualText and Alt text, page-piece dictionaries and thumbnails, then saves a full rewrite with no incremental updates.
- **Automatic post-export verification** (see §6) blocks the download if any check fails.
- Audit events and a retention purge job.

*Demo:* Staff reviews, Supervisor approves, the export downloads; selecting or copying text under the black box yields nothing, and the verification report is shown.

### Phase D: AI layer and evaluation
**S10 – LLM detector.**
- `IContextualDetector` on `IChatClient`, with a versioned prompt and a JSON schema.
- Chunker, validation, repair retry, resilience pipeline, cache, token accounting and the daily budget guard.
- Fake provider (fixture-driven, for tests) and Ollama provider (free local runs).
- Fuzzy locating, unlocatable reporting, and the AI-incomplete banner.

*Demo:* with Ollama or the Fake provider, a document shows rule and AI suggestions with reasons and confidence.

**S11 – Azure setup and AI evaluation.**
- Create an Azure subscription (Azure for Students if eligible, otherwise pay-as-you-go with a budget alert).
- Bicep creates the resource group and Azure OpenAI with a mini-model deployment, using Entra authentication with local keys disabled.
- Run the evaluation on the development set, rules-only against rules plus AI, 3 runs each, reported as mean and range.
- Do error analysis, and log each change and its effect in `docs/eval/eval-log.md`.
- **Run the held-out test set once, at the end.** The reported results come from that run.

*Demo:* `docs/eval/comparison.md` with per-category tables and a chart.

### Phase E: Ship v1
**S12 – Deploy.**
- Bicep for App Service (F1, or B1 if F1 limits get in the way), the Azure SQL Database free offer, Storage (Blob, LRS, with a lifecycle rule deleting files after 7 days) and Application Insights (no request body capture).
- Managed identity to SQL, Blob and OpenAI. `deploy.yml` signs in with GitHub OIDC, and EF migrations run as a bundle in the pipeline.
- Demo banner ("Synthetic data only. Not legal advice.") and upload caps.

*Demo:* a live URL; log in with the demo accounts listed in the README.

**S13 – Documentation and polish.** `design.md` (with a pipeline diagram), `db-diagram.md`, `api.md` (a summary plus a link to OpenAPI), a one-page `user-guide.md`, `privacy.md`, and a README with screenshots, a GIF and the metrics table. Fill gaps in test coverage. **v1 complete.**

### Phase F: v2 retrieval-grounded explanations (optional)
**S14 – Corpus and retrieval.**
- Confirm `VECTOR` support on the chosen SQL tier and record it in an ADR.
- Ingest Gov. Code §§7920.000–7931.000 from leginfo, storing the URL and retrieval date, plus optional public sources such as the City AI policy.
- Section-aware chunking: keep the section number and heading, and split long sections into subdivisions.
- Embeddings with a current small embedding model, stored in SQL `VECTOR` columns.
- Hybrid retrieval: vector search plus SQL full-text, merged with reciprocal rank fusion.
- A retrieval evaluation set of about 40 questions with expected sections, measuring recall@5 and MRR for vector-only against hybrid.

*Demo:* a debugging search page and a retrieval report.

**S15 – Grounded explanations.**
- Map each item's category and context to a query, retrieve the top passages, and prompt the model to cite section numbers and quote verbatim.
- **Quote verification in code:** every quote must appear in a retrieved chunk, or the explanation is discarded.
- **Abstention:** below a similarity threshold, or without a verified quote, the panel says "No relevant CPRA passage was found."
- A side panel labeled **"Suggestion, not legal advice"**, with links to the source sections.
- An audit event for each explanation.
- Tests for faithfulness (quotes present) and for abstention on off-topic items.

*Demo:* select a flagged medical mention and see the cited CPRA passage beside it.

**S16 – v2 polish.** Tune the threshold and chunking against the retrieval evaluation; update the docs and README; record the final metrics.

---

## 6. Test strategy

- **Domain:** deadline calculator (table-driven), workflow state machine (illegal transitions rejected, approval reset on edit), audit hash chain.
- **Detection:**
  - Positive and negative cases for each detector: valid and invalid SSN ranges, Luhn failures, look-alike case numbers.
  - `SpanLocator`: duplicates, hyphenation, line and page spans (a page-spanning value is interrupted by the running footer and header, ADR 0007), words broken inside narrow table cells, fuzzy matches, unlocatable spans.
  - `RegionBuilder` geometry against known fixtures.
  - LLM response handling with the Fake provider: malformed JSON, schema violations, hallucinated text that is not in the chunk, timeouts, 429 with `Retry-After`, and a partial chunk failure that sets the AI-incomplete flag.
- **API integration** (WebApplicationFactory plus Testcontainers SQL Server):
  - Role authorization matrix: Staff cannot approve or export.
  - Antiforgery and 409 concurrency handling.
  - Export is blocked without approval or while suggestions are pending.
  - An audit row is written for every mutating endpoint, asserted by a reflection-driven test.
- **Frontend:** Vitest component tests (listbox keyboard behavior, live-region text); Playwright end-to-end tests of the full flow; an axe scan of every page in CI; a documented manual NVDA pass.
- **Redaction leak test** (`Redactor.Pdf.Tests`). It runs on fixtures and on all 100 synthetic documents with every gold item accepted. After export:
  1. Extract the text with **PdfPig and iText separately**, and assert that no redacted string appears (normalized, ignoring whitespace).
  2. **Raw-byte scan:** decompress every stream and search the bytes for each secret in raw, PDF-hex, UTF-16BE and per-glyph CID forms (using the font's ToUnicode map).
  3. Assert that the Info dictionary, XMP, annotations, AcroForm, outlines, embedded files, JavaScript, structure-tree ActualText/Alt and optional-content layers contain no secrets, or are absent.
  4. Assert that the file has a single revision, with no incremental-update remnants.
  5. **No over-redaction:** text outside the regions is still extractable, and the change in word count equals the number of redacted words.
  6. Visual check: render each page and assert that the redaction rectangles are dark.
  - Edge fixtures: a redacted word that shares one `TJ` array with kept words, a span across two lines and across two pages, rotated pages, an image under a redaction box, and a subset font.
  - The same checks run **in production** at export time and gate the download.
- **Evaluation harness** (`tools/Redactor.Eval`):
  - It runs the real `Redactor.Detection` pipeline in-process, not over HTTP.
  - A gold item counts as detected if the suggestion regions cover at least 90% of its characters (the characters in its `segments`).
  - Reports: item recall (the primary metric), precision, F2, per-category tables, character-level leak rate, unlocatable count, tokens and cost, and lists of missed items.
  - Modes: `--rules-only`, `--rules+llm`, `--runs 3`, `--split dev|test`. Output goes to `docs/eval/` with run metadata.
  - `eval.yml` runs rules-only on every pull request (cheap; it fails if recall regresses) and the LLM mode by manual dispatch.

---

## 7. Privacy, secrets and Azure settings

- **Synthetic data only.** Upload caps (10 MB, 30 pages), a demo banner, a demo login gate, and automatic purging of documents, exports, the LLM cache and blobs after 7 days (`PurgeAfter`, plus a Blob lifecycle rule).
- **Logs:** never log document text, prompts or completions. Log IDs, hashes, token counts and latency. Turn off Application Insights request-body capture, and scrub exception messages that could contain document text.
- **Azure OpenAI:**
  - Prompts are not used for training.
  - **Abuse monitoring is on by default and can retain prompts and outputs for a period.** Turning it off ("modified abuse monitoring") requires Microsoft approval that is generally not available to individuals. That is acceptable here because all data is synthetic, and `privacy.md` documents it as a consideration for a real agency.
  - Stored-data features (stored completions, Assistants/threads, file uploads, Batch) are not used.
  - The resource is deployed in a US region, with Entra or managed-identity authentication and `disableLocalAuth=true`.
- **Secrets:**
  - Development uses `dotnet user-secrets`.
  - Production uses managed identity everywhere: no connection-string passwords and no API keys.
  - CI signs in to Azure with GitHub OIDC, so neither the repository nor Actions store Azure secrets.
  - gitleaks runs in CI (and optionally as a pre-commit hook), and local override files (`appsettings.*.local.json`) are gitignored.

**Prerequisites:**
- **Locally:** .NET 10 SDK, Node 24 LTS and the Angular CLI, Docker Desktop (for Testcontainers and SQL Server 2025 Developer), and optionally Ollama for a free local model.
- **In the cloud, from S11:** an Azure subscription, Azure OpenAI access in that subscription, and an Entra app registration with federated credentials for GitHub.
- **Expected cost:** about $0 to $5 in total for evaluation runs on a mini model, plus pennies for Blob storage. SQL and App Service fit in free tiers.

---

## 8. Risks

| Risk | Mitigation |
|---|---|
| pdfSweep or the sanitizer misses a hiding place (fonts, XObjects, structure tree) | Multi-extractor and raw-byte leak tests across the whole corpus; export gated on verification |
| AGPL licensing misunderstood | ADR 0002 explains it; the repository is AGPL; the redactor sits behind an interface so a commercial library can be swapped in |
| PdfPig reading order wrong on multi-column or table layouts, so offsets are wrong | Templates include tables; label-alignment validation in S5 catches it early; fall back to PdfPig's alternative word extractors or page segmenters |
| LLM span-mapping failures (paraphrased spans, duplicates) | `context_before`, fuzzy matching, and the unlocatable metric tracked in the evaluation |
| LLM nondeterminism makes metrics noisy | Temperature 0, 3 runs, report the range, and keep the held-out test set untouched until the end |
| Prompts overfit to the synthetic templates | Held-out split; test-set templates use different phrasing |
| Azure signup or OpenAI access delays (student subscriptions sometimes restrict services) | Ollama and Fake providers keep everything through S10 free and unblocked; Azure is first needed in S11 |
| F1 App Service limits (CPU minutes, cold start) | Small documents; B1 during demo periods if needed (about $13 a month, and it can be stopped) |
| CPRA rule change (AB 1821) | Effective-dated rules; verified in S3 |
| Accessibility of a canvas-based viewer | The text view is the accessible primary path; the canvas is decorative, with an overlay that mirrors it |
| Scope creep (OCR, Entra, multi-tenancy) | Non-goals list; v2 starts only after S13 |
| A milestone grows too large | Scope each milestone narrowly; the larger ones (S7, S9, S10) can split into a and b parts |

---

## 9. Release checklist (README and presentation)
- [ ] Headline metric from the **held-out test set**: recall for rules plus AI against rules alone across N synthetic documents, with precision and a per-category table
- [ ] Screenshots: request list with deadlines, review screen, visible keyboard focus, verification report, audit log; a 30-second GIF of a keyboard-only review
- [ ] "Try to extract the redacted text" demo: before-and-after `pdftotext` output
- [ ] Architecture diagram and ER diagram (Mermaid renders on GitHub)
- [ ] Accessibility section: WCAG 2.1 AA target, axe-in-CI badge, manual NVDA results, keyboard shortcut table
- [ ] Privacy and responsible-AI section: human in the loop, no legal advice, synthetic data, Azure retention notes, alignment with the City AI policy
- [ ] Evaluation-log excerpt in the form "missed X → changed Y → recall +Z points"
- [ ] CI badges (build, tests, evaluation regression) and a live demo link with demo credentials
- [ ] ADR index
- [ ] License note (AGPL and why) and a "Not legal advice" disclaimer

---

## End-to-end verification (after S13)
1. `dotnet test` passes, including the leak tests over the whole synthetic corpus; `npm run test:ci` and the Playwright plus axe suite pass in CI.
2. `dotnet run --project tools/Redactor.Eval -- --split test --mode both --runs 3` reproduces the numbers in `docs/eval/comparison.md`.
3. On the live site:
   - Staff uploads a synthetic PDF, reviews it with the keyboard only, adds a manual redaction and submits.
   - Supervisor approves and exports.
   - Opening the export in a PDF viewer and copying the text shows no redacted values, and `pdftotext` and `strings` find nothing in the file.
   - The audit log shows every step, and `/audit/verify-chain` passes.
4. A request's deadline matches a hand-computed date under the verified statutory rule.
