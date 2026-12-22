using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// Email addresses. A narrow table cell can break an address across lines without a hyphen
/// (<c>maria.adeyemi@example.or</c> / <c>g</c>); the parts are joined when the layout shows a cell
/// continuation (a one-word line with the next line starting directly below it at the same left edge) and the
/// first part is not already a complete address. Like phone numbers, a person's address and an office's look
/// the same to a rule, so every address is flagged.
/// </summary>
public sealed class EmailDetector : IRuleDetector
{
    private const int MaxJoins = 2;

    private static readonly HashSet<string> CommonTopLevelDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "com", "org", "net", "edu", "gov", "mil", "int", "us", "io", "co", "info", "biz", "me", "ca", "uk",
        "app", "dev", "ai", "tv", "example", "test", "invalid", "localhost",
    };

    public string Id => "rule:email";

    public string Category => Categories.Email;

    public string Description => "Email address, rejoined when a narrow table cell broke it across lines.";

    public IEnumerable<DetectedSpan> Detect(RuleInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = input.View.Text;
        var lastEnd = 0;
        for (var at = text.IndexOf('@', StringComparison.Ordinal); at >= 0; at = text.IndexOf('@', at + 1))
        {
            if (at < lastEnd)
            {
                continue;
            }

            var joined = false;
            var start = at;
            while (start > 0 && IsLocal(text[start - 1]))
            {
                start--;
            }

            if (start == at)
            {
                continue;
            }

            if (start > 1 && text[start - 1] == '\n' && JoinsLeft(input, start))
            {
                start--;
                while (start > 0 && IsLocal(text[start - 1]))
                {
                    start--;
                }

                joined = true;
            }

            var end = ScanDomain(text, at + 1);
            for (var joins = 0; joins < MaxJoins && end + 1 < text.Length && text[end] == '\n' && JoinsRight(input, at + 1, end); joins++)
            {
                end = ScanDomain(text, end + 1);
                joined = true;
            }

            while (end > at + 1 && text[end - 1] is '.' or '-' or '\n')
            {
                end--;
            }

            if (!IsValid(text[start..end].Replace("\n", string.Empty, StringComparison.Ordinal)))
            {
                continue;
            }

            lastEnd = end;
            var segments = input.View.ToSegments(start, end);
            yield return new DetectedSpan(
                Category,
                segments,
                0.9,
                Id,
                joined ? "Email address format, rejoined where a table cell broke it across lines." : "Email address format.");
        }
    }

    private static int ScanDomain(string text, int from)
    {
        var end = from;
        while (end < text.Length && IsDomain(text[end]))
        {
            end++;
        }

        return end;
    }

    /// <summary>Whether the domain that stops at a line break at <paramref name="breakAt"/> continues on the next line.</summary>
    private static bool JoinsRight(RuleInput input, int domainStart, int breakAt)
    {
        var text = input.View.Text;
        var next = ScanDomain(text, breakAt + 1);
        if (next == breakAt + 1 || !SameCell(input, breakAt - 1, breakAt + 1))
        {
            return false;
        }

        var left = text[domainStart..breakAt].Replace("\n", string.Empty, StringComparison.Ordinal);
        var dot = left.LastIndexOf('.');
        var incomplete = dot < 0 || dot == left.Length - 1 || text[breakAt + 1] == '.';
        if (incomplete || !CommonTopLevelDomains.Contains(left[(dot + 1)..]))
        {
            return true;
        }

        // "example.co" then "m": the left part looks complete, but together they make a common domain ending.
        var fragment = text[(breakAt + 1)..next];
        return !fragment.Contains('.', StringComparison.Ordinal) && CommonTopLevelDomains.Contains(left[(dot + 1)..] + fragment);
    }

    /// <summary>Whether the one-word line before the address is the start of its local part.</summary>
    private static bool JoinsLeft(RuleInput input, int lineStart)
    {
        var text = input.View.Text;
        var wordStart = lineStart - 1;
        while (wordStart > 0 && IsLocal(text[wordStart - 1]))
        {
            wordStart--;
        }

        var word = text[wordStart..(lineStart - 1)];
        var wholeLine = wordStart == 0 || char.IsWhiteSpace(text[wordStart - 1]);
        return word.Length > 0 && wholeLine && !word.Any(char.IsUpper) && SameCell(input, lineStart - 2, lineStart);
    }

    /// <summary>True when the view characters before and after a line break are in the same table cell.</summary>
    private static bool SameCell(RuleInput input, int before, int after)
    {
        var a = input.View.ToCanonical(before);
        var b = input.View.ToCanonical(after);
        if (a < 0 || b < 0)
        {
            return false;
        }

        var wordA = input.Layout.WordAt(a);
        var wordB = input.Layout.WordAt(b);
        if (wordA < 0 || wordB < 0)
        {
            return false;
        }

        var lines = input.Layout.Lines;
        var lineA = input.Layout.LineOfWord(wordA);
        var lineB = input.Layout.LineOfWord(wordB);
        return lineB == lineA + 1 && input.Layout.IsCellContinuation(lines[lineA], lines[lineB]);
    }

    private static bool IsValid(string address)
    {
        var at = address.IndexOf('@', StringComparison.Ordinal);
        if (at < 1 || at > 64)
        {
            return false;
        }

        var local = address[..at];
        var domain = address[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        if (local.StartsWith('.') || local.EndsWith('.') || dot < 1 || domain.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var tld = domain[(dot + 1)..];
        return tld.Length >= 2 && tld.All(char.IsAsciiLetter);
    }

    private static bool IsLocal(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '%' or '+' or '-';

    private static bool IsDomain(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-';
}
