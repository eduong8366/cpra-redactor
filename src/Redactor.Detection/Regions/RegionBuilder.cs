using Redactor.Detection.Text;

namespace Redactor.Detection.Regions;

/// <summary>A rectangle on a page, in PDF user space (points, origin at the bottom left, before rotation).</summary>
public sealed record PageRegion(int PageNumber, BoundingBox Box);

/// <summary>
/// Turns text ranges into page rectangles. Uses letter boxes rather than word boxes, so that only the value
/// is covered when it shares a word with its label (<c>SSN:123-45-6789</c>). Emits one rectangle per line
/// the range touches, so a value that wraps or continues on the next page gets one rectangle per piece.
/// </summary>
public static class RegionBuilder
{
    public static IReadOnlyList<PageRegion> Build(TextLayout layout, IEnumerable<CharRange> segments)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(segments);
        var letters = layout.Text.Letters;
        var regions = new List<PageRegion>();

        foreach (var segment in segments)
        {
            var i = FirstEndingAfter(letters, segment.Start);
            int? currentLine = null;
            BoundingBox box = default;
            var page = 0;

            for (; i < letters.Count && letters[i].CharStart < segment.End; i++)
            {
                var letter = letters[i];
                var word = layout.WordAt(letter.CharStart);
                var line = word < 0 ? -1 : layout.LineOfWord(word);
                if (currentLine == line)
                {
                    box = BoundingBox.Union(box, letter.Box);
                    continue;
                }

                if (currentLine is not null)
                {
                    regions.Add(new PageRegion(page, box));
                }

                currentLine = line;
                box = letter.Box;
                page = letter.PageNumber;
            }

            if (currentLine is not null)
            {
                regions.Add(new PageRegion(page, box));
            }
        }

        return regions;
    }

    public static IReadOnlyList<PageRegion> Build(CanonicalText text, IEnumerable<CharRange> segments) =>
        Build(new TextLayout(text), segments);

    private static int FirstEndingAfter(IReadOnlyList<TextLetter> letters, int offset)
    {
        int lo = 0, hi = letters.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (letters[mid].CharEnd <= offset)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
