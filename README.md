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
| `staff@demo.test` | Staff | Create and edit records requests, see deadlines and preview them |
| `supervisor@demo.test` | Supervisor | Everything Staff can, plus extend a deadline, change the holiday calendar, and view the audit log and verify its hash chain |

For front-end development with live reload, run the API as above and start `npm start` in `src/Redactor.Web`, then open http://localhost:4200 (API calls are proxied).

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
