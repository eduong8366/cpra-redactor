using System.Text;

namespace Redactor.Application.Exports;

/// <summary>
/// Decides how often each redacted value may still appear in an export. A value can legitimately remain:
/// the reviewer may have rejected another occurrence of the same name, or a redacted phone number may also be
/// part of a longer kept text. So the checks compare counts: a value found more often in the export than in
/// the original, less the occurrences that were redacted, has leaked.
/// </summary>
public sealed class LeakCounter
{
    /// <summary>Shorter values are skipped by the byte scan: two or three letters match by chance in binary data.</summary>
    public const int MinRawLength = 4;

    private readonly Dictionary<string, int> _redactedCounts = new(StringComparer.Ordinal);

    public LeakCounter(VerificationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var kept = Blank(input.CanonicalText, input.RedactedRanges);
        var original = Squash(input.CanonicalText);
        var keptSquashed = Squash(kept);

        // Values in squashed form (no whitespace, case folded), each with the suggestions that hold it.
        var bySquashed = new Dictionary<string, List<long>>(StringComparer.Ordinal);
        foreach (var value in input.Values)
        {
            var squashed = Squash(value.Text);
            if (squashed.Length == 0)
            {
                continue;
            }

            if (!bySquashed.TryGetValue(squashed, out var ids))
            {
                bySquashed[squashed] = ids = [];
                _redactedCounts[squashed] = Math.Max(0, Count(original, squashed) - Count(keptSquashed, squashed));
            }

            ids.Add(value.SuggestionId);
        }

        Values = bySquashed.Select(p => new CountedValue(p.Key, p.Value)).ToList();

        // Tokens for the byte scan: each value with single spaces, and its longer words, which a PDF writer may
        // draw one at a time. Counted in the kept text the same way.
        var tokens = new Dictionary<string, List<long>>(StringComparer.Ordinal);
        foreach (var value in input.Values)
        {
            var spaced = Spaced(value.Text);
            foreach (var token in spaced.Split(' ').Append(spaced).Where(t => t.Length >= MinRawLength).Distinct(StringComparer.Ordinal))
            {
                if (!tokens.TryGetValue(token, out var ids))
                {
                    tokens[token] = ids = [];
                    _redactedCounts["raw:" + token] = Math.Max(0, Count(Spaced(input.CanonicalText), token) - Count(Spaced(kept), token));
                }

                ids.Add(value.SuggestionId);
            }
        }

        RawTokens = tokens.Select(p => new CountedValue(p.Key, p.Value.Distinct().ToList())).ToList();
    }

    /// <summary>Distinct redacted values, squashed (see <see cref="Squash"/>).</summary>
    public IReadOnlyList<CountedValue> Values { get; }

    /// <summary>Values and their words of at least <see cref="MinRawLength"/> characters, with single spaces and case kept.</summary>
    public IReadOnlyList<CountedValue> RawTokens { get; }

    /// <summary>How many occurrences of a squashed value the redaction removed from the text.</summary>
    public int RedactedCount(CountedValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return _redactedCounts.GetValueOrDefault(value.Text);
    }

    /// <summary>How many occurrences of a raw token the redaction removed.</summary>
    public int RedactedRawCount(CountedValue token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return _redactedCounts.GetValueOrDefault("raw:" + token.Text);
    }

    /// <summary>
    /// Whether the export leaks the value: it is found more often than the original holds it, less what was
    /// redacted. Counts from the same extractor are compared, so its reading order does not matter.
    /// </summary>
    public static bool Leaks(int foundInExport, int foundInOriginal, int redacted) =>
        foundInExport > Math.Max(0, foundInOriginal - redacted);

    /// <summary>Removes whitespace and folds case: extractors disagree about spaces between words and lines.</summary>
    public static string Squash(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }

    /// <summary>Non-overlapping occurrences, ordinal.</summary>
    public static int Count(string haystack, string needle)
    {
        ArgumentNullException.ThrowIfNull(haystack);
        ArgumentException.ThrowIfNullOrEmpty(needle);
        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }

    /// <summary>The text with the ranges replaced by NUL, which no value contains, so nothing matches across them.</summary>
    private static string Blank(string text, IReadOnlyList<(int Start, int End)> ranges)
    {
        var chars = text.ToCharArray();
        foreach (var (start, end) in ranges)
        {
            for (var i = Math.Max(0, start); i < Math.Min(end, chars.Length); i++)
            {
                chars[i] = '\0';
            }
        }

        return new string(chars);
    }

    private static string Spaced(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>A value (or token) and the suggestions that hold it.</summary>
public sealed record CountedValue(string Text, IReadOnlyList<long> SuggestionIds);
