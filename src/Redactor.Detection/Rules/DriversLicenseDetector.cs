using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// California driver's license numbers: one letter and seven digits, with a license label nearby. The format
/// alone is too common (employee, permit and order numbers use it), so a match without a label is let go.
/// </summary>
public sealed partial class DriversLicenseDetector : PatternDetector
{
    public override string Id => "rule:dl-ca";

    public override string Category => Categories.DriversLicense;

    public override string Description => "California driver's license format (letter and seven digits) with a license label nearby.";

    protected override Regex Pattern => LicensePattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input) =>
        input.FindLabel(LicenseLabel(), match.Index, segments, maxWordsBefore: 8, columnHeader: true) is { } where
            ? new Verdict(0.9, $"California driver's license format, with a license label in {where}.")
            : null;

    [GeneratedRegex(@"(?<![\w-])[A-Z]\d{7}(?![\w]|-\d)", RegexOptions.CultureInvariant)]
    private static partial Regex LicensePattern();

    [GeneratedRegex(@"(?:\bdriver'?s?\b|\blicen[cs]e\b|\bdl\b|\bd\.l\.|\bcdl\b|\bdl#|\bdl no\b)", RegexOptions.CultureInvariant)]
    private static partial Regex LicenseLabel();
}
