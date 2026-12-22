import { TextRange } from '../../core/api-types';

/**
 * Maps the browser's selection inside the extracted text view back to offsets in the document's text.
 * Every piece of text in the view carries `data-start` (its offset) and holds a single text node, so a
 * selection point is the piece's offset plus the position inside it. Points that land on an element
 * (a line, a number tag) snap to the nearest piece.
 */
export function selectionRange(
  container: HTMLElement,
  selection: Selection | null,
): TextRange | null {
  if (!selection || selection.rangeCount === 0 || selection.isCollapsed) {
    return null;
  }
  const range = selection.getRangeAt(0);
  if (!container.contains(range.commonAncestorContainer)) {
    return null;
  }
  const start = pointOffset(container, range.startContainer, range.startOffset, 'start');
  const end = pointOffset(container, range.endContainer, range.endOffset, 'end');
  if (start === null || end === null || end <= start) {
    return null;
  }
  return { start, end };
}

function pointOffset(
  container: HTMLElement,
  node: Node,
  offset: number,
  edge: 'start' | 'end',
): number | null {
  if (node.nodeType === Node.TEXT_NODE) {
    const piece = node.parentElement?.closest<HTMLElement>('[data-start]');
    if (piece && container.contains(piece)) {
      return Number(piece.dataset['start']) + offset;
    }
    // Text outside a piece (a number tag): snap to the piece before or after it.
    return snap(container, node, edge);
  }

  const element = node as Element;
  const child = element.childNodes[offset] ?? null;
  if (child) {
    return snap(container, child, 'start', true);
  }
  return snap(container, element, 'end');
}

/** The offset where the first piece at or after `node` starts, or where the last piece before it ends. */
function snap(
  container: HTMLElement,
  node: Node,
  edge: 'start' | 'end',
  inclusive = false,
): number | null {
  const pieces = [...container.querySelectorAll<HTMLElement>('[data-start]')];
  if (edge === 'start') {
    const next = pieces.find((p) =>
      inclusive
        ? p === node || node.contains(p) || isAfter(p, node)
        : isAfter(p, node) && !p.contains(node),
    );
    return next ? Number(next.dataset['start']) : endOf(pieces.at(-1));
  }
  const previous = pieces
    .filter((p) => isBefore(p, node) || p.contains(node) || node.contains(p))
    .at(-1);
  return previous ? endOf(previous) : null;
}

function endOf(piece: HTMLElement | undefined): number | null {
  return piece ? Number(piece.dataset['start']) + (piece.textContent?.length ?? 0) : null;
}

function isAfter(candidate: Node, reference: Node): boolean {
  return (reference.compareDocumentPosition(candidate) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0;
}

function isBefore(candidate: Node, reference: Node): boolean {
  return (reference.compareDocumentPosition(candidate) & Node.DOCUMENT_POSITION_PRECEDING) !== 0;
}
