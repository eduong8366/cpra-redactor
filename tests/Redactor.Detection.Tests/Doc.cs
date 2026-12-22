using Redactor.Detection.Text;

namespace Redactor.Detection.Tests;

/// <summary>Builds canonical text with simple geometry: letters 6 pt wide and 10 pt tall, lines 12 pt apart.</summary>
internal static class Doc
{
    public const double CharWidth = 6;
    public const double LineHeight = 12;
    public const double Top = 760;
    public const double Margin = 72;

    /// <summary>A line whose first letter starts at <paramref name="x"/>, on baseline <paramref name="y"/>.</summary>
    public static SourceLine Line(string text, double x = Margin, double y = Top)
    {
        var words = new List<SourceWord>();
        var offset = 0;
        foreach (var word in text.Split(' '))
        {
            if (word.Length > 0)
            {
                var start = x + (offset * CharWidth);
                words.Add(new SourceWord(word.Select((c, i) =>
                    new SourceLetter(c.ToString(), new BoundingBox(start + (i * CharWidth), y, start + ((i + 1) * CharWidth), y + 10))).ToList()));
            }

            offset += word.Length + 1;
        }

        return new SourceLine(words);
    }

    public static SourcePage Page(int number, params SourceLine[] lines) => new(number, 612, 792, 0, lines);

    /// <summary>One page of lines stacked down the left margin.</summary>
    public static CanonicalText Lines(params string[] lines) =>
        CanonicalTextBuilder.Build([Page(1, lines.Select((l, i) => Line(l, Margin, Top - (i * LineHeight))).ToArray())]);

    /// <summary>Pages of lines stacked down the left margin.</summary>
    public static CanonicalText Pages(params string[][] pages) =>
        CanonicalTextBuilder.Build(pages.Select((lines, p) => Page(p + 1, lines.Select((l, i) => Line(l, Margin, Top - (i * LineHeight))).ToArray())));

    public static string Slice(CanonicalText text, IEnumerable<CharRange> segments) =>
        string.Join("|", segments.Select(s => text.Slice(s.Start, s.End)));
}
