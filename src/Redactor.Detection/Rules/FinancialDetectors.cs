using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// Payment card numbers: 13 to 19 digits, in groups separated by spaces or hyphens or not at all, starting with
/// a card network digit (3–6) and passing the Luhn check.
/// </summary>
public sealed partial class CardNumberDetector : PatternDetector
{
    public override string Id => "rule:card";

    public override string Category => Categories.FinancialAccount;

    public override string Description => "Payment card number: 13–19 digits, network prefix 3–6, Luhn check.";

    protected override Regex Pattern => CardPattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input)
    {
        var digits = Digits(match.Value);
        if (digits.Length is < 13 or > 19 || digits[0] is < '3' or > '6' || !Checksums.Luhn(digits))
        {
            return null;
        }

        return input.FindLabel(CardLabel(), match.Index, segments, maxWordsBefore: 6) is { } where
            ? new Verdict(0.95, $"Card number that passes the Luhn check, with a card label in {where}.")
            : new Verdict(0.85, "Card number that passes the Luhn check.");
    }

    [GeneratedRegex(@"(?<![\w.-])\d(?:[ \n-]?\d){12,18}(?![\w]|[.-]\d)", RegexOptions.CultureInvariant)]
    private static partial Regex CardPattern();

    [GeneratedRegex(@"\b(?:card|visa|mastercard|amex|american express|discover|credit|debit)\b", RegexOptions.CultureInvariant)]
    private static partial Regex CardLabel();
}

/// <summary>Bank routing (ABA) numbers: nine digits that pass the ABA check, with a routing label nearby.</summary>
public sealed partial class RoutingNumberDetector : PatternDetector
{
    public override string Id => "rule:routing";

    public override string Category => Categories.FinancialAccount;

    public override string Description => "Bank routing number: nine digits, ABA check, routing label nearby.";

    protected override Regex Pattern => RoutingPattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input)
    {
        if (!Checksums.AbaRouting(match.Value))
        {
            return null;
        }

        return input.FindLabel(RoutingLabel(), match.Index, segments, maxWordsBefore: 6, columnHeader: true) is { } where
            ? new Verdict(0.9, $"Routing number that passes the ABA check, with a routing label in {where}.")
            : null;
    }

    [GeneratedRegex(@"(?<![\w.-])\d{9}(?![\w]|[.-]\d)", RegexOptions.CultureInvariant)]
    private static partial Regex RoutingPattern();

    [GeneratedRegex(@"\b(?:routing|aba|rtn|transit)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RoutingLabel();
}

/// <summary>
/// Bank account numbers: 6 to 17 digits (hyphens allowed between groups) with an account-number label nearby.
/// Account numbers have no check digit, so the label is required.
/// </summary>
public sealed partial class AccountNumberDetector : PatternDetector
{
    public override string Id => "rule:account";

    public override string Category => Categories.FinancialAccount;

    public override string Description => "Bank account number: 6–17 digits with an account-number label nearby.";

    protected override Regex Pattern => AccountPattern();

    protected override Verdict? Judge(Match match, IReadOnlyList<CharRange> segments, RuleInput input)
    {
        var digits = Digits(match.Value);
        if (digits.Length is < 6 or > 17)
        {
            return null;
        }

        return input.FindLabel(AccountLabel(), match.Index, segments, maxWordsBefore: 6, columnHeader: true) is { } where
            ? new Verdict(0.85, $"Account number, with an account-number label in {where}.")
            : null;
    }

    [GeneratedRegex(@"(?<![\w.-])\d+(?:-\d+)*(?![\w]|[.-]\d)", RegexOptions.CultureInvariant)]
    private static partial Regex AccountPattern();

    [GeneratedRegex(@"\b(?:account (?:number|no\.?|#)|acct\.?(?: (?:number|no\.?|#))?|bank account|checking account|savings account|iban)", RegexOptions.CultureInvariant)]
    private static partial Regex AccountLabel();
}
