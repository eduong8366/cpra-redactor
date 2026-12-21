# Roadmap

Milestones from the [design and implementation plan](design-plan.md). v1 is complete when S13 is done; v2 (RAG citations) is optional and starts only after that.
Each milestone ends with a working demo.

| # | Milestone | Status |
|---|---|---|
| S1 | Scaffold: solution, Angular shell, CI, ADRs | ✅ Done |
| S2 | Data model, auth and roles, audit log, request CRUD | ✅ Done |
| S3 | CPRA deadline engine (verify statute first) | ⏭ Next |
| S4 | Upload and text extraction with coordinates | |
| S5 | Synthetic dataset generator and labels | |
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

## S3 – next
- Branch `s03-deadlines`.
- Verify Gov. Code §7922.535 and AB 1821 on leginfo; record the findings in an ADR before seeding any rule.
- `DeadlineRule` and `Holiday` tables, pure `DeadlineCalculator` with table-driven tests, due dates stored on `RecordsRequest` (add `DeadlineRuleId`, `DeterminationDueDate`, `ExtendedDueDate`, `ExtensionReason`).
- `POST /requests/{id}/extension`, `GET /requests/{id}/deadline-preview`, a "due soon" filter on the list, and a days-remaining badge in the UI (text, not color alone).

## Open issues
- Docker Desktop is not installed locally. Integration tests use LocalDB here and Testcontainers in CI, so the first CI run of S2 is the first time they run against the container image (`mssql/server:2022-latest`). Docker is also needed for SQL Server 2025 (vector support) in v2.
- The repo is on GitHub at github.com/eduong8366/cpra-redactor (public). S1's only CI run failed in the Secret scan job, not because of a finding: gitleaks-action asked for the range `d9ec7f7^..7264ce4`, and the root commit has no parent. Merge `s02-auth-audit` to `main` once CI passes.
- The CPRA deadline rule may have changed to business days (AB 1821, reported Nov 2026). Verify it in S3.
- `EnableRetryOnFailure` is off: the explicit transactions in the audit log and request service must first be wrapped in an execution strategy. Needed for Azure SQL (S12).
- The hash chain cannot by itself detect removal of the newest rows (there is no later row to break). The trigger and permissions block it for the app; to detect it after the fact, periodically record the head hash outside the database (for example in the deployment logs or Blob storage). Consider in S9 or S12.
- S12: add forwarded-headers handling for App Service so HTTPS detection and per-address rate limiting see the client, not the proxy.
- CI warns that actions/checkout@v4, setup-dotnet@v4, setup-node@v4, upload-artifact@v4 and gitleaks-action@v2 target Node 20 (the runner forces them onto Node 24). Bump them when newer majors exist.
- The UI has been checked with unit tests and HTTP smoke tests, not yet in a browser with a screen reader; the axe and Playwright pass is planned for S8.
- Optional: install gitleaks locally and add it as a pre-commit hook.
