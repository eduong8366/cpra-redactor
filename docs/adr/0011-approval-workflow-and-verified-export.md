# ADR 0011: Approval workflow and verified true-redaction export

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
S9 finishes the rules-only product. A reviewer hands a finished review to a supervisor, and the supervisor approves it or sends it back. An approved document is exported as a PDF in which the accepted items are removed from the file, not just covered. A covered value that can still be selected, copied or found in the bytes is the failure this project exists to prevent. So the export is checked automatically, and the download is blocked unless every check passes. ADR 0002 chose iText pdfSweep behind `IPdfRedactor`. Suggestions hold offsets and page regions, never text (ADR 0008), and the audit log never holds document text.

## Decisions

### Workflow
- `ReadyForReview`/`InReview`/`Returned` → **Submitted** (`POST /documents/{id}/submit`, any signed-in user) only when no suggestion is pending. A supervisor approves a finished review, never a partial one.
- Submitted → **Approved** (`POST /documents/{id}/approve`, Supervisor, optional comment). By default the approver must not be the person who submitted (`Workflow:RequireSeparateApprover`, on). The workflow endpoint says why ("You submitted this review…"), so the screen can offer Return but not Approve.
- Submitted, Approved or Exported → **Returned** (`POST /documents/{id}/return`, Supervisor, comment required). Review opens again. Returning withdraws the approval, and with it the download of any export. This is how "any change after approval resets it" works: suggestions can only change while review is open, and review is open only after a return.
- Approved or Exported → **Exported** when an export passes verification. A document can be exported again, for example after a failed check.
- Every step is an `Approval` row (decision, comment, who, when), which forms the history, plus an audit event (`document.submit`, `document.approve`, `document.return`). The **comment is kept only in `Approvals`**, because a supervisor may quote the document ("Pat Jones on line 3…"). The audit event records that a comment exists and its length.
- The document row's version guards each step. The export re-checks that nothing is pending, because a decision racing with a submit could otherwise leave one.

### Export: redact, sanitize, verify, then store
`POST /documents/{id}/exports` (Supervisor) runs these steps synchronously. A 30-page document takes well under a second.
1. **Boxes**: every region of every accepted suggestion. That includes manual boxes, whose region is the drawn rectangle, so images and line art under them are cleared too.
2. **Positions pinned.** Before pdfSweep runs, every text-showing operation gets an absolute text matrix (`TextPositionNormalizer`). Many writers draw a line as several `Tj` operations that each start where the previous one ended. pdfSweep drops the advance of a `Tj` it removes whole, so the following text slid left under the black box. The verifier caught this on PdfPig-made test files. iText's own parser computes the matrices, from its text-render events, and relative moves (`Td`, `TD`, `T*`) become redundant.
3. **pdfSweep** removes the glyphs whose boxes touch a region, cuts paths and clears image pixels, then draws a black box. pdfSweep rounds regions down to a half-point grid, so each edge is first rounded to the nearest grid line. That way the drawn box covers the region without reaching the next character.
4. **Sanitizer** (`PdfSanitizer`): a new file is built from each page's MediaBox, CropBox, rotation, resources and content only. Removed: the Info dictionary (iText's Producer remains), XMP, annotations, form fields, outlines, named destinations, embedded files, JavaScript and other actions, optional-content layers, the structure tree with its ActualText and Alt, page-piece dictionaries, thumbnails and threads. Marked-content operators are removed from every content stream, because their property lists can carry ActualText. The file is written in full, with full compression and one revision.
5. **Verification** (`ExportVerifier`). Each check reads the result independently of how it was made:

