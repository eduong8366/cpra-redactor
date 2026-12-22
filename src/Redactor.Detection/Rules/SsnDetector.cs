using System.Globalization;
using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// Social Security numbers: <c>123-45-6789</c> or <c>123 45 6789</c>, or nine digits right after an SSN label.
/// Numbers that could never have been issued (area 000, 666 or 9xx, group 00, serial 0000) are let go, and so
/// is a number labeled as a case, report or other reference number unless an SSN label is also nearby.
/// </summary>
public sealed partial class SsnDetector : PatternDetector
{
    public override string Id => "rule:ssn";

    public override string Category => Categories.Ssn;

    public override string Description =>
        "SSN format with an issuable area, group and serial; skipped when labeled as a case or reference number.";

    protected override Regex Pattern => SsnPattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input)
    {
        var digits = Digits(match.Value);
        var area = int.Parse(digits.AsSpan(0, 3), CultureInfo.InvariantCulture);
        var group = int.Parse(digits.AsSpan(3, 2), CultureInfo.InvariantCulture);
        var serial = int.Parse(digits.AsSpan(5, 4), CultureInfo.InvariantCulture);
        if (!Checksums.SsnParts(area, group, serial))
        {
            return null;
        }

        var nearLabel = SsnLabel().IsMatch(input.WordsBefore(match.Index, 4));
        if (match.Groups["bare"].Success && !nearLabel)
        {
            // Nine digits alone are as likely a routing, account or tracking number.
            return null;
        }

        // "Case number: 123-45-6789": the label right before the number says what it is.
        if (!nearLabel && OtherNumberLabel().IsMatch(input.WordsBefore(match.Index, 3)))
        {
            return null;
        }

        var where = input.FindLabel(SsnLabel(), match.Index, segments, maxWordsBefore: 20, columnHeader: true);
        return where is null
            ? new Verdict(0.7, "SSN format with an issuable area, group and serial; no SSN label nearby.")
            : new Verdict(0.95, $"SSN format with an issuable area, group and serial, with an SSN label in {where}.");
    }

    [GeneratedRegex(@"(?<![\w.-])(?:\d{3}(?<sep>[- ])\d{2}\k<sep>\d{4}|(?<bare>\d{9}))(?![\w]|[.-]\d)", RegexOptions.CultureInvariant)]
    private static partial Regex SsnPattern();

    [GeneratedRegex(@"\b(?:social security|ssn|ss#|soc\.? ?sec)", RegexOptions.CultureInvariant)]
    private static partial Regex SsnLabel();

    [GeneratedRegex(@"\b(?:case|report|reference|ref|file|permit|claim|incident|invoice|order|ticket|tracking|confirmation|application|receipt|account|policy)\.?(?:\s+(?:number|no\.?|num|id))?\s*[:#]?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex OtherNumberLabel();
}
