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
Prerequisites: .NET 10 SDK, Node 24 LTS.

```bash
# Build the Angular app into the API's wwwroot
cd src/Redactor.Web
npm ci
npm run build

# Run the API (it also serves the UI)
cd ../..
dotnet run --project src/Redactor.Api --launch-profile http
# open http://localhost:5288
```

For front-end development with live reload, run the API as above and start `npm start` in `src/Redactor.Web`, then open http://localhost:4200 (API calls are proxied).

## Tests
```bash
dotnet test                      # backend
cd src/Redactor.Web
npm run lint && npm run test:ci  # frontend
```

## License
[AGPL-3.0](LICENSE). The redaction engine (iText pdfSweep) is AGPL-licensed; see [ADR 0002](docs/adr/0002-pdf-libraries-and-licensing.md).
