namespace Redactor.Detection.Text;

/// <summary>A line in reading order: its words, its text range and the box around it.</summary>
/// <param name="FirstWord">Index of the line's first word in <see cref="CanonicalText.Words"/>.</param>
public sealed record TextLine(int PageNumber, int LineIndex, int FirstWord, int WordCount, int CharStart, int CharEnd, BoundingBox Box);

/// <summary>
/// Lookups over a <see cref="CanonicalText"/> that detectors need: which word or line holds an offset, and
/// what lies to the left on the same row or above in the same column (labels and table headers).
/// </summary>
public sealed class TextLayout
{
    private readonly int[] lineOfWord;
    private readonly Dictionary<int, List<TextLine>> linesByPage = [];

    public TextLayout(CanonicalText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        lineOfWord = new int[text.Words.Count];

        var lines = new List<TextLine>();
        var i = 0;
        while (i < text.Words.Count)
        {
            var first = text.Words[i];
            var j = i;
            var box = first.Box;
            while (j + 1 < text.Words.Count && text.Words[j + 1].PageNumber == first.PageNumber && text.Words[j + 1].LineIndex == first.LineIndex)
            {
                j++;
                box = BoundingBox.Union(box, text.Words[j].Box);
            }

            var line = new TextLine(first.PageNumber, first.LineIndex, i, j - i + 1, first.CharStart, text.Words[j].CharEnd, box);
            for (var k = i; k <= j; k++)
            {
                lineOfWord[k] = lines.Count;
            }

            lines.Add(line);
            if (!linesByPage.TryGetValue(line.PageNumber, out var pageLines))
            {
                pageLines = [];
                linesByPage[line.PageNumber] = pageLines;
            }

            pageLines.Add(line);
            i = j + 1;
        }

        Lines = lines;
    }

    public CanonicalText Text { get; }

    /// <summary>All lines in reading order.</summary>
    public IReadOnlyList<TextLine> Lines { get; }

    public IReadOnlyList<TextLine> LinesOnPage(int pageNumber) =>
        linesByPage.TryGetValue(pageNumber, out var lines) ? lines : [];

    /// <summary>Index of the word that contains <paramref name="offset"/>, or -1 for a separator.</summary>
    public int WordAt(int offset)
    {
        var words = Text.Words;
        int lo = 0, hi = words.Count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >>> 1;
            if (words[mid].CharEnd <= offset)
            {
                lo = mid + 1;
            }
            else if (words[mid].CharStart > offset)
            {
                hi = mid - 1;
            }
            else
            {
                return mid;
            }
        }

        return -1;
    }

    /// <summary>Index into <see cref="Lines"/> of the line holding word <paramref name="wordIndex"/>.</summary>
    public int LineOfWord(int wordIndex) => lineOfWord[wordIndex];

    public string LineText(TextLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Text.Slice(line.CharStart, line.CharEnd);
    }

    /// <summary>
    /// The box around the words of <paramref name="range"/> that lie on the same line as its first word, or
    /// null when the range holds no word.
    /// </summary>
    public (int Page, BoundingBox Box)? FirstLineBox(CharRange range)
    {
        var first = -1;
        for (var offset = range.Start; offset < range.End && first < 0; offset++)
        {
            first = WordAt(offset);
        }

        if (first < 0)
        {
            return null;
        }

        var word = Text.Words[first];
        var box = word.Box;
        for (var w = first + 1; w < Text.Words.Count; w++)
        {
            var next = Text.Words[w];
            if (next.CharStart >= range.End || next.PageNumber != word.PageNumber || next.LineIndex != word.LineIndex)
            {
                break;
            }

            box = BoundingBox.Union(box, next.Box);
        }

        return (word.PageNumber, box);
    }

    /// <summary>
    /// Words to the left of the range on the same visual row, nearest last: the label of a form field laid
    /// out in two columns. Empty when nothing is to the left.
    /// </summary>
    public string RowLabel(CharRange range, int maxWords = 6)
    {
        if (FirstLineBox(range) is not { } found)
        {
            return string.Empty;
        }

        var (page, box) = found;

        var middle = (box.Y0 + box.Y1) / 2;
        var left = LinesOnPage(page)
            .SelectMany(l => Enumerable.Range(l.FirstWord, l.WordCount))
            .Select(i => Text.Words[i])
            .Where(w => w.CharEnd <= range.Start || w.CharStart >= range.End)
            .Where(w => w.Box.X1 <= box.X0 + 1 && w.Box.Y0 <= middle && middle <= w.Box.Y1)
            .OrderBy(w => w.Box.X0)
            .TakeLast(maxWords)
            .Select(w => Text.Slice(w.CharStart, w.CharEnd));

        return string.Join(' ', left);
    }

    /// <summary>
    /// The header of the table column the range sits in. Walking up the lines above that overlap it
    /// horizontally, lines with digits are taken as data cells (whole values or the wrapped part of one) and
    /// skipped; the first line without digits is the header, together with the line above it when the
    /// header wraps. Stops at a line wider than half the page, which is running text rather than a table cell.
    /// </summary>
    public string ColumnHeader(CharRange range, int maxLinesUp = 30)
    {
        if (FirstLineBox(range) is not { } found)
        {
            return string.Empty;
        }

        var (page, box) = found;

        var pageWidth = Text.Pages[page - 1].Width;
        var above = LinesOnPage(page)
            .Where(l => l.CharEnd <= range.Start && l.Box.Y0 >= box.Y1 - 1 && l.Box.X0 < box.X1 && box.X0 < l.Box.X1)
            .OrderBy(l => l.Box.Y0)
            .Take(maxLinesUp)
            .ToList();

        for (var i = 0; i < above.Count; i++)
        {
            var line = above[i];
            if (line.Box.Width > pageWidth / 2)
            {
                return string.Empty;
            }

            var text = LineText(line);
            if (text.Any(char.IsDigit))
            {
                continue;
            }

            // A wrapped header: the next line up, if it sits right on top of this one.
            if (i + 1 < above.Count
                && above[i + 1].Box.Y0 - line.Box.Y1 < line.Box.Height
                && above[i + 1].Box.Width <= pageWidth / 2
                && !LineText(above[i + 1]).Any(char.IsDigit))
            {
                return LineText(above[i + 1]) + " " + text;
            }

            return text;
        }

        return string.Empty;
    }

    /// <summary>
    /// True when line <paramref name="next"/> continues the text of <paramref name="previous"/> inside the same
    /// table cell: the previous line is a single word, and the next line starts directly below it at the same
    /// left edge. Used to rejoin a word that a narrow cell broke without a hyphen.
    /// </summary>
    public bool IsCellContinuation(TextLine previous, TextLine next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);
        if (previous.PageNumber != next.PageNumber || previous.WordCount != 1)
        {
            return false;
        }

        var a = Text.Words[previous.FirstWord].Box;
        var b = Text.Words[next.FirstWord].Box;
        var below = b.Y1 <= a.Y0 + (a.Height / 2) && a.Y0 - b.Y1 < a.Height;
        return below && Math.Abs(a.X0 - b.X0) <= 2;
    }
}
