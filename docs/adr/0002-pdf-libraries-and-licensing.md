# ADR 0002: PDF libraries and licensing

- **Status:** Accepted
- **Date:** 2026-12-20

## Context
Two PDF capabilities are needed:

1. **Text extraction with coordinates.** Every word, and ideally every glyph, needs a bounding box, so detected items can be highlighted in the right place and redacted precisely.
2. **True redaction.** Accepted items must be *removed* from the page content, not covered with a black rectangle. A covered item can still be selected, copied or extracted, which has caused real-world leaks. Hidden copies in metadata, annotations, form fields and earlier file revisions must also go.

## Options considered
| Library | License | Extraction with coordinates | True redaction | Notes |
|---|---|---|---|---|
| **PdfPig** | Apache-2.0 | Yes: letters, words, reading order | No | Free, active, pure .NET |
| **iText Core + pdfSweep** | AGPL-3.0 or commercial | Yes | **Yes**: removes glyphs, vector paths and image pixels under a region | Established redaction add-on |
| Aspose.PDF | Commercial | Yes | Yes | Paid; anyone cloning the repo would need a license |
| Syncfusion PDF | Commercial / Community | Yes | Yes | The community license needs a per-user key, which is awkward for a public repository |
| PDFsharp | MIT | Limited | No | Redaction would mean rewriting content streams by hand: high risk of leaving text behind |
| MuPDF.NET | AGPL-3.0 or commercial | Yes | Yes | Less mature .NET bindings |

## Decision
- **PdfPig** for extraction.
- **iText Core + pdfSweep** for redaction, behind an `IPdfRedactor` interface.
- **The repository is licensed AGPL-3.0**, which satisfies iText's open-source license terms.

## Consequences
- AGPL requires that anyone who runs a modified version as a network service publish their source. That is acceptable for an open-source portfolio project. **An agency adopting this tool would need to buy an iText commercial license or plug in another `IPdfRedactor` implementation.** The interface keeps that swap contained.
- PdfPig and iText both use PDF user-space coordinates (origin at the bottom left, in points), so regions computed from PdfPig can be passed to pdfSweep. A test checks that the two libraries agree.
- No library's output is trusted blindly. Every export is checked by an independent verification step (several extractors plus a raw-byte scan), and the download is blocked if any check fails.