| Id | Check |
|---|---|
| `pages.count` | Every page is in the export |
| `text.pdfpig`, `text.itext` | No redacted value in the text either extractor gets (whitespace removed, case ignored) |
| `glyphs.under-boxes` | No character's centre lies inside a box |
| `raw.bytes` | No redacted value or word (4+ characters) in the decoded streams, strings and names: as Latin-1, UTF-16BE, PDF hex and each font's own codes. Content streams contribute their string operands, with each TJ array's pieces joined, so kerned words are found and drawing coordinates are not |
| `structure.hidden` | Only allowed keys in the Info dictionary, catalog and pages; no ActualText, Alt, scripts, annotations, forms, attachments or metadata anywhere |
| `file.single-revision` | One `%%EOF`, no previous cross-reference section |
| `boxes.drawn` | A dark filled rectangle covers each box |
| `text.kept` | Every character at least a point away from all boxes is still there (no over-redaction) |

- **Counting, not presence.** A value may legitimately stay. The reviewer may have rejected another occurrence of the same name, or a redacted number may also sit inside a longer kept text. Each check compares the count in the export with the count in the original (same extractor or byte form), less the occurrences that were redacted. Redacted ranges are blanked before counting, so the text around them never joins into a false match.
- The report holds counts, page numbers and **suggestion ids, never values**. A test runs the verifier on an unredacted file and checks that no report text quotes it.
- **Stored only if passed.** A passing export is saved under a generated key (`exports/<guid>.pdf`) with its SHA-256, and the document becomes Exported. A failing one keeps its report and no file. An engine refusal (an image on a host without image support, a broken file) is recorded as a failed export with an `engine` check. Audited as `export.create`, with the failed check ids and suggestion ids.
- `GET /exports/{id}` returns the report. `GET /exports/{id}/file` returns the file only when it passed, is the document's latest passing export, and the document is still Exported. Each download is audited (`export.download`), because a download is a release. The file is sent as an attachment with `no-store` and `nosniff`.

### Rotated pages
PdfPig reports a rotated page's letters in display space. ADR 0006 says boxes are in user space before rotation, and pdf.js and iText both use that space. The extractor now turns letter boxes and page sizes back (`PdfPigGeometry`), so the ADR holds for rotated pages too. The synthetic dataset has none, so its offsets and boxes did not change. The verifier reads PdfPig output the same way. Tests redact pages rotated by 90, 180 and 270 degrees.

### Retention
The hourly purge also deletes exports and their files. Approvals and exports cascade with the document, and their files are deleted after the rows. The Blob lifecycle rule remains the backstop.

## Consequences
- **pdfSweep for .NET ships for .NET Framework only** (`itext.pdfsweep` 5.0.8, net461). It runs on .NET 10, and the whole PDF test suite exercises it, but the package reference has to suppress NU1701. Image clearing uses System.Drawing, which .NET supports on Windows only. Elsewhere, a box over an image fails the export with a clear message, and nothing leaks. Text and vector redaction work everywhere. CI (Ubuntu) runs the refusal test, and Windows runs the image test. S12 must either host on Windows App Service or accept that limit. An agency would buy the commercial pdfSweep or plug in another `IPdfRedactor` anyway (ADR 0002).
- iText asks .NET for an encoding named `StandardEncoding` when a font uses the PDF standard encoding, as PdfPig's Helvetica does. A small encoding provider maps it to Latin-1, which matches for printable ASCII.
- The verifier found two real defects while it was being built: the pdfSweep advance bug, and the missing redactions on rotated pages. That is the argument for checks that do not trust the redactor.
- `Redactor.Pdf.Tests` runs the leak test on all 100 synthetic documents, with every sensitive gold item redacted. Every production check must pass, and every word away from a redaction (the 568 look-alikes included) must still be extractable. Edge fixtures cover a value sharing a TJ array with kept words, metadata, annotations, form fields, outlines, attachments, JavaScript, ActualText, Alt, layers, page-piece data, an incremental update made after export, rotated pages, a box over no text and an image under a box.
- Visual rendering is not checked. Instead, `boxes.drawn` checks the drawing operations, and pixel clearing is left to pdfSweep. A rendering check (PDFium) could be added if a host needs it.
