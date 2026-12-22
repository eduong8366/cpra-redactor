namespace Redactor.Detection.Text;

public enum LocateMethod
{
    /// <summary>The value was not found; the caller records it as unlocatable.</summary>
    NotFound = 0,

    /// <summary>Found as written, after whitespace, quotes, dashes and line-end hyphens were normalized.</summary>
    Exact = 1,

    /// <summary>Found when letter case was ignored.</summary>
    IgnoreCase = 2,

    /// <summary>Found within the allowed edit distance.</summary>
    Fuzzy = 3,
}

/// <param name="Segments">The canonical ranges of the value; empty when not found.</param>
/// <param name="EditDistance">Edits between the value and the text found (0 unless fuzzy).</param>
/// <param name="Candidates">How many places matched equally well before the context chose one.</param>
public sealed record SpanLocation(LocateMethod Method, IReadOnlyList<CharRange> Segments, int EditDistance, int Candidates)
{
    public static SpanLocation NotFound { get; } = new(LocateMethod.NotFound, [], 0, 0);

    public bool Found => Method != LocateMethod.NotFound;
}

/// <summary>
/// Finds a value quoted by a detector that does not return offsets (the AI detector returns the text it saw).
/// Both sides are normalized first: whitespace runs become one space, typographic quotes and dashes become
/// plain ones, a line break straight after a hyphen is dropped, and running headers and footers are left
/// out, so a value that continues on the next page is found and returned as several ranges. Then:
/// <list type="number">
/// <item>an exact match on word boundaries, using <c>contextBefore</c> to choose between repeats;</item>
/// <item>the same, ignoring case;</item>
/// <item>the closest match within an edit distance of 10% of the value's length (a word that a narrow table
/// cell broke across lines, or a character the model changed).</item>
/// </list>
/// </summary>
public static class SpanLocator
{
    public const double MaxEditRatio = 0.10;

    public static SpanLocation Locate(TextLayout layout, string value, string? contextBefore = null, CharRange? within = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return Locate(PageFurniture.BodyView(layout), value, contextBefore, within);
    }

    /// <param name="body">The view to search, usually <see cref="PageFurniture.BodyView"/>.</param>
    /// <param name="within">Search only this canonical range, such as the chunk the value came from.</param>
    public static SpanLocation Locate(TextView body, string value, string? contextBefore = null, CharRange? within = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(value);
        var needle = Normalize(value);
        if (needle.Length == 0)
        {
            return SpanLocation.NotFound;
        }

        var view = NormalizedView(body);
        var (lo, hi) = Bounds(view, within);
        var text = view.Text;

        foreach (var (comparison, method) in new[] { (StringComparison.Ordinal, LocateMethod.Exact), (StringComparison.OrdinalIgnoreCase, LocateMethod.IgnoreCase) })
        {
            var hits = new List<int>();
            for (var from = lo; from <= hi - needle.Length;)
            {
                var i = text.IndexOf(needle, from, hi - from, comparison);
                if (i < 0)
                {
                    break;
                }

                if (OnWordBoundaries(text, i, needle.Length))
                {
                    hits.Add(i);
                }

                from = i + 1;
            }

            if (hits.Count > 0)
            {
                var chosen = Choose(text, hits, contextBefore);
                return new SpanLocation(method, view.ToSegments(chosen, chosen + needle.Length), 0, hits.Count);
            }
        }

        var maxDistance = (int)Math.Floor(needle.Length * MaxEditRatio);
        if (maxDistance == 0)
        {
            return SpanLocation.NotFound;
        }

        return Fuzzy(view, needle, lo, hi, maxDistance) is { } fuzzy
            ? new SpanLocation(LocateMethod.Fuzzy, view.ToSegments(fuzzy.Start, fuzzy.End), fuzzy.Distance, 1)
            : SpanLocation.NotFound;
    }

