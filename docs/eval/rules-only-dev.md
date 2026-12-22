# Evaluation: rules-only-dev

Written by `tools/Redactor.Eval`. The documents and labels are synthetic ([labeling guide](../labeling-guide.md)); the labels follow a dataset convention, not a legal ruling.

| Run | |
|---|---|
| Mode | rules-only, rule set `rules-1` |
| Split | `dev`: 70 documents, 91 pages, 690 sensitive and 399 released labels |
| Dataset SHA-256 | `8b367fe87cc02bfdad34b1b741fd5f4705bff4b68b0ab82fd2af50143a316432` |
| Commit | `d137aa91d3a68428b6dbb5bef0261029af4d5d44` |
| Extractor | PdfPig 0.1.16: nearest-neighbour words, Docstrum blocks, unsupervised reading order |
| Date | 2026-12-22 00:31 UTC (2.3 s) |

## Summary

| Scope | Sensitive labels | Recall | Precision | F2 | Character leak rate |
|---|---:|---:|---:|---:|---:|
| Categories the rules cover | 282 | 100.0% | 66.8% | 0.910 | 0.0% |
| All categories | 690 | 40.9% | 66.8% | 0.443 | 60.6% |

Released values (`sensitive: false`) flagged by mistake: 140 of 399 (35.1%).

The rules were developed while looking at this split, so these numbers are optimistic. The held-out `test` split is measured once, in S11, for the rules-only versus rules-plus-AI comparison.

## By category

| Category | Rules | Sensitive | Detected | Recall | Detections | Precision | F2 | Leak rate | Released flagged |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `SSN` Social Security number | yes | 14 | 14 | 100.0% | 14 | 100.0% | 1.000 | 0.0% | 0 of 21 |
| `PHONE` Personal phone number | yes | 115 | 115 | 100.0% | 192 | 59.9% | 0.882 | 0.0% | 77 of 77 |
| `EMAIL` Personal email address | yes | 73 | 73 | 100.0% | 136 | 53.7% | 0.853 | 0.0% | 63 of 63 |
| `PERSON_NAME` Name of a private person | no (AI, S10) | 307 | 0 | 0.0% | 0 | – | – | 100.0% | 0 of 189 |
| `HOME_ADDRESS` Home or mailing address | no (AI, S10) | 73 | 0 | 0.0% | 0 | – | – | 100.0% | 0 of 49 |
| `DOB` Date of birth | yes | 38 | 38 | 100.0% | 38 | 100.0% | 1.000 | 0.0% | – |
| `DL_NUMBER` Driver's license number | yes | 21 | 21 | 100.0% | 21 | 100.0% | 1.000 | 0.0% | – |
| `FINANCIAL_ACCT` Bank, routing or card number | yes | 21 | 21 | 100.0% | 21 | 100.0% | 1.000 | 0.0% | – |
| `MEDICAL` Medical information | no (AI, S10) | 28 | 0 | 0.0% | 0 | – | – | 100.0% | – |

## Hard cases by tag

Recall and leak rate over the sensitive labels with each tag (all categories, so tags on names and addresses show what the rules leave to the AI detector), and how many released labels with the tag were flagged.

| Tag | Sensitive | Detected | Recall | Leak rate | Released flagged |
|---|---:|---:|---:|---:|---:|
| `common-word-name` | 44 | 0 | 0.0% | 100.0% | – |
| `form-field` | 91 | 42 | 46.2% | 62.8% | 0 of 7 |
| `hyphen-break` | 3 | 0 | 0.0% | 100.0% | – |
| `hyphenated-name` | 39 | 0 | 0.0% | 100.0% | – |
| `line-wrapped` | 75 | 17 | 22.7% | 83.7% | 8 of 8 |
| `look-alike` | – | – | – | – | 0 of 21 |
| `official-capacity` | – | – | – | – | 42 of 217 |
| `page-spanning` | 7 | 0 | 0.0% | 100.0% | – |
| `public-info` | – | – | – | – | 98 of 161 |
| `surname-only` | 98 | 0 | 0.0% | 100.0% | – |
| `table` | 152 | 90 | 59.2% | 47.5% | 14 of 56 |
| `word-break` | 10 | 10 | 100.0% | 0.0% | 7 of 7 |

