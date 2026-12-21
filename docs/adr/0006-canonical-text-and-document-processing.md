# ADR 0006: Canonical text, document storage and the processing queue

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
Every later step works on offsets into a document's text: rule detectors return them, the language model's answers are mapped back to them, and redaction regions are built from them. The text format, how it is stored, and when a file is refused all have to be settled before detection starts (S6). Extraction also takes long enough that it should not run inside the upload request, and the same queue will carry detection later.

## Decisions

### Canonical text
- Words in PdfPig reading order (nearest-neighbour words, Docstrum blocks and lines, unsupervised reading order over the blocks), separated by `' '`; lines end with `'\n'`; pages are separated by `'\f'`. No separator after the last line of a page or after the last page.
- Whitespace and control characters inside letters are dropped, so the separators are unambiguous: every character that is not a separator belongs to exactly one word and one letter.
- Offsets are UTF-16 code units, `[CharStart, CharEnd)`. A ligature such as "ﬁ" is one letter covering two characters. No Unicode normalization happens here; `SpanLocator` (S6) normalizes both sides when it searches.
- The builder lives in `Redactor.Detection` (pure), so the evaluation harness produces exactly the offsets the application stores.
- Boxes are PDF user space (points, origin bottom left, before page rotation), the space iText also uses. A letter box is the axis-aligned bounds of PdfPig's glyph box.

### Storage
- **The text is stored once**, in `DocumentTexts`. `DocumentWords` holds positions only (no `Text` column, unlike the original plan), so the sensitive text exists in one place and is deleted with one row.
- **Letter boxes are one compressed blob per page** (`DocumentPages.LetterBoxes`: a version byte, then Brotli-compressed records of offset, length and four 32-bit floats). Letters are read only to build regions, never queried individually, and a page can have thousands. This replaces the separate `DocumentPageGlyphs` table in the plan.
- Original files go to `IDocumentStore` under generated keys (`documents/{guid}.pdf`), never the uploaded name. The filesystem store (development) rejects any key that could leave its root; the Blob store (production, managed identity) refuses to overwrite.

### Upload validation
Checked in the request, before anything is stored, in this order: empty; over the size cap (10 MB); no `%PDF-` signature in the first 1024 bytes; unreadable; encrypted (any security handler, even with an empty password); over the page cap (30); **no text on any page**; **any page with images but no text**. The last two catch scanned documents. A scanned page inside a text PDF is refused too, because its content could not be found or redacted. A page with neither text nor images (a blank separator page) is accepted.

### Processing queue
- A `ProcessingJobs` table, not an external queue: no extra Azure resource, and the job is inserted in the same transaction as the document and its audit event.
- A worker claims the oldest due job in one statement (`UPDATE TOP (1) … WITH (ROWLOCK, READPAST, UPDLOCK) … OUTPUT`), setting it Running with a lease. Several instances can drain the queue without claiming the same job; a job whose worker died is claimed again when its lease runs out.
- An in-process signal wakes the worker immediately after an upload; polling (5 s) covers other instances.
- Unreadable or missing files fail at once. Other failures retry after 10 s, 40 s and 90 s, then the document is marked Failed with a reason the user can act on, and can be reprocessed.
- The same worker purges documents past `PurgeAfterUtc` (upload + 7 days) every hour: rows, file, and a `document.purge` audit event with the System role.
- Logs and `LastError` carry ids, counts and exception type names only. Exception messages are never logged, because parser messages could quote document content.

## Consequences
- Detectors and the LLM pipeline (S6, S10) can rely on simple, documented separators and on every non-separator character mapping to a letter box.
- Reading order is PdfPig's. The synthetic dataset (S5, [ADR 0007](0007-synthetic-dataset-and-gold-labels.md)) found every label on its tables, two-column form and multi-line addresses, so no other segmenter is needed for now. Multi-column flowing text is still untested. A value that crosses a page is interrupted by the running footer and header, so it is not one contiguous range.
- Deleting a document is one `DELETE`: pages, words, text and jobs cascade. The audit log keeps that the document existed (hash, size, page count), never its name or text.
- The file name can contain personal information, so it is not written to the audit log.
- Kestrel enforces a request size limit just above the cap, so a far larger upload gets 413 before it is read. `TestServer` does not enforce that limit; the integration test accepts 400 from the multipart limit instead, and the 413 was checked against Kestrel by hand.
