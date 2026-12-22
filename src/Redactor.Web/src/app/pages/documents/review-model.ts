import {
  DocumentText,
  ReviewProgress,
  Suggestion,
  SuggestionStatus,
  TextSpan,
} from '../../core/api-types';

/**
 * How a category is marked. Every category has a short label and a fill pattern (see styles.scss,
 * `.pattern-*`), so the page overlay never relies on color alone.
 */
export interface CategoryStyle {
  label: string;
  pattern: string;
  /** In words, for the legend. */
  patternName: string;
}

const categoryStyles: Record<string, CategoryStyle> = {
  SSN: { label: 'SSN', pattern: 'diagonal', patternName: 'diagonal lines' },
  PHONE: { label: 'Phone', pattern: 'horizontal', patternName: 'horizontal lines' },
  EMAIL: { label: 'Email', pattern: 'dots', patternName: 'dots' },
  DOB: { label: 'Birth date', pattern: 'vertical', patternName: 'vertical lines' },
  DL_NUMBER: { label: 'License', pattern: 'crosshatch', patternName: 'crosshatch' },
  FINANCIAL_ACCT: {
    label: 'Account',
    pattern: 'back-diagonal',
    patternName: 'reverse diagonal lines',
  },
  PERSON_NAME: { label: 'Name', pattern: 'grid', patternName: 'grid' },
  HOME_ADDRESS: { label: 'Address', pattern: 'checks', patternName: 'checks' },
  MEDICAL: { label: 'Medical', pattern: 'wide-diagonal', patternName: 'wide diagonal bands' },
};

export function categoryStyle(code: string): CategoryStyle {
  return (
    categoryStyles[code] ?? { label: code, pattern: 'diagonal', patternName: 'diagonal lines' }
  );
}

/** Status in words and as a symbol: shown together, so neither color nor the symbol stands alone. */
export const statusWords: Record<SuggestionStatus, string> = {
  Pending: 'Pending',
  Accepted: 'Accepted',
  Rejected: 'Rejected',
};

export const statusSymbols: Record<SuggestionStatus, string> = {
  Pending: '?',
  Accepted: '✓',
  Rejected: '✗',
};

/** What happens to the text when the document is exported. */
export const statusMeanings: Record<SuggestionStatus, string> = {
  Pending: 'Not decided yet.',
  Accepted: 'Will be redacted.',
  Rejected: 'Will be released.',
};

/** A suggestion as the review list shows it: the value is read from the extracted text by offset. */
export interface ReviewRow {
  id: number;
  /** 1-based position in text order. */
  number: number;
  suggestion: Suggestion;
  value: string;
  /** Pages the value is on, ascending. */
  pages: number[];
  /** "2", or "3–4" for a value that continues on the next page. */
  pageText: string;
  confidence: string;
  style: CategoryStyle;
}

export function suggestionValue(text: string, segments: TextSpan[]): string {
  return segments.map((s) => text.slice(s.start, s.end).replace(/\s+/g, ' ')).join(' … ');
}

export function reviewRows(suggestions: Suggestion[], text: DocumentText): ReviewRow[] {
  return suggestions.map((s, i) => {
    const pages = [...new Set(s.regions.map((r) => r.pageNumber))].sort((a, b) => a - b);
    return {
      id: s.id,
      number: i + 1,
      suggestion: s,
      value: suggestionValue(text.text, s.segments),
      pages,
      pageText: pageRange(pages),
      confidence: s.confidence === null ? 'Not given' : `${Math.round(s.confidence * 100)}%`,
      style: categoryStyle(s.category),
    };
  });
}

/** "2", or "3–4" for a value that continues on the next page. */
export function pageRange(pages: number[]): string {
  if (pages.length === 0) {
    return '–';
  }
  const first = Math.min(...pages);
  const last = Math.max(...pages);
  return first === last ? `${first}` : `${first}–${last}`;
}

/** "12 of 40 pending". */
export function pendingText(progress: ReviewProgress): string {
  return `${progress.pending} of ${progress.total} pending`;
}

/** "3 of 40 decided: 2 accepted, 1 rejected." */
export function progressText(progress: ReviewProgress): string {
  const decided = progress.accepted + progress.rejected;
  return `${decided} of ${progress.total} decided: ${progress.accepted} accepted, ${progress.rejected} rejected.`;
}

/**
 * The index of the next pending row after `from`, wrapping around to the start; null when nothing is
 * pending. Used to move on after a decision.
 */
export function nextPendingIndex(rows: ReviewRow[], from: number): number | null {
  for (let step = 1; step <= rows.length; step++) {
    const i = (from + step) % rows.length;
    if (rows[i].suggestion.status === 'Pending') {
      return i;
    }
  }
  return null;
}

/** Replaces the suggestions a decision returned, keeping the list order. */
export function applyUpdates(suggestions: Suggestion[], updated: Suggestion[]): Suggestion[] {
  const byId = new Map(updated.map((s) => [s.id, s]));
  return suggestions.map((s) => byId.get(s.id) ?? s);
}

/** A run of text on one line, either plain or part of a suggestion. */
export interface TextPiece {
  text: string;
  suggestionId: number | null;
  /** True on the piece where the suggestion starts, which carries its label and anchor. */
  first: boolean;
  /** True on the piece where the suggestion ends. */
  last: boolean;
}

export interface TextPageView {
  pageNumber: number;
  lines: TextPiece[][];
}

/**
 * The text by page and line, cut into pieces at suggestion boundaries. Overlapping suggestions are not
 * expected (the merger joins them); if they occur, the earlier one wins.
 */
export function textPages(text: DocumentText, suggestions: Suggestion[]): TextPageView[] {
  const spans = suggestions
    .flatMap((s) =>
      s.segments.map((seg, i) => ({
        id: s.id,
        start: seg.start,
        end: seg.end,
        first: i === 0,
        last: i === s.segments.length - 1,
      })),
    )
    .sort((a, b) => a.start - b.start || a.id - b.id);

  return text.pages.map((p) => {
    const pageText = text.text.slice(p.charStart, p.charEnd);
    if (pageText.length === 0) {
      return { pageNumber: p.pageNumber, lines: [] };
    }
    const lines: TextPiece[][] = [];
    let offset = p.charStart;
    for (const line of pageText.split('\n')) {
      lines.push(linePieces(text.text, offset, offset + line.length, spans));
      offset += line.length + 1;
    }
    return { pageNumber: p.pageNumber, lines };
  });
}

interface MarkSpan {
  id: number;
  start: number;
  end: number;
  first: boolean;
  last: boolean;
}

function linePieces(text: string, start: number, end: number, spans: MarkSpan[]): TextPiece[] {
  const pieces: TextPiece[] = [];
  let at = start;
  for (const span of spans) {
    if (span.end <= at || span.start >= end) {
      continue;
    }
    const from = Math.max(span.start, at);
    const to = Math.min(span.end, end);
    if (from > at) {
      pieces.push(plain(text.slice(at, from)));
    }
    pieces.push({
      text: text.slice(from, to),
      suggestionId: span.id,
      first: span.first && from === span.start,
      last: span.last && to === span.end,
    });
    at = to;
  }
  if (at < end || pieces.length === 0) {
    pieces.push(plain(text.slice(at, end)));
  }
  return pieces;
}

function plain(text: string): TextPiece {
  return { text, suggestionId: null, first: false, last: false };
}