    /// <summary>The comparable form of a value or context: see the class summary.</summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var builder = TextView.Identity(value).Derive();
        NormalizeInto(value, builder);
        return builder.Build().Text;
    }

    private static TextView NormalizedView(TextView body)
    {
        var builder = body.Derive();
        NormalizeInto(body.Text, builder);
        return builder.Build();
    }

    private static void NormalizeInto(string source, TextView.Builder builder)
    {
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (!char.IsWhiteSpace(c))
            {
                builder.Append(Plain(c), i);
                i++;
                continue;
            }

            var runStart = i;
            var lineBreak = false;
            while (i < source.Length && char.IsWhiteSpace(source[i]))
            {
                lineBreak |= source[i] is '\n' or '\f';
                i++;
            }

            var afterHyphen = builder.Length > 0 && builder[builder.Length - 1] == '-';
            if (lineBreak && afterHyphen && i < source.Length && char.IsLetter(source[i]))
            {
                continue;
            }

            if (builder.Length > 0 && i < source.Length)
            {
                builder.Append(' ', runStart);
            }
        }
    }

    private static char Plain(char c) => c switch
    {
        '\u2018' or '\u2019' or '\u201A' or '\u201B' or '\u2032' => '\'',
        '\u201C' or '\u201D' or '\u201E' or '\u201F' or '\u2033' => '"',
        '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2212' => '-',
        '\u00A0' => ' ',
        _ => c,
    };

    private static (int Lo, int Hi) Bounds(TextView view, CharRange? within)
    {
        if (within is not { } range)
        {
            return (0, view.Text.Length);
        }

        var lo = 0;
        while (lo < view.Text.Length && (view.ToCanonical(lo) is var c && (c == TextView.Inserted || c < range.Start)))
        {
            lo++;
        }

        var hi = view.Text.Length;
        while (hi > lo && (view.ToCanonical(hi - 1) is var c && (c == TextView.Inserted || c >= range.End)))
        {
            hi--;
        }

        return (lo, hi);
    }

    private static bool OnWordBoundaries(string text, int start, int length)
    {
        var end = start + length;
        var startOk = start == 0 || !char.IsLetterOrDigit(text[start]) || !char.IsLetterOrDigit(text[start - 1]);
        var endOk = end == text.Length || !char.IsLetterOrDigit(text[end - 1]) || !char.IsLetterOrDigit(text[end]);
        return startOk && endOk;
    }

    /// <summary>The hit whose preceding text ends closest to the context; the first hit without context.</summary>
    private static int Choose(string text, List<int> hits, string? contextBefore)
    {
        if (hits.Count == 1 || string.IsNullOrWhiteSpace(contextBefore))
        {
            return hits[0];
        }

        var context = Normalize(contextBefore).Trim();
        var best = hits[0];
        var bestGap = int.MaxValue;
        foreach (var hit in hits)
        {
            var windowStart = Math.Max(0, hit - context.Length - 40);
            var at = text.LastIndexOf(context, hit, hit - windowStart, StringComparison.OrdinalIgnoreCase);
            if (at >= 0 && hit - (at + context.Length) < bestGap)
            {
                bestGap = hit - (at + context.Length);
                best = hit;
            }
        }

        return best;
    }

    /// <summary>Approximate substring search (Sellers): the end with the fewest edits, then the earliest.</summary>
    private static (int Start, int End, int Distance)? Fuzzy(TextView view, string needle, int lo, int hi, int maxDistance)
    {
        var text = view.Text;
        var m = needle.Length;
        var pattern = needle.ToLowerInvariant();
        var dist = new int[m + 1];
        var start = new int[m + 1];
        var nextDist = new int[m + 1];
        var nextStart = new int[m + 1];
        for (var k = 0; k <= m; k++)
        {
            dist[k] = k;
            start[k] = lo;
        }

        (int Start, int End, int Distance)? best = null;
        for (var j = lo; j < hi; j++)
        {
            var t = char.ToLowerInvariant(text[j]);
            nextDist[0] = 0;
            nextStart[0] = j + 1;
            for (var k = 1; k <= m; k++)
            {
                var substitute = dist[k - 1] + (pattern[k - 1] == t ? 0 : 1);
                var substituteStart = start[k - 1];
                var extraText = dist[k] + 1;
                var missingChar = nextDist[k - 1] + 1;
                if (substitute <= extraText && substitute <= missingChar)
                {
                    nextDist[k] = substitute;
                    nextStart[k] = substituteStart;
                }
                else if (extraText <= missingChar)
                {
                    nextDist[k] = extraText;
                    nextStart[k] = start[k];
                }
                else
                {
                    nextDist[k] = missingChar;
                    nextStart[k] = nextStart[k - 1];
                }
            }

            if (nextDist[m] <= maxDistance && (best is null || nextDist[m] < best.Value.Distance))
            {
                best = (nextStart[m], j + 1, nextDist[m]);
            }

            (dist, nextDist) = (nextDist, dist);
            (start, nextStart) = (nextStart, start);
        }

        return best;
    }
}
