using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// North American (NANP) phone numbers: <c>(916) 555-0123</c>, <c>916-555-0123</c>, <c>916.555.0123</c> or
/// <c>916 555 0123</c>, with an optional <c>+1</c>. The area code and exchange must be valid in form (first
/// digit 2–9, no N11 area code). Ten digits without separators are not matched: they are more often account
/// numbers. The rules cannot tell a person's number from an office's, so every match is flagged.
/// </summary>
public sealed partial class PhoneDetector : PatternDetector
{
    public override string Id => "rule:phone";

    public override string Category => Categories.Phone;

    public override string Description => "NANP phone number with a valid area code and exchange, in a common format.";

    protected override Regex Pattern => PhonePattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input) =>
        input.FindLabel(PhoneLabel(), match.Index, segments, maxWordsBefore: 6, columnHeader: true) is { } where
            ? new Verdict(0.9, $"Phone number format, with a phone label in {where}.")
            : new Verdict(0.8, "Phone number format.");

    [GeneratedRegex(
        @"(?<![\w.+(-])(?:\+?1[ .-]?)?(?:\((?!\d11)[2-9][0-8]\d\)[ \n]?[2-9]\d\d[-. ]\d{4}|(?!\d11)[2-9][0-8]\d(?<sep>[-.])[2-9]\d\d\k<sep>\d{4}|(?!\d11)[2-9][0-8]\d [2-9]\d\d \d{4})(?![\w]|[.-]\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"\b(?:phone|tel|telephone|cell|mobile|fax|call|contact|reached at)\b", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneLabel();
}
