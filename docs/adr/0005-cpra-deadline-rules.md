# ADR 0005: CPRA deadline rules (Gov. Code §7922.535 and AB 1821)

- **Status:** Accepted. The AB 1821 rule is based on secondary sources and must be checked against the chaptered text (see "Still to verify").
- **Date:** 2026-12-20

## Context
The application shows each request's determination deadline. The deadline must follow the statute in force when the request was received, and the statute changes on January 1, 2027.

### What was checked
| Source | Result |
|---|---|
| leginfo.legislature.ca.gov: §7922.535 and AB 1821 (2025–2026) | Not readable from the development environment (HTTP 403 to automated requests). |
| LegiScan: AB 1821 text and history | Not readable (HTTP 403). |
| Liebert Cassidy Whitmore, "AB 1821 Changes California Public Records Act Response Deadlines to Business Days" (Nov 5, 2026) | Read. AB 1821 amends §7922.535. Agencies have "10 business days after receiving a request" to make the determination, and may extend it "by up to 14 business days rather than 14 calendar days". |
| Best Best & Krieger, "AB 1821 Gives Public Agencies More Time to Respond to Public Records Act Requests" (Dec 15, 2026) | Read. Signed September 30, 2026. The determination period goes "from 10 calendar days to 10 business days" and the extension "from 14 calendar days to 14 business days". "These changes take effect January 1, 2027." An extension still needs written notice with the reasons and the expected determination date. |
| First Amendment Coalition explainer on CPRA delays; Burke, Williams & Sorensen on SB 1034 | Search excerpts only. Current law: 10 days, extendable by written notice by up to 14 days for "unusual circumstances"; SB 1034 added a state-of-emergency circumstance. |

The two law-firm alerts agree with each other and with the November 2026 report that the plan was based on.

### Still to verify (primary source)
Open the bill on leginfo in a browser and confirm, then update this record:
1. The chaptered text of §7922.535(a) and (b), and whether the bill defines "business day".
2. The chapter number and the operative date (no source mentions an urgency clause, so January 1, 2027 is assumed).
3. Whether there is a transition rule for requests pending on January 1, 2027.
4. Whether the SB 1034 emergency circumstance is still in force, or has a sunset date.

## Decision
Deadline rules are data: effective-dated rows in `DeadlineRules`, added by migration, so a change to the statute is a reviewed code change with its own ADR. The rule whose `EffectiveFrom` is the latest one on or before the **received date** applies.

| Code | Effective from | Initial | Extension | Day type | Citation |
|---|---|---|---|---|---|
| `CPRA-CALENDAR` | 2000-01-01 | 10 | 14 | Calendar | Gov. Code §7922.535 (former §6253(c) before 2023) |
| `CPRA-AB1821` | 2027-01-01 | 10 | 14 | Business | Gov. Code §7922.535, as amended by AB 1821 (2026) |

The 2000-01-01 start matches the earliest received date the application accepts. The periods were the same under former §6253(c).

### Counting
- **Day 0 is the received date.** It is never counted (Gov. Code §6800 and CCP §12: exclude the first day, include the last).
- **Calendar rule:** add the days. If the last day is a weekend day or a holiday, move forward to the next business day (CCP §§12a, 13).
- **Business rule:** count only business days, so the result is always a business day. A business day is a weekday that is not in the `Holidays` table. The law-firm alerts give no definition, so this is an assumption.
- **A request received on a weekend or holiday** still uses that date as day 0. Under the business rule it therefore gets the same deadline as one received on the previous business day. Agencies that log such requests as received on the next business day can enter that date instead.
- **Extension:** the extended deadline counts initial plus extension days from the received date, in the same way (for example 24 calendar days then roll forward, or 24 business days). In other words, the extension runs from the unrolled original deadline, not from a deadline that was moved past a weekend.
- **Transition (assumption):** a request received before 2027-01-01 keeps the calendar rule, even if its period runs into 2027.

### Extensions
- One extension per request, recorded with a reason from §7922.535(c): records at field facilities, voluminous records, consultation with another agency or component, compiling data or writing a program, and the SB 1034 state-of-emergency circumstance.
- It must be granted on or before the original determination deadline (the notice has to arrive within the initial period) and not on a closed request.
- Only a Supervisor can grant it, since the statute requires notice from "the head of the agency or his or her designee". The notice letter itself is outside this milestone.

### Holidays
- `Holidays` holds one row per date on which agency offices are closed. On startup, each year from 2000 to five years ahead that has no rows is filled with a default list. A year that already has rows is left alone, so an agency's own edits survive. Supervisors can add and remove dates.
- The default list follows the state office closures published by CalHR: New Year's Day, Martin Luther King Jr. Day, Lincoln Day (Feb 12), Presidents' Day, Cesar Chavez Day (Mar 31), Memorial Day, Independence Day, Labor Day, Veterans Day, Thanksgiving and the day after, and Christmas Day. A holiday on a Sunday is observed on the Monday. A holiday on a Saturday is not moved, because offices are already closed that day. This list is a default for the demo, not legal advice: Gov. Code §6700 names more holidays (for example Native American Day and Juneteenth), and cities and counties set their own calendars.

## Consequences
- `DeadlineCalculator` is pure code in the domain project, so the rules and edge cases are covered by table-driven unit tests.
- Due dates are stored on the request when it is created, when its received date changes, and when it is extended. Changing the holiday table later does not move deadlines that are already stored. The preview endpoints always compute with the current table.
- If the chaptered text differs from the law-firm summaries, a new migration adds or corrects a rule row and a later ADR records the change. Requests saved before then keep their stored dates until their received date is next edited.
