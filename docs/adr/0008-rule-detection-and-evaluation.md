# ADR 0008: Rule detection, span mapping and the evaluation harness

- **Status:** Accepted
- **Date:** 2026-12-21

## Context
S6 adds the first detector layer: deterministic rules for values with a fixed format. The suggestions they produce must point at the exact characters on the page, the same code must run in the application and in the evaluation, and the evaluation must give numbers that the AI layer (S10, S11) can be compared against. S5 found two layout problems the rules must survive: a value continued on the next page is interrupted by the running footer and header, and a narrow table cell can break an email address mid-word without a hyphen.

## Decisions

### Rules and where they run
- Eight detectors in `Redactor.Detection.Rules`, all pure: SSN (issuable area, group and serial; released when labeled as a case, report or reference number), NANP phone, email, date of birth (a real date with a birth label), California driver's license (format plus a license label), payment card (Luhn, network prefix), routing number (ABA check plus a routing label) and account number (an account-number label). Formats without a check digit need a label; a format that is common for other identifiers is never flagged on shape alone.
- A **label** is found in three places: the words just before the value in reading order, the words to its left on the same visual row (a two-column form), or the **column header** of a table. The header is the nearest line above that overlaps the value horizontally and has no digits (data cells, including the wrapped half of a date, are skipped); a line wider than half the page stops the search, since it is running text.
- Detectors run over a **body view**: the canonical text without running headers and footers (lines in the first or last four of a page whose text, digits ignored, recurs at the top or bottom of another page). Every view character maps back to the canonical text, so a match becomes one range, or several when furniture was removed in between. Ranges that are only a word or line separator apart stay one segment; a page break splits them, as in the gold labels.
- A broken email address is rejoined only when the layout shows a **cell continuation**: a one-word line, with the next line starting directly below it at the same left edge, and the first part not already a complete address (or the two parts making a common top-level domain, as with `example.co` / `m`).
- `SpanMerger` unions overlapping detections of the same category and drops a weaker detection contained in another category's. `RegionBuilder` maps segments to **letter** boxes, one rectangle per line. Every rule result carries a detector id, a confidence and a reason that never quotes the document. The rule set has a version (`rules-1`), stored on each detection run and printed in every report.
- Rules run in the extraction job, after the text is extracted and before the transaction opens; the text, a `DetectionRun`, its `Suggestions` and their `SuggestionRegions` are saved in one transaction with a `document.detect` audit event that holds counts per category only. Suggestions store offsets and segments, never text; the API serves them without text, and the client reads values from the text endpoint.

### Rules do not decide context
An office's phone number and a resident's look the same to a pattern, and so do a staff member's work email and a private one. The rules flag all of them; releasing them is a judgment for the AI layer and the reviewer. An agency allow-list of its own domain and published numbers would remove most of these false positives, but it would also make the rules-only baseline look better for reasons unrelated to detection, so it is left out of the baseline (see the open issues in the roadmap).

### `SpanLocator` for quoted values
The AI detector will return the text it saw, not offsets. `SpanLocator` normalizes both sides (whitespace runs, typographic quotes and dashes, a line break after a hyphen, page furniture removed), then looks for an exact match on word boundaries, uses the text before the value to choose between repeats, tries again ignoring case, and finally accepts the closest match within an edit distance of 10% of the value's length. A value it cannot place is reported as not found, never guessed. It is built and tested now so S10 only has to call it.

### Evaluation
- `tools/Redactor.Eval` checks every PDF and the dataset hash against the manifest, extracts with the application's `PdfPigExtractor`, runs the same `RuleEngine`, and scores with `Detection.Evaluation.Scorer`.
- **Item level**: a sensitive label is detected when a detection of its category overlaps it; a detection is a true positive when it overlaps a sensitive label of its category. Precision, recall and **F2** (recall weighs four times as much: a miss leaks, an extra suggestion costs a click) per category and per hard-case tag.
- **Character level**: the leak rate is the share of the sensitive labels' printed characters that no detection of any category covers, which is what would be released if exactly the suggestions were redacted.
- Released labels (`sensitive: false`) flagged by mistake, per category and tag; every miss and every false positive is listed.
- Reports are Markdown and JSON in `docs/eval`, with the commit (and whether the code had uncommitted changes), the rule set version, the extractor and the dataset hash. A test reruns `dev` and requires the committed summary to match, so a rule change and its effect on the numbers land in the same commit.
- The `test` split is refused unless `--allow-test` is passed. It is run once, in S11.

## Consequences
- The rules-only baseline on `dev` ([report](../eval/rules-only-dev.md)): recall 100% and character leak 0% in the six categories the rules cover, precision 66.8% (every false positive is an office phone number or a staff email that the guide releases), and 40.9% recall over all categories, since names, home addresses and medical details are left to the AI layer.
- The rules were developed against `dev`, and two fixes came from its misses (the wrapped date in a table column, the `.co` / `m` email split). The numbers are therefore optimistic; the held-out `test` split is the honest measure.
- All synthetic documents come from one PDF producer. Header detection, cell continuation and column headers are untested on scans with OCR, Word exports and multi-column flowing text.
