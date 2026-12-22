using System.Text;

namespace Redactor.Detection.Text;

/// <summary>
/// A derived string that detectors search, with every character mapped back to the canonical text. A view can
/// leave text out (running headers and footers) or insert characters (a space where text was removed), so a
/// match in the view becomes one or more ranges of the canonical text: see <see cref="ToSegments"/>.
/// </summary>
public sealed class TextView
{
    /// <summary>Marks a character that the view inserted; it maps to nothing in the canonical text.</summary>
    public const int Inserted = -1;

    private readonly int[] map;

    private TextView(string canonical, string text, int[] map)
    {
        Canonical = canonical;
        Text = text;
        this.map = map;
    }

    /// <summary>The canonical text the view was built from.</summary>
    public string Canonical { get; }

    public string Text { get; }

    /// <summary>The canonical offset of view character <paramref name="index"/>, or <see cref="Inserted"/>.</summary>
    public int ToCanonical(int index) => map[index];

    /// <summary>The whole canonical text, unchanged.</summary>
    public static TextView Identity(string canonical)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        return new TextView(canonical, canonical, Enumerable.Range(0, canonical.Length).ToArray());
    }

    /// <summary>
    /// The canonical text without the given ranges. Each removed stretch, together with the whitespace around
    /// it, becomes one inserted line break, so words on either side stay separated.
    /// </summary>
    public static TextView Without(string canonical, IEnumerable<CharRange> removed)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        ArgumentNullException.ThrowIfNull(removed);
        var cut = new bool[canonical.Length];
        foreach (var range in removed)
        {
            for (var i = range.Start; i < range.End; i++)
            {
                cut[i] = true;
            }
        }

        var builder = new Builder(canonical);
        var i0 = 0;
        while (i0 < canonical.Length)
        {
            if (!cut[i0])
            {
                builder.Append(canonical[i0], i0);
                i0++;
                continue;
            }

            // Drop the removed stretch and the whitespace on both sides, then put one line break in their place.
            builder.TrimTrailingWhitespace();
            while (i0 < canonical.Length && (cut[i0] || char.IsWhiteSpace(canonical[i0])))
            {
                i0++;
            }

            if (builder.Length > 0 && i0 < canonical.Length)
            {
                builder.Append(CanonicalText.LineSeparator, Inserted);
            }
        }

        return builder.Build();
    }

    /// <summary>
    /// The canonical ranges behind view range <c>[start, end)</c>. Characters that are only a word or line
    /// separator apart stay in one range; a page break or removed text between them starts a new range.
    /// Ranges never start or end with whitespace.
    /// </summary>
    public IReadOnlyList<CharRange> ToSegments(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, Text.Length);
        var segments = new List<CharRange>();
        int segStart = -1, last = -1;
        for (var i = start; i < end; i++)
        {
            var c = map[i];
            if (c == Inserted || char.IsWhiteSpace(Canonical[c]))
            {
                continue;
            }

            if (segStart < 0)
            {
                segStart = c;
            }
            else if (!OnlySeparatorsBetween(last, c))
            {
                segments.Add(new CharRange(segStart, last + 1));
                segStart = c;
            }

            last = c;
        }

        if (segStart >= 0)
        {
            segments.Add(new CharRange(segStart, last + 1));
        }

        return segments;
    }

    /// <summary>A view of this view: each character of the new view maps through this one.</summary>
    public Builder Derive() => new(Canonical, this);

    private bool OnlySeparatorsBetween(int a, int b)
    {
        if (b <= a)
        {
            return false;
        }

        for (var i = a + 1; i < b; i++)
        {
            if (Canonical[i] is not (CanonicalText.WordSeparator or CanonicalText.LineSeparator))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds a view one character at a time.</summary>
    public sealed class Builder
    {
        private readonly string canonical;
        private readonly TextView? parent;
        private readonly StringBuilder text = new();
        private readonly List<int> map = [];

        internal Builder(string canonical, TextView? parent = null)
        {
            this.canonical = canonical;
            this.parent = parent;
        }

        public int Length => text.Length;

        public char this[int index] => text[index];

        /// <param name="source">
        /// The source offset: in the parent view when derived, otherwise in the canonical text. <see cref="Inserted"/> for an inserted character.
        /// </param>
        public void Append(char c, int source)
        {
            text.Append(c);
            map.Add(source == Inserted || parent is null ? source : parent.map[source]);
        }

        public void TrimTrailingWhitespace()
        {
            while (text.Length > 0 && char.IsWhiteSpace(text[^1]))
            {
                text.Length--;
                map.RemoveAt(map.Count - 1);
            }
        }

        public TextView Build() => new(canonical, text.ToString(), [.. map]);
    }
}
