namespace Redactor.Detection.Text;

/// <summary>
/// Turns what a reviewer marked by hand into text ranges: a selection in the extracted text, or a box drawn
/// on a page. The ranges follow the same rules as detector output, so occurrence groups, regions and the
/// export treat manual redactions like any other suggestion.
/// </summary>
public static class ManualSelection
{
    /// <summary>
    /// The ranges a text selection covers: leading and trailing whitespace trimmed, and split at page breaks
    /// so no range holds a page separator. Empty when the selection holds only whitespace.
    /// </summary>
    public static IReadOnlyList<CharRange> FromRange(CanonicalText text, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, text.Text.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, end);

        var ranges = new List<CharRange>();
        var pieceStart = start;
        for (var i = start; i <= end; i++)
        {
            if (i == end || text.Text[i] == CanonicalText.PageSeparator)
            {
                AddTrimmed(text.Text, pieceStart, i, ranges);
                pieceStart = i + 1;
            }
        }

        return ranges;
    }

    /// <summary>
    /// The ranges of the letters inside a box on one page. A letter counts when its centre is inside the box.
    /// Letters that follow each other in reading order form one range, so a box over two lines of one
    /// paragraph is one range and a box over a table column is one range per cell. Empty when the box holds
    /// no text (a signature or a photo): the box itself is then the only thing redacted.
    /// </summary>
    public static IReadOnlyList<CharRange> FromArea(CanonicalText text, int pageNumber, BoundingBox area)
    {
        ArgumentNullException.ThrowIfNull(text);
        var letters = text.Letters;
        var ranges = new List<CharRange>();
        var runStart = -1;
        var runEnd = -1;
        var previous = -2;

        for (var i = 0; i < letters.Count; i++)
        {
            var letter = letters[i];
            if (letter.PageNumber != pageNumber || !Contains(area, letter.Box))
            {
                continue;
            }

            if (i == previous + 1 && runStart >= 0)
            {
                runEnd = letter.CharEnd;
            }
            else
            {
                if (runStart >= 0)
                {
                    ranges.Add(new CharRange(runStart, runEnd));
                }

                runStart = letter.CharStart;
                runEnd = letter.CharEnd;
            }

            previous = i;
        }

        if (runStart >= 0)
        {
            ranges.Add(new CharRange(runStart, runEnd));
        }

        return ranges;
    }

    private static bool Contains(BoundingBox area, BoundingBox letter)
    {
        var x = (letter.X0 + letter.X1) / 2;
        var y = (letter.Y0 + letter.Y1) / 2;
        return x >= area.X0 && x <= area.X1 && y >= area.Y0 && y <= area.Y1;
    }

    private static void AddTrimmed(string text, int start, int end, List<CharRange> ranges)
    {
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        if (end > start)
        {
            ranges.Add(new CharRange(start, end));
        }
    }
}
