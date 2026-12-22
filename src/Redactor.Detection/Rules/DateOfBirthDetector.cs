using System.Globalization;
using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// Dates of birth: a real calendar date (<c>05/21/1954</c>, <c>1954-05-21</c>, <c>May 21, 1954</c>) with a
/// birth label just before it, to its left, or as the header of its table column. Other dates are released.
/// </summary>
public sealed partial class DateOfBirthDetector : PatternDetector
{
    public override string Id => "rule:dob";

    public override string Category => Categories.DateOfBirth;

    public override string Description => "Calendar date with a birth label before it, to its left or in its column header.";

    protected override Regex Pattern => DatePattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input)
    {
        if (!IsRealDate(match))
        {
            return null;
        }

        return input.FindLabel(BirthLabel(), match.Index, segments, maxWordsBefore: 6, columnHeader: true) is { } where
            ? new Verdict(0.9, $"Date with a birth label in {where}.")
            : null;
    }

    private static bool IsRealDate(Match match)
    {
        var year = int.Parse(match.Groups["y"].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(match.Groups["d"].Value, CultureInfo.InvariantCulture);
        var month = match.Groups["m"].Success
            ? int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture)
            : MonthNumber(match.Groups["mn"].Value);
        return month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month);
    }

    private static int MonthNumber(string name)
    {
        var key = name.TrimEnd('.')[..3].ToLowerInvariant();
        return Array.IndexOf(MonthKeys, key) + 1;
    }

    private static readonly string[] MonthKeys = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    [GeneratedRegex(
        @"(?<![\w/.-])(?:(?<m>0?[1-9]|1[0-2])(?<sep>[/-])(?<d>0?[1-9]|[12]\d|3[01])\k<sep>(?<y>(?:18|19|20)\d\d)|(?<y>(?:18|19|20)\d\d)-(?<m>0[1-9]|1[0-2])-(?<d>0[1-9]|[12]\d|3[01])|(?<mn>(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Sept|Oct|Nov|Dec)\.?|January|February|March|April|June|July|August|September|October|November|December)[ \n](?<d>[1-9]|[12]\d|3[01]),?[ \n](?<y>(?:18|19|20)\d\d))(?![\w/]|[.-]\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"\b(?:birth|born|dob|d\.o\.b|birthdate|birthday)\b", RegexOptions.CultureInvariant)]
    private static partial Regex BirthLabel();
}
