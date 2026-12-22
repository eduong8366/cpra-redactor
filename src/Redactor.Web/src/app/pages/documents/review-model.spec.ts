import { DocumentText, Suggestion } from '../../core/api-types';
import {
  applyUpdates,
  categoryStyle,
  nextPendingIndex,
  pageRange,
  pendingText,
  progressText,
  reviewRows,
  suggestionValue,
  textPages,
} from './review-model';

//            0         1         2         3
//            0123456789012345678901234567890123456
const body = 'Call 916-555-0123 now.\nSSN 123-45-\f6789 end';

const text: DocumentText = {
  documentId: 1,
  text: body,
  pages: [
    { pageNumber: 1, width: 612, height: 792, rotation: 0, charStart: 0, charEnd: 34 },
    { pageNumber: 2, width: 612, height: 792, rotation: 0, charStart: 35, charEnd: 43 },
  ],
  words: [],
};

function suggestion(id: number, start: number, end: number, extra: Partial<Suggestion> = {}) {
  return {
    id,
    category: 'PHONE',
    categoryName: 'Personal phone number',
    source: 'Rule',
    detectorId: 'rule:phone',
    charStart: start,
    charEnd: end,
    segments: [{ start, end }],
    reason: 'Phone number format.',
    confidence: 0.8,
    status: 'Pending',
    decidedByUserName: null,
    decidedAtUtc: null,
    occurrenceGroupId: id,
    occurrenceCount: 1,
    rowVersion: 'AAAAAAAAB9E=',
    regions: [{ pageNumber: 1, x0: 0, y0: 0, x1: 1, y1: 1 }],
    ...extra,
  } satisfies Suggestion;
}

const phone = suggestion(1, 5, 17);
// An SSN interrupted by the page break: two segments on two pages.
const ssn = suggestion(2, 27, 39, {
  category: 'SSN',
  categoryName: 'Social Security number',
  segments: [
    { start: 27, end: 34 },
    { start: 35, end: 39 },
  ],
  regions: [
    { pageNumber: 2, x0: 0, y0: 0, x1: 1, y1: 1 },
    { pageNumber: 1, x0: 0, y0: 0, x1: 1, y1: 1 },
  ],
});

describe('Review model', () => {
  it('reads values from the text by segment and lists their pages in order', () => {
    expect(suggestionValue(body, ssn.segments)).toBe('123-45- … 6789');

    const rows = reviewRows([phone, ssn], text);

    expect(rows.map((r) => [r.number, r.value, r.pageText, r.confidence, r.style.label])).toEqual([
      [1, '916-555-0123', '1', '80%', 'Phone'],
      [2, '123-45- … 6789', '1–2', '80%', 'SSN'],
    ]);
  });

  it('cuts each line into plain text and marks, flagging where a suggestion starts and ends', () => {
    const pages = textPages(text, [phone, ssn]);

    expect(pages.map((p) => p.pageNumber)).toEqual([1, 2]);
    expect(pages[0].lines).toEqual([
      [
        { text: 'Call ', suggestionId: null, first: false, last: false },
        { text: '916-555-0123', suggestionId: 1, first: true, last: true },
        { text: ' now.', suggestionId: null, first: false, last: false },
      ],
      [
        { text: 'SSN ', suggestionId: null, first: false, last: false },
        { text: '123-45-', suggestionId: 2, first: true, last: false },
      ],
    ]);
    expect(pages[1].lines).toEqual([
      [
        { text: '6789', suggestionId: 2, first: false, last: true },
        { text: ' end', suggestionId: null, first: false, last: false },
      ],
    ]);
  });

  it('keeps empty lines and pages without text', () => {
    const blank: DocumentText = {
      ...text,
      text: 'a\n\nb\f',
      pages: [
        { pageNumber: 1, width: 1, height: 1, rotation: 0, charStart: 0, charEnd: 4 },
        { pageNumber: 2, width: 1, height: 1, rotation: 0, charStart: 5, charEnd: 5 },
      ],
    };

    const pages = textPages(blank, []);

    expect(pages[0].lines.map((l) => l.map((p) => p.text).join(''))).toEqual(['a', '', 'b']);
    expect(pages[1].lines).toEqual([]);
  });

  it('finds the next pending suggestion, wrapping around, or none', () => {
    const rows = reviewRows(
      [
        suggestion(1, 0, 1),
        suggestion(2, 1, 2, { status: 'Accepted' }),
        suggestion(3, 2, 3, { status: 'Rejected' }),
      ],
      text,
    );

    expect(nextPendingIndex(rows, 0)).toBe(0);
    expect(nextPendingIndex(rows, 2)).toBe(0);
    rows[0].suggestion.status = 'Accepted';
    expect(nextPendingIndex(rows, 0)).toBeNull();
  });

  it('describes progress in words', () => {
    const progress = { total: 40, pending: 28, accepted: 10, rejected: 2 };

    expect(progressText(progress)).toBe('12 of 40 decided: 10 accepted, 2 rejected.');
    expect(pendingText(progress)).toBe('28 of 40 pending');
  });

  it('replaces updated suggestions in place', () => {
    const accepted = { ...phone, status: 'Accepted' as const };

    expect(applyUpdates([phone, ssn], [accepted])).toEqual([accepted, ssn]);
  });

  it('gives unknown categories a label and a pattern too', () => {
    expect(categoryStyle('NEW_THING')).toEqual({
      label: 'NEW_THING',
      pattern: 'diagonal',
      patternName: 'diagonal lines',
    });
    expect(pageRange([])).toBe('–');
  });
});
