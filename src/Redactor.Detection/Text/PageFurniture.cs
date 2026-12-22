using System.Text;

namespace Redactor.Detection.Text;

/// <summary>
/// Finds running headers and footers: lines near the top or bottom of a page whose text, with digits ignored,
/// also appears near the top or bottom of another page ("Page 2 of 4", the agency's letterhead). A value that
/// continues on the next page is interrupted by them in reading order, so detectors search a
/// <see cref="BodyView"/> without them and get the value back as separate ranges.
/// </summary>
public static class PageFurniture
{
    /// <summary>How many lines at the top and at the bottom of each page are considered.</summary>
    public const int MaxLines = 4;

    public static IReadOnlyList<CharRange> Find(TextLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var pages = layout.Text.Pages.Select(p => layout.LinesOnPage(p.PageNumber)).Where(l => l.Count > 0).ToList();
        if (pages.Count < 2)
        {
            return [];
        }

        var top = pages.Select(lines => lines.Take(MaxLines).ToList()).ToList();
        var bottom = pages.Select(lines => lines.Skip(Math.Max(0, lines.Count - MaxLines)).ToList()).ToList();

        var found = new List<CharRange>();
        foreach (var region in new[] { top, bottom })
        {
            var keys = region.Select(lines => lines.Select(l => Key(layout.LineText(l))).ToHashSet(StringComparer.Ordinal)).ToList();
            for (var p = 0; p < region.Count; p++)
            {
                foreach (var line in region[p])
                {
                    var key = Key(layout.LineText(line));
                    if (keys.Where((_, other) => other != p).Any(k => k.Contains(key)))
                    {
                        found.Add(new CharRange(line.CharStart, line.CharEnd));
                    }
                }
            }
        }

        return found.Distinct().OrderBy(r => r.Start).ToList();
    }

    /// <summary>The canonical text without running headers and footers.</summary>
    public static TextView BodyView(TextLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return TextView.Without(layout.Text.Text, Find(layout));
    }

    private static string Key(string line)
    {
        var sb = new StringBuilder(line.Length);
        foreach (var c in line)
        {
            sb.Append(char.IsDigit(c) ? '#' : c);
        }

        return sb.ToString();
    }
}