## Detectors

| Id | Category | What it looks for |
|---|---|---|
| `rule:ssn` | `SSN` | SSN format with an issuable area, group and serial; skipped when labeled as a case or reference number. |
| `rule:phone` | `PHONE` | NANP phone number with a valid area code and exchange, in a common format. |
| `rule:email` | `EMAIL` | Email address, rejoined when a narrow table cell broke it across lines. |
| `rule:dob` | `DOB` | Calendar date with a birth label before it, to its left or in its column header. |
| `rule:dl-ca` | `DL_NUMBER` | California driver's license format (letter and seven digits) with a license label nearby. |
| `rule:card` | `FINANCIAL_ACCT` | Payment card number: 13–19 digits, network prefix 3–6, Luhn check. |
| `rule:routing` | `FINANCIAL_ACCT` | Bank routing number: nine digits, ABA check, routing label nearby. |
| `rule:account` | `FINANCIAL_ACCT` | Bank account number: 6–17 digits with an account-number label nearby. |

## Missed items

Sensitive labels that no detection of their category overlaps, or that are only partly covered.

In the categories the rules cover: none.

Categories the rules do not cover (left to the AI detector in S10):

- `PERSON_NAME`: 307 of 307 missed.
- `HOME_ADDRESS`: 73 of 73 missed.
- `MEDICAL`: 28 of 28 missed.

## False positives

Detections that do not overlap a sensitive label of their category. *HardNegative*: a labeled value that is released under the guide (an office's phone number, an official's work email, a case number shaped like an SSN). *Unlabeled*: text with no label. *WrongCategory*: a sensitive value, named as another category.

- **HardNegative, `EMAIL`**: 63
- **HardNegative, `PHONE`**: 77

