using System.Text;
using System.Text.RegularExpressions;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Text;

namespace Redactor.SyntheticData.Generation;

internal enum LocateProblemKind
{
    /// <summary>The value does not appear in the extracted text: extraction or reading order broke it up.</summary>
    NotFound,

    /// <summary>The value appears fewer times than it was written.</summary>
    TooFew,

    /// <summary>The value also appears where it was not labeled, so occurrences cannot be told apart.</summary>
    TooMany,
}

internal sealed record LocateProblem(string DocumentId, LocateProblemKind Kind, string Category, string Text, int Expected, int Found);

internal sealed record LocateResult(IReadOnlyList<GoldLabel> Labels, IReadOnlyList<LocateProblem> Problems);

/// <summary>
/// Finds labeled values in the canonical text that PdfPig produced, which is where the evaluation needs them.
/// <list type="bullet">
/// <item>A space in the value matches a word or line separator, so wrapped values are found.</item>
/// <item>
/// A space may also match a page break together with the running footer and header around it (up to
/// <see cref="MaxFurnitureLines"/> whole lines on each side). That stretch is left out of the label's segments.
/// </item>
/// <item>
/// Inside a word, a line break may follow a hyphen ("Ruiz-" / "Delgado") or fall anywhere when the word was
/// too long for its table cell ("annemar" / "ie.jefferson@…").
/// </item>
/// <item>Matches must start and end on word boundaries and are case-sensitive.</item>
/// <item>Longer values claim their text first, so "Lopez" inside "Maria Lopez" is not counted twice.</item>
/// <item>Each value must be found exactly as many times as it was labeled; anything else is a problem.</item>
/// </list>
/// </summary>
internal static class LabelLocator
{
    public const int MaxFurnitureLines = 4;

    private const string Gap = "gap";
    private const string HyphenBreak = "hb";
    private const string WordBreak = "wb";

    // Optional footer lines, the page separator, optional header lines: "\nfooter\nPage 1 of 2\fCity…\nDept…\n".
    private static readonly string PageGap =
        $@"(?<{Gap}>(?:\n[^\n\f]*){{0,{MaxFurnitureLines}}}\f(?:[^\n\f]*\n){{0,{MaxFurnitureLines}}})";

    private static readonly string AfterHyphen = $"(?:(?<{HyphenBreak}>\\n)|{PageGap})?";

    private static readonly string InsideWord = $"(?<{WordBreak}>\\n)?";

    public static LocateResult Locate(string documentId, CanonicalText canonical, IReadOnlyList<PendingLabel> pending)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        ArgumentNullException.ThrowIfNull(pending);
        var claimed = new List<CharRange>();
        var located = new List<(List<CharRange> Segments, PendingLabel Label, int Occurrence, Match Match)>();
        var problems = new List<LocateProblem>();

        var groups = pending
            .GroupBy(p => Normalize(p.Text), StringComparer.Ordinal)
            .OrderByDescending(g => g.Key.Length)
            .ThenBy(g => g.Key, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var labels = group.ToList();
            var matches = Pattern(group.Key).Matches(canonical.Text)
                .Where(m => !claimed.Any(c => c.Overlaps(new CharRange(m.Index, m.Index + m.Length))))
                .ToList();

            if (matches.Count != labels.Count)
            {
                var kind = matches.Count == 0 ? LocateProblemKind.NotFound
                    : matches.Count < labels.Count ? LocateProblemKind.TooFew
                    : LocateProblemKind.TooMany;
                problems.Add(new LocateProblem(documentId, kind, labels[0].Category, group.Key, labels.Count, matches.Count));
                continue;
            }

            // Occurrences are numbered in reading order. Templates write values top to bottom, so the k-th
            // written label takes the k-th match.
            for (var i = 0; i < matches.Count; i++)
            {
                claimed.Add(new CharRange(matches[i].Index, matches[i].Index + matches[i].Length));
                located.Add((Segments(matches[i]), labels[i], i + 1, matches[i]));
            }
        }

