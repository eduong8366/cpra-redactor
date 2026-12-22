using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>A deterministic detector: a pattern plus checks (check digits, validity, nearby labels).</summary>
public interface IRuleDetector
{
    /// <summary>Stable id, such as <c>rule:ssn</c>, stored with each suggestion and reported by the evaluation.</summary>
    string Id { get; }

    string Category { get; }

    /// <summary>One sentence on what the rule looks for, for reports and documentation.</summary>
    string Description { get; }

    IEnumerable<DetectedSpan> Detect(RuleInput input);
}

/// <summary>A detector's decision on one pattern match: flag it with this confidence and reason.</summary>
public readonly record struct Verdict(double Confidence, string Reason);

/// <summary>
/// Runs a pattern over the body view and lets the detector judge each match. Matches are mapped back to
/// canonical ranges, so a value split by running headers and footers comes back as several segments.
/// </summary>
public abstract class PatternDetector : IRuleDetector
{
    public abstract string Id { get; }

    public abstract string Category { get; }

    public abstract string Description { get; }

    protected abstract Regex Pattern { get; }

    public IEnumerable<DetectedSpan> Detect(RuleInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        foreach (Match match in Pattern.Matches(input.View.Text))
        {
            var segments = input.View.ToSegments(match.Index, match.Index + match.Length);
            if (segments.Count == 0)
            {
                continue;
            }

            if (Judge(match, segments, input) is { } verdict)
            {
                yield return new DetectedSpan(Category, segments, verdict.Confidence, Id, verdict.Reason);
            }
        }
    }

    /// <returns>A verdict to flag the match, or null to let it go.</returns>
    protected abstract Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input);

    /// <summary>The match's digits, without separators.</summary>
    protected static string Digits(string value) => string.Concat(value.Where(char.IsAsciiDigit));
}
