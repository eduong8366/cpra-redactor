# ADR 0007: Synthetic dataset and gold labels

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
The project's central measurement compares rules-only detection with rules plus a language model, so it needs documents with known answers. Real records cannot be used. The answers must be offsets into the same canonical text the application produces (ADR 0006), or the evaluation would measure an alignment step instead of detection. The dataset also has to be reproducible, so a result can be tied to the exact files it came from.

## Decisions

### Generation
- `tools/Redactor.SyntheticData` has ten templates: incident report, code-enforcement complaint, email thread, HR memo, permit application, 311 service request, meeting minutes, medical-accommodation letter, invoice and a multi-page case file. They include tables, a two-column form, multi-line addresses and a page-spanning address.
- Layout with **QuestPDF** (Community license; used only by this tool, never by the deployed application). Fake values from **Bogus** names plus curated lists, so the data includes hyphenated names, apostrophes, names that are everyday words, and California-style addresses in a fictional city.
- Every value is fictional by construction: phone numbers in the 555-0100–0199 range, email addresses on reserved `example` domains, place names that do not exist. Card numbers pass the Luhn check and routing numbers the ABA checksum, so the S6 validators can find them. Account numbers are 10–12 digits, never 9, so they cannot be confused with routing numbers. Every page carries a "synthetic test document" footer.
- Reproducible: each document gets its own seed from the dataset seed and its index. Only the bundled Lato font is used (system fonts are off), document dates come from the seed, and the PDF metadata dates are fixed. The same seed gives byte-identical PDFs and labels.
- Split 70/30 into `dev` and `test`, stratified by template so both splits contain every template. The test split is for the final evaluation only (S11).

### Labels
- A template labels each value as it writes it, so the labels cannot drift from the layout.
- After rendering, the document is read back with the application's `PdfPigExtractor`, and each value is **located in that canonical text**. A space in a value may match a word or line separator; inside a word, a line break may follow a hyphen or fall anywhere (a value too long for its table cell). Matches are case-sensitive, on word boundaries, and longer values claim text first.
- A value that **continues on the next page** is interrupted by the running footer and the next page's header. Its label has several `segments` that leave that text out. A page gap may hold at most four whole lines on each side of the page break.
- Every value must be found exactly as many times as it was written. A value that is **not found** fails generation and is never retried: that is the extraction problem the dataset exists to reveal. A value that is found **too many times** (it collided with other text, such as a surname inside a street name) causes that one document to be drawn again with the next seed, at most five times.
- Format and labeling rules: [labeling guide](../labeling-guide.md).

### Checks
- `verify` re-extracts every committed PDF and checks the hashes, that each label's segments still hold its text, and that locating the labels again gives the same offsets.
- Tests run that check in CI and also regenerate the dataset with the committed seed and compare the dataset hash, so a PdfPig upgrade or a template change without regenerating fails the build.

## Findings from the first run
- **Reading order held** on QuestPDF tables (row by row, one cell per line), on the two-column form and on multi-line address blocks. All 1,551 labels were found with the S4 extractor unchanged, so no other page segmenter is needed for now.
- **Page furniture splits page-spanning values.** In the canonical text, the footer, the page separator and the next header sit between the two halves of the address. The S6 `SpanLocator` and `RegionBuilder` must treat a value as a set of ranges, and the LLM prompt (S10) should not expect such a value to be contiguous.
- **Narrow table cells break words.** QuestPDF breaks an email address that does not fit its cell mid-word, as many real documents do. A rule detector that expects a whole token will miss it. These labels are tagged `word-break`, so the evaluation reports them separately.

## Consequences
- The evaluation (S6) reads `labels.jsonl` and measures character coverage over `segments`.
- Changing a template changes the dataset. Regenerate, commit the new files and record the new dataset hash in any evaluation that uses them.
- All documents come from one layout engine, so they are tidier than PDFs produced by Word, scanners with OCR or report writers. Results on this dataset say how detection works on clean, known layouts; they are not evidence about reading order in multi-column, flowing text.
- The dataset is about 4.6 MB and is committed (`*.pdf` is binary in `.gitattributes`). Regenerating rewrites every PDF, so it should happen only when a template or the extractor changes.
