using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Rules;

namespace Redactor.Eval;

internal sealed record RunInfo(
    string Name,
    string Mode,
    DateTime CreatedUtc,
    string GitCommit,
    bool GitDirty,
    string Split,
    string DatasetSha256,
    string Extractor,
    string RulesVersion,
    double ElapsedSeconds);

internal sealed record DetectorInfo(string Id, string Category, string Description);

internal sealed record MetricsRow(
    int Labels,
    int Detected,
    double? Recall,
    int Detections,
    int TruePositives,
    double? Precision,
    double? F2,
    int Characters,
    int LeakedCharacters,
    double? LeakRate)
{
    public static MetricsRow From(Metrics m) => new(
        m.Labels, m.Detected, Round(m.Recall), m.Detections, m.TruePositives, Round(m.Precision), Round(m.F2), m.Characters, m.LeakedCharacters, Round(m.LeakRate));

    public static double? Round(double? value) => value is { } v ? Math.Round(v, 4) : null;
}

internal sealed record ReleaseRow(int Labels, int Flagged, double? FlaggedRate)
{
    public static ReleaseRow From(ReleaseMetrics m) => new(m.Labels, m.Flagged, MetricsRow.Round(m.FlaggedRate));
}

internal sealed record CategoryRow(string Code, string Name, bool CoveredByRules, MetricsRow Metrics, ReleaseRow Released);

internal sealed record TagRow(string Tag, MetricsRow? Sensitive, ReleaseRow? Released);

/// <summary>Everything that depends only on the dataset and the code: a fresh run must reproduce it exactly.</summary>
internal sealed record Summary(
    int Documents,
    int Pages,
    int SensitiveLabels,
    int ReleasedLabels,
    MetricsRow RuleCategories,
    MetricsRow AllCategories,
    ReleaseRow Released,
    IReadOnlyList<CategoryRow> Categories,
    IReadOnlyList<TagRow> Tags);

internal sealed record MissedItem(string LabelId, string Category, string Text, IReadOnlyList<string> Tags, int Characters, int Covered, bool FlaggedAsOtherCategory);

internal sealed record FalsePositive(string DocumentId, string Category, string Detector, string Kind, double Confidence, string Text, IReadOnlyList<string> LabelIds);

internal sealed record EvalReport(
    RunInfo Run,
    IReadOnlyList<DetectorInfo> Detectors,
    Summary Summary,
    IReadOnlyList<MissedItem> Missed,
    IReadOnlyList<FalsePositive> FalsePositives)
{
    public static EvalReport Build(RunInfo run, int pages, Scorecard card)
    {
        var categories = Categories.All
            .Select(c => new CategoryRow(
                c.Code,
                c.DisplayName,
                RuleEngine.CoveredCategories.Contains(c.Code),
                MetricsRow.From(card.ByCategory[c.Code]),
                ReleaseRow.From(card.ReleasedByCategory[c.Code])))
            .ToList();

        var tags = card.ByTag.Keys.Union(card.ReleasedByTag.Keys)
            .Order(StringComparer.Ordinal)
            .Select(t => new TagRow(
                t,
                card.ByTag.TryGetValue(t, out var s) ? MetricsRow.From(s) : null,
                card.ReleasedByTag.TryGetValue(t, out var r) ? ReleaseRow.From(r) : null))
            .ToList();

        var covered = card.ByCategory.Where(kv => RuleEngine.CoveredCategories.Contains(kv.Key)).Select(kv => kv.Value).ToList();
        var ruleCategories = new Metrics(
            covered.Sum(m => m.Labels),
            covered.Sum(m => m.Detected),
            covered.Sum(m => m.Detections),
            covered.Sum(m => m.TruePositives),
            covered.Sum(m => m.Characters),
            covered.Sum(m => m.LeakedCharacters));

        var summary = new Summary(
            card.Labels.Select(l => l.Label.DocumentId).Distinct().Count(),
            pages,
            card.Labels.Count(l => l.Label.Sensitive),
            card.Labels.Count(l => !l.Label.Sensitive),
            MetricsRow.From(ruleCategories),
            MetricsRow.From(card.Overall),
            ReleaseRow.From(card.Released),
            categories,
            tags);

        var missed = card.Labels
            .Where(l => l.Label.Sensitive && !(l.Detected && l.FullyCovered))
            .Select(l => new MissedItem(l.Label.LabelId, l.Label.Category, l.Label.Text, l.Label.Tags, l.Characters, l.Covered, l.OtherCategory))
            .ToList();

        var falsePositives = card.Detections
            .Where(d => d.Kind != DetectionKind.TruePositive)
            .Select(d => new FalsePositive(d.DocumentId, d.Detection.Category, d.Detection.DetectorId, d.Kind.ToString(), d.Detection.Confidence, d.Text, d.LabelIds))
            .ToList();

        var detectors = RuleEngine.Detectors.Select(d => new DetectorInfo(d.Id, d.Category, d.Description)).ToList();
        return new EvalReport(run, detectors, summary, missed, falsePositives);
    }
}
