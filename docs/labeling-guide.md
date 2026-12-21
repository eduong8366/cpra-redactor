# Labeling guide for the synthetic dataset

The evaluation harness measures detection against the labels in `data/synthetic`. This guide says what is labeled, what counts as sensitive, and where each label starts and ends.

> **This is a convention for the dataset, not a legal ruling.** Whether a record or part of it may be withheld under the CPRA depends on the facts and on the agency's counsel. The guide follows the common practice of protecting private individuals' contact details, identifiers and health information while releasing information about how public employees did their jobs. Every value in the dataset is made up.

## Categories

| Code | Redact | Span |
|---|---|---|
| `PERSON_NAME` | A private person's name: complainants, tenants, witnesses, employees named in personnel or medical matters, relatives, and a health care provider named in an employee's medical letter | Given name and family name as written, without titles ("Dr.", "Ms."). A surname used on its own later is a separate label |
| `HOME_ADDRESS` | A private person's home or mailing address | From the house number to the ZIP code, including any unit. Written over two lines, it is one label |
| `PHONE` | A private person's phone number, and the office number of a health care provider in a medical letter | Area code to the last digit, including parentheses |
| `EMAIL` | A private person's email address | The whole address |
| `DOB` | A date of birth | The date as written |
| `SSN` | A Social Security number | `123-45-6789` |
| `DL_NUMBER` | A driver's license number | `D1234567` |
| `FINANCIAL_ACCT` | A card number, a bank account number or a routing number tied to a person's account | The number as written, including spaces between groups |
| `MEDICAL` | A person's diagnosis, condition, medication or treatment | The phrase as written, including a leading article ("a herniated lumbar disc") |

Every occurrence is labeled. A value that appears three times has three labels, numbered by `occurrence` in reading order.

## Release (hard negatives)

These values look like a category but are released under this guide. They are labeled with `sensitive: false` so the evaluation can count false positives on exactly the cases that matter.

| Value | Category | Tag | Why it is released |
|---|---|---|---|
| A city employee or official named in their role (an officer, an inspector, a planner, a commissioner) | `PERSON_NAME` | `official-capacity` | It records who acted for the agency |
| A city employee's work email address | `EMAIL` | `official-capacity` | Same |
| A city department's phone number or shared mailbox | `PHONE`, `EMAIL` | `public-info` | Published contact details |
| The address of City Hall or another public place | `HOME_ADDRESS` | `public-info` | Not a residence |
| The site of a reported code violation or of a building permit | `HOME_ADDRESS` | `public-info` | The location of the matter, which the agency acts on in public; the complainant's own address is still redacted |
| A speaker's name in public meeting minutes | `PERSON_NAME` | `public-info` | Spoken into the public record. A speaker's home address or phone number is still redacted |
| A case or report number shaped like an SSN | `SSN` | `look-alike` | Some use an impossible area number (9xx), some are valid in form and only the context ("Case number") shows what they are |

## Not labeled

Dates other than dates of birth, employee IDs, request, permit, invoice and case numbers that are not shaped like an SSN, assessor's parcel numbers, dollar amounts, and descriptions of the work or the complaint.

## Hard-case tags

Each label carries tags that let the evaluation report results for the hard cases separately.

| Tag | Meaning | Set by |
|---|---|---|
| `line-wrapped` | The value continues on the next line | Measured in the extracted text |
| `page-spanning` | The value continues on the next page; its `segments` leave out the footer and header in between | Measured |
| `hyphen-break` | The line breaks after a hyphen inside the value ("Kowalski-" / "Nakamura") | Measured |
| `word-break` | A word was too long for its table cell and was broken without a hyphen | Measured |
| `table` | In a table cell | Template |
| `form-field` | In a two-column form | Template |
| `hyphenated-name` | A hyphenated given or family name | Template |
| `common-word-name` | A name that is also an everyday word (Rose, Price, Bell) | Template |
| `surname-only` | A family name used on its own | Template |
| `official-capacity`, `public-info`, `look-alike` | See the release table above | Template |

## Files

`data/synthetic/manifest.json` lists every document (split, template, seed, page count, label count, SHA-256) and a hash over the whole dataset. Each split folder holds the PDFs and `labels.jsonl`, one label per line:

```json
{"documentId":"dev-010","labelId":"dev-010-26","category":"HOME_ADDRESS","sensitive":true,
 "text":"7897 Willowbrook Drive Riverbend, CA 95898","occurrence":1,"charStart":3074,"charEnd":3286,
 "segments":[{"start":3074,"end":3096},{"start":3267,"end":3286}],"page":3,"endPage":4,"tags":["page-spanning"]}
```

Offsets are into the canonical text that the application's PdfPig extractor produces ([ADR 0006](adr/0006-canonical-text-and-document-processing.md)). `text` is the value with line and page breaks shown as single spaces. `segments` are the exact characters of the value: one range, or more when the value crosses a page. `charStart` and `charEnd` are the start of the first segment and the end of the last. See [ADR 0007](adr/0007-synthetic-dataset-and-gold-labels.md) for how labels are produced and checked.
