# ADR 0001: Technology stack

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
The application targets the environments of California public agencies (City of Sacramento, County of Sacramento, State of California). Their application-developer postings most often name C#, .NET/ASP.NET, SQL Server and JavaScript, with Azure as the most common cloud. State postings also emphasize accessibility (WCAG), documentation, audit trails and workflows.

## Decision
| Layer | Choice |
|---|---|
| Backend | C# on ASP.NET Core (.NET 10 LTS) |
| Data | SQL Server through Entity Framework Core 10 |
| Frontend | Angular 22 (standalone components, signals), SCSS |
| AI | Azure OpenAI behind a provider-neutral interface (see ADR 0003) |
| Hosting and CI/CD | Azure App Service, Azure SQL Database, Azure Blob Storage; GitHub Actions; Bicep |
| Tests | xUnit with Shouldly; Testcontainers for SQL Server; Vitest; Playwright with axe-core |

- **.NET 10, not 11.** .NET 10 is the long-term-support release (supported to November 2028). Agencies standardize on LTS releases, and .NET 11 is a short-term release.
- **Shouldly instead of FluentAssertions.** FluentAssertions v8 and later require a paid license for commercial use, and an assertion library is not worth a licensing question.

## Consequences
- The stack matches the skills the target employers ask for.
- One language (C#) covers the API, the detection pipeline, the synthetic-data generator and the evaluation harness, so the evaluation exercises the same code that runs in production.
