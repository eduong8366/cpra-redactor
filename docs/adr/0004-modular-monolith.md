# ADR 0004: Modular monolith with the SPA served by the API

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
The system has a small number of users per agency, one database and a few long-running jobs (text extraction, detection, export). It should be cheap to host, ideally on free tiers, and easy for a reviewer to run locally.

## Decision
- **One deployable ASP.NET Core application.** Code is separated into projects with one-way dependencies:
  `Domain` ← `Application` ← `Infrastructure` ← `Api`, with `Detection` as a pure library that `Application` and the evaluation tool both use.
- **The Angular build is served by the API** from `wwwroot`, with a fallback to `index.html` for client-side routes. Unknown `/api/*` routes return 404 ProblemDetails, not the SPA shell.
- **Same-origin cookie authentication** with antiforgery tokens, so there is no CORS configuration and no tokens in browser storage.
- **Background work uses a database-backed job queue** drained by a hosted `BackgroundService`, with no separate message broker.

## Consequences
- One App Service, one database and one storage account; it fits Azure free or low tiers.
- `Detection` has no I/O dependencies, so it can be unit-tested and reused directly by the evaluation harness.
- If load ever required it, the job worker could move to its own process: the queue is already in the database.
