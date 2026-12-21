# Roadmap

Milestones from the [design and implementation plan](design-plan.md). v1 is complete when S13 is done; v2 (RAG citations) is optional and starts only after that.
Each milestone ends with a working demo.

| # | Milestone | Status |
|---|---|---|
| S1 | Scaffold: solution, Angular shell, CI, ADRs | ✅ Done |
| S2 | Data model, auth and roles, audit log, request CRUD | ⏭ Next |
| S3 | CPRA deadline engine (verify statute first) | |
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

## S2 – next
- Branch `s02-auth-audit`.
- EF Core (SQL Server provider 10.0.x) with the core tables: RecordsRequest, AuditEvent and Identity.
- ASP.NET Core Identity with cookie auth and antiforgery (`XSRF-TOKEN` cookie / `X-XSRF-TOKEN` header, already configured in the Angular HttpClient); roles Staff and Supervisor; seeded demo users (dev only, passwords from user-secrets).
- `IAuditLog`: append-only, SHA-256 hash chain, plus a SQL trigger and a permission script; `GET /audit`, `GET /audit/verify-chain`.
- Request CRUD API and UI; login page.
- Integration tests: Testcontainers SQL Server (CI only until Docker is installed locally).

## Open issues
- Docker Desktop is not installed locally, so container-based integration tests run only in CI. Installing it enables them locally and is needed for SQL Server 2025 (vector support) in v2.
- The GitHub remote is not created yet. When ready: `gh repo create cpra-redactor --public --source . --push`.
- The CPRA deadline rule may have changed to business days (AB 1821, reported Nov 2026). Verify it in S3.
- Optional: install gitleaks locally and add it as a pre-commit hook.