        var gold = located
            .OrderBy(l => l.Segments[0].Start)
            .Select((l, index) => new GoldLabel(
                documentId,
                $"{documentId}-{index + 1:D2}",
                l.Label.Category,
                l.Label.Sensitive,
                Normalize(l.Label.Text),
                l.Occurrence,
                l.Segments[0].Start,
                l.Segments[^1].End,
                l.Segments,
                PageAt(canonical, l.Segments[0].Start),
                PageAt(canonical, l.Segments[^1].End - 1),
                Tags(l.Label.Tags, canonical, l.Segments, l.Match)))
            .ToList();

        return new LocateResult(gold, problems);
    }

    /// <summary>The text the segments hold, as one string (segments joined by a line break).</summary>
    public static string SegmentText(CanonicalText canonical, IEnumerable<CharRange> segments)
    {
        ArgumentNullException.ThrowIfNull(canonical);
        return string.Join(CanonicalText.LineSeparator, segments.Select(s => canonical.Slice(s.Start, s.End)));
    }

    /// <summary>
    /// The label's text in comparable form: a line or page break straight after a hyphen is removed, and other
    /// runs of whitespace become one space.
    /// </summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sb = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                // "Ruiz-\nDelgado" is "Ruiz-Delgado": a break straight after a hyphen is not a space.
                var afterHyphen = sb.Length > 0 && sb[^1] == '-' && !pendingSpace && (c == CanonicalText.LineSeparator || c == CanonicalText.PageSeparator);
                pendingSpace |= !afterHyphen;
                continue;
            }

            if (pendingSpace && sb.Length > 0)
            {
                sb.Append(' ');
            }

            pendingSpace = false;
            sb.Append(c);
        }

        return sb.ToString();
    }

    private static Regex Pattern(string normalized)
    {
        var sb = new StringBuilder();
        if (char.IsLetterOrDigit(normalized[0]))
        {
            sb.Append(@"(?<![\p{L}\p{N}])");
        }

        for (var i = 0; i < normalized.Length; i++)
        {
            var c = normalized[i];
            if (c == ' ')
            {
                sb.Append("(?:[ \\n]|").Append(PageGap).Append(')');
                continue;
            }

            sb.Append(Regex.Escape(c.ToString()));
            if (i + 1 < normalized.Length && normalized[i + 1] != ' ')
            {
                // Inside a word: a line breaks after a hyphen, or anywhere when the word is too long for its cell.
                sb.Append(c == '-' ? AfterHyphen : InsideWord);
            }
        }

        if (char.IsLetterOrDigit(normalized[^1]))
        {
            sb.Append(@"(?![\p{L}\p{N}])");
        }

        return new Regex(sb.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }

    /// <summary>The match without its page gaps.</summary>
    private static List<CharRange> Segments(Match match)
    {
        var segments = new List<CharRange>();
        var start = match.Index;
        foreach (var gap in match.Groups[Gap].Captures.Cast<Capture>().OrderBy(c => c.Index))
        {
            if (gap.Index > start)
            {
                segments.Add(new CharRange(start, gap.Index));
            }

            start = gap.Index + gap.Length;
        }

        segments.Add(new CharRange(start, match.Index + match.Length));
        return segments;
    }

    private static int PageAt(CanonicalText canonical, int offset)
    {
        foreach (var page in canonical.Pages)
        {
            if (offset >= page.CharStart && offset < page.CharEnd)
            {
                return page.PageNumber;
            }
        }

        throw new InvalidOperationException($"Offset {offset} is not on any page.");
    }

    private static List<string> Tags(IReadOnlyList<string> written, CanonicalText canonical, List<CharRange> segments, Match match)
    {
        var tags = new List<string>(written);
        if (segments.Any(s => canonical.Slice(s.Start, s.End).Contains(CanonicalText.LineSeparator, StringComparison.Ordinal)))
        {
            tags.Add(LabelTags.LineWrapped);
        }

        if (segments.Count > 1)
        {
            tags.Add(LabelTags.PageSpanning);
        }

        if (match.Groups[HyphenBreak].Success)
        {
            tags.Add(LabelTags.HyphenBreak);
        }

        if (match.Groups[WordBreak].Success)
        {
            tags.Add(LabelTags.WordBreak);
        }

        return tags.Distinct().Order(StringComparer.Ordinal).ToList();
    }
}
