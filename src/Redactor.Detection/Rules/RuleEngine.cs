using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>Runs every rule detector over a document and merges the results.</summary>
public static class RuleEngine
{
    /// <summary>
    /// Recorded on each detection run and in evaluation reports. Change it whenever a rule changes, so stored
    /// suggestions and reported numbers can be traced to the rules that produced them.
    /// </summary>
    public const string Version = "rules-1";

    public static IReadOnlyList<IRuleDetector> Detectors { get; } =
    [
        new SsnDetector(),
        new PhoneDetector(),
        new EmailDetector(),
        new DateOfBirthDetector(),
        new DriversLicenseDetector(),
        new CardNumberDetector(),
        new RoutingNumberDetector(),
        new AccountNumberDetector(),
    ];

    /// <summary>The categories at least one rule looks for. The others are left to the AI detector (S10).</summary>
    public static IReadOnlySet<string> CoveredCategories { get; } = Detectors.Select(d => d.Category).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlyList<DetectedSpan> Detect(CanonicalText text) => Detect(new RuleInput(text));

    /// <summary>Detects over prepared input, whose layout the caller can reuse to build page regions.</summary>
    public static IReadOnlyList<DetectedSpan> Detect(RuleInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SpanMerger.Merge(Detectors.SelectMany(d => d.Detect(input)));
    }
}
