import { selectionRange } from './text-selection';

/** Two lines as the text view renders them: pieces with offsets, a mark and its number tag. */
function view(): HTMLElement {
  const root = document.createElement('div');
  root.innerHTML = [
    '<p><span data-start="0">Call </span><mark data-start="5">916-555-0123</mark>',
    '<button>1?</button><span data-start="17"> now.</span></p>',
    '<p><span data-start="23">Ask Pat Jones</span></p>',
  ].join('');
  document.body.appendChild(root);
  return root;
}

function select(startNode: Node, startOffset: number, endNode: Node, endOffset: number) {
  const selection = document.getSelection()!;
  const range = document.createRange();
  range.setStart(startNode, startOffset);
  range.setEnd(endNode, endOffset);
  selection.removeAllRanges();
  selection.addRange(range);
  return selection;
}

const textOf = (root: HTMLElement, offset: number) =>
  root.querySelector(`[data-start="${offset}"]`)!.firstChild!;

describe('Text selection', () => {
  let root: HTMLElement;

  beforeEach(() => (root = view()));
  afterEach(() => root.remove());

  it('maps a selection inside one piece to document offsets', () => {
    const selection = select(textOf(root, 23), 4, textOf(root, 23), 13);

    expect(selectionRange(root, selection)).toEqual({ start: 27, end: 36 });
  });

  it('maps a selection across pieces and lines', () => {
    const selection = select(textOf(root, 5), 4, textOf(root, 23), 3);

    expect(selectionRange(root, selection)).toEqual({ start: 9, end: 26 });
  });

  it('snaps a point inside a number tag to the next piece', () => {
    const tag = root.querySelector('button')!.firstChild!;
    const selection = select(tag, 1, textOf(root, 17), 4);

    expect(selectionRange(root, selection)).toEqual({ start: 17, end: 21 });
  });

  it('snaps a point on a line element to the piece at that position', () => {
    const secondLine = root.querySelectorAll('p')[1];
    const selection = select(secondLine, 0, textOf(root, 23), 3);

    expect(selectionRange(root, selection)).toEqual({ start: 23, end: 26 });
  });

  it('ignores an empty selection and one outside the view', () => {
    const outside = document.createElement('p');
    outside.textContent = 'elsewhere';
    document.body.appendChild(outside);

    expect(selectionRange(root, select(textOf(root, 0), 2, textOf(root, 0), 2))).toBeNull();
    expect(selectionRange(root, select(outside.firstChild!, 0, outside.firstChild!, 4))).toBeNull();
    outside.remove();
  });
});