| Document | Kind | Category | Detector | Text | Labels |
|---|---|---|---|---|---|
| dev-001 | HardNegative | `PHONE` | `rule:phone` | 916.555.0110 | dev-001-21 |
| dev-001 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-001-22 |
| dev-002 | HardNegative | `EMAIL` | `rule:email` | willie.hammes@cityofriverbend.example | dev-002-12 |
| dev-002 | HardNegative | `PHONE` | `rule:phone` | 916-555-0111 | dev-002-13 |
| dev-003 | HardNegative | `EMAIL` | `rule:email` | melody.bosco@cityofriverbend.example | dev-003-04 |
| dev-003 | HardNegative | `EMAIL` | `rule:email` | melody.bosco@cityofriverbend.example | dev-003-10 |
| dev-003 | HardNegative | `PHONE` | `rule:phone` | 916.555.0112 | dev-003-14 |
| dev-003 | HardNegative | `EMAIL` | `rule:email` | melody.bosco@cityofriverbend.example | dev-003-18 |
| dev-004 | HardNegative | `PHONE` | `rule:phone` | 916.555.0113 | dev-004-11 |
| dev-005 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0114 | dev-005-11 |
| dev-006 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0115 | dev-006-09 |
| dev-006 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-006-10 |
| dev-007 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0116 | dev-007-14 |
| dev-008 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0113 | dev-008-13 |
| dev-009 | HardNegative | `PHONE` | `rule:phone` | 916.555.0117 | dev-009-07 |
| dev-009 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-009-08 |
| dev-010 | HardNegative | `PHONE` | `rule:phone` | 916-555-0118 | dev-010-16 |
| dev-010 | HardNegative | `EMAIL` | `rule:email` | kurt.kautzer@cityofriverbe nd.example | dev-010-17 |
| dev-010 | HardNegative | `PHONE` | `rule:phone` | 916-555-0118 | dev-010-31 |
| dev-010 | HardNegative | `EMAIL` | `rule:email` | nellie.quigley@cityofriverbend.example | dev-010-32 |
| dev-011 | HardNegative | `PHONE` | `rule:phone` | 916-555-0110 | dev-011-21 |
| dev-011 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-011-22 |
| dev-012 | HardNegative | `EMAIL` | `rule:email` | lottie.keeling@cityofriverbend.example | dev-012-12 |
| dev-012 | HardNegative | `PHONE` | `rule:phone` | 916-555-0111 | dev-012-13 |
| dev-013 | HardNegative | `EMAIL` | `rule:email` | lucie.dickens@cityofriverbend.example | dev-013-04 |
| dev-013 | HardNegative | `EMAIL` | `rule:email` | lucie.dickens@cityofriverbend.example | dev-013-10 |
| dev-013 | HardNegative | `PHONE` | `rule:phone` | 916.555.0112 | dev-013-14 |
| dev-013 | HardNegative | `EMAIL` | `rule:email` | lucie.dickens@cityofriverbend.example | dev-013-18 |
| dev-014 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-014-11 |
| dev-015 | HardNegative | `PHONE` | `rule:phone` | 916-555-0114 | dev-015-11 |
| dev-016 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0115 | dev-016-09 |
| dev-016 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-016-10 |
| dev-017 | HardNegative | `PHONE` | `rule:phone` | 916-555-0116 | dev-017-14 |
| dev-018 | HardNegative | `PHONE` | `rule:phone` | 916.555.0113 | dev-018-13 |
| dev-019 | HardNegative | `PHONE` | `rule:phone` | 916.555.0117 | dev-019-07 |
| dev-019 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-019-08 |
| dev-020 | HardNegative | `PHONE` | `rule:phone` | 916-555-0118 | dev-020-16 |
| dev-020 | HardNegative | `EMAIL` | `rule:email` | lonny.wolf@cityofriverbend .example | dev-020-17 |
| dev-020 | HardNegative | `PHONE` | `rule:phone` | 916-555-0118 | dev-020-31 |
| dev-020 | HardNegative | `EMAIL` | `rule:email` | rossie.cronin@cityofriverbend.example | dev-020-32 |
| dev-021 | HardNegative | `PHONE` | `rule:phone` | 916.555.0110 | dev-021-21 |
| dev-021 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-021-22 |
| dev-022 | HardNegative | `EMAIL` | `rule:email` | bailee.douglas@cityofriverbend.example | dev-022-12 |
| dev-022 | HardNegative | `PHONE` | `rule:phone` | 916-555-0111 | dev-022-13 |
| dev-023 | HardNegative | `EMAIL` | `rule:email` | raheem.lowe@cityofriverbend.example | dev-023-04 |
| dev-023 | HardNegative | `EMAIL` | `rule:email` | raheem.lowe@cityofriverbend.example | dev-023-10 |
| dev-023 | HardNegative | `PHONE` | `rule:phone` | 916.555.0112 | dev-023-14 |
| dev-023 | HardNegative | `EMAIL` | `rule:email` | raheem.lowe@cityofriverbend.example | dev-023-18 |
| dev-024 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-024-11 |
| dev-025 | HardNegative | `PHONE` | `rule:phone` | 916-555-0114 | dev-025-11 |
| dev-026 | HardNegative | `PHONE` | `rule:phone` | 916-555-0115 | dev-026-08 |
| dev-026 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-026-09 |
| dev-027 | HardNegative | `PHONE` | `rule:phone` | 916.555.0116 | dev-027-14 |
| dev-028 | HardNegative | `PHONE` | `rule:phone` | 916.555.0113 | dev-028-13 |
| dev-029 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0117 | dev-029-07 |
| dev-029 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-029-08 |
| dev-030 | HardNegative | `PHONE` | `rule:phone` | 916.555.0118 | dev-030-16 |
| dev-030 | HardNegative | `EMAIL` | `rule:email` | jairo.collier@cityofriverben d.example | dev-030-17 |
| dev-030 | HardNegative | `PHONE` | `rule:phone` | 916.555.0118 | dev-030-31 |
| dev-030 | HardNegative | `EMAIL` | `rule:email` | marianna.adams@cityofriverbend.example | dev-030-32 |
| dev-031 | HardNegative | `PHONE` | `rule:phone` | 916.555.0110 | dev-031-26 |
| dev-031 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-031-27 |
| dev-032 | HardNegative | `EMAIL` | `rule:email` | aditya.okon@cityofriverbend.example | dev-032-12 |
| dev-032 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0111 | dev-032-13 |
| dev-033 | HardNegative | `EMAIL` | `rule:email` | arely.ohara@cityofriverbend.example | dev-033-04 |
| dev-033 | HardNegative | `EMAIL` | `rule:email` | arely.ohara@cityofriverbend.example | dev-033-10 |
| dev-033 | HardNegative | `PHONE` | `rule:phone` | 916.555.0112 | dev-033-14 |
| dev-033 | HardNegative | `EMAIL` | `rule:email` | arely.ohara@cityofriverbend.example | dev-033-18 |
| dev-034 | HardNegative | `PHONE` | `rule:phone` | 916.555.0113 | dev-034-11 |
| dev-035 | HardNegative | `PHONE` | `rule:phone` | 916-555-0114 | dev-035-11 |
| dev-036 | HardNegative | `PHONE` | `rule:phone` | 916-555-0115 | dev-036-09 |
| dev-036 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-036-10 |
| dev-037 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0116 | dev-037-14 |
| dev-038 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-038-13 |
| dev-039 | HardNegative | `PHONE` | `rule:phone` | 916.555.0117 | dev-039-07 |
| dev-039 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-039-08 |
| dev-040 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0118 | dev-040-16 |
| dev-040 | HardNegative | `EMAIL` | `rule:email` | zachariah.watsica@cityofriv erbend.example | dev-040-17 |
| dev-040 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0118 | dev-040-31 |
| dev-040 | HardNegative | `EMAIL` | `rule:email` | cali.windler@cityofriverbend.example | dev-040-32 |
| dev-041 | HardNegative | `PHONE` | `rule:phone` | 916.555.0110 | dev-041-26 |
| dev-041 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-041-27 |
| dev-042 | HardNegative | `EMAIL` | `rule:email` | jeanette.torp@cityofriverbend.example | dev-042-12 |
| dev-042 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0111 | dev-042-13 |
| dev-043 | HardNegative | `EMAIL` | `rule:email` | cedrick.ondricka@cityofriverbend.example | dev-043-04 |
| dev-043 | HardNegative | `EMAIL` | `rule:email` | cedrick.ondricka@cityofriverbend.example | dev-043-10 |
| dev-043 | HardNegative | `PHONE` | `rule:phone` | 916-555-0112 | dev-043-14 |
| dev-043 | HardNegative | `EMAIL` | `rule:email` | cedrick.ondricka@cityofriverbend.example | dev-043-18 |
| dev-044 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-044-11 |
| dev-045 | HardNegative | `PHONE` | `rule:phone` | 916-555-0114 | dev-045-11 |
| dev-046 | HardNegative | `PHONE` | `rule:phone` | 916-555-0115 | dev-046-08 |
| dev-046 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-046-09 |
| dev-047 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0116 | dev-047-14 |
| dev-048 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-048-13 |
| dev-049 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0117 | dev-049-07 |
| dev-049 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-049-08 |
| dev-050 | HardNegative | `PHONE` | `rule:phone` | 916.555.0118 | dev-050-16 |
| dev-050 | HardNegative | `EMAIL` | `rule:email` | adele.johns@cityofriverben d.example | dev-050-17 |
| dev-050 | HardNegative | `PHONE` | `rule:phone` | 916.555.0118 | dev-050-31 |
| dev-050 | HardNegative | `EMAIL` | `rule:email` | carol.kutch@cityofriverbend.example | dev-050-32 |
| dev-051 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0110 | dev-051-26 |
| dev-051 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-051-27 |
| dev-052 | HardNegative | `EMAIL` | `rule:email` | jocelyn.williamson@cityofriverbend.example | dev-052-12 |
| dev-052 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0111 | dev-052-13 |
| dev-053 | HardNegative | `EMAIL` | `rule:email` | toy.mertz@cityofriverbend.example | dev-053-04 |
| dev-053 | HardNegative | `EMAIL` | `rule:email` | toy.mertz@cityofriverbend.example | dev-053-10 |
| dev-053 | HardNegative | `PHONE` | `rule:phone` | 916.555.0112 | dev-053-14 |
| dev-053 | HardNegative | `EMAIL` | `rule:email` | toy.mertz@cityofriverbend.example | dev-053-18 |
| dev-054 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-054-11 |
| dev-055 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0114 | dev-055-11 |
| dev-056 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0115 | dev-056-08 |
| dev-056 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-056-09 |
| dev-057 | HardNegative | `PHONE` | `rule:phone` | 916-555-0116 | dev-057-14 |
| dev-058 | HardNegative | `PHONE` | `rule:phone` | 916-555-0113 | dev-058-13 |
| dev-059 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0117 | dev-059-07 |
| dev-059 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-059-08 |
| dev-060 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0118 | dev-060-16 |
| dev-060 | HardNegative | `EMAIL` | `rule:email` | mireya.shields@cityofriverb end.example | dev-060-17 |
| dev-060 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0118 | dev-060-31 |
| dev-060 | HardNegative | `EMAIL` | `rule:email` | herta.oconner@cityofriverbend.example | dev-060-32 |
| dev-061 | HardNegative | `PHONE` | `rule:phone` | 916.555.0110 | dev-061-21 |
| dev-061 | HardNegative | `EMAIL` | `rule:email` | police.records@cityofriverbend.example | dev-061-22 |
| dev-062 | HardNegative | `EMAIL` | `rule:email` | mckenna.gibson@cityofriverbend.example | dev-062-12 |
| dev-062 | HardNegative | `PHONE` | `rule:phone` | 916.555.0111 | dev-062-13 |
| dev-063 | HardNegative | `EMAIL` | `rule:email` | eloisa.keeling@cityofriverbend.example | dev-063-04 |
| dev-063 | HardNegative | `EMAIL` | `rule:email` | eloisa.keeling@cityofriverbend.example | dev-063-10 |
| dev-063 | HardNegative | `PHONE` | `rule:phone` | 916.555.0112 | dev-063-14 |
| dev-063 | HardNegative | `EMAIL` | `rule:email` | eloisa.keeling@cityofriverbend.example | dev-063-18 |
| dev-064 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0113 | dev-064-11 |
| dev-065 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0114 | dev-065-11 |
| dev-066 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0115 | dev-066-08 |
| dev-066 | HardNegative | `EMAIL` | `rule:email` | service311@cityofriverbend.example | dev-066-09 |
| dev-067 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0116 | dev-067-14 |
| dev-068 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0113 | dev-068-13 |
| dev-069 | HardNegative | `PHONE` | `rule:phone` | 916.555.0117 | dev-069-07 |
| dev-069 | HardNegative | `EMAIL` | `rule:email` | accounts.receivable@cityofriverbend.example | dev-069-08 |
| dev-070 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0118 | dev-070-16 |
| dev-070 | HardNegative | `EMAIL` | `rule:email` | sammie.conroy@cityofriver bend.example | dev-070-17 |
| dev-070 | HardNegative | `PHONE` | `rule:phone` | (916) 555-0118 | dev-070-31 |
| dev-070 | HardNegative | `EMAIL` | `rule:email` | garrett.ohara@cityofriverbend.example | dev-070-32 |

## Definitions

- **Recall**: sensitive labels overlapped by a detection of the same category, divided by all sensitive labels.
- **Precision**: detections that overlap a sensitive label of their category, divided by all detections.
- **F2**: 5PR / (4P + R). Recall counts four times as much as precision, because a miss releases private information while an extra suggestion costs a reviewer a click.
- **Character leak rate**: printed characters of sensitive labels (their `segments`) that no detection of any category covers, divided by all such characters. It is what would be released if exactly the suggestions were redacted.
- **Released flagged**: labels marked `sensitive: false` that any detection overlaps.

Reproduce with:

```
dotnet run --project tools/Redactor.Eval -- --split dev
```
