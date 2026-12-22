using Redactor.Detection.Rules;
using Redactor.Detection.Text;

namespace Redactor.Detection.Evaluation;

/// <summary>One document to score: its canonical text, gold labels and the detections to judge.</summary>
public sealed record ScoredDocument(string DocumentId, string Text, IReadOnlyList<GoldLabel> Labels, IReadOnlyList<DetectedSpan> Detections);

/// <summary>What happened to one gold label.</summary>
/// <param name="Detected">A detection of the label's category overlaps it.</param>
/// <param name="OtherCategory">Only detections of other categories overlap it (still redacted, wrongly named).</param>
/// <param name="Characters">Printed characters in the label's segments (separators not counted).</param>
/// <param name="Covered">Of those, how many some detection of any category covers.</param>
public sealed record LabelOutcome(GoldLabel Label, bool Detected, bool OtherCategory, int Characters, int Covered)
{
    public bool Flagged => Detected || OtherCategory;

    public bool FullyCovered => Covered == Characters;
}

public enum DetectionKind
{
    /// <summary>Overlaps a sensitive label of the same category.</summary>
    TruePositive,

    /// <summary>Overlaps a sensitive label, but only of another category.</summary>
    WrongCategory,

    /// <summary>Overlaps a labeled value that should be released (<c>sensitive: false</c>) and no sensitive one.</summary>
    HardNegative,

    /// <summary>Overlaps no label at all.</summary>
    Unlabeled,
}

public sealed record DetectionOutcome(string DocumentId, DetectedSpan Detection, DetectionKind Kind, string Text, IReadOnlyList<string> LabelIds);

/// <summary>Counts for one slice (all, a category, a tag). Rates are null when undefined (nothing to divide by).</summary>
public sealed record Metrics(int Labels, int Detected, int Detections, int TruePositives, int Characters, int LeakedCharacters)
{
    public double? Recall => Labels == 0 ? null : (double)Detected / Labels;

    public double? Precision => Detections == 0 ? null : (double)TruePositives / Detections;

    /// <summary>F-beta with beta 2: recall weighs four times as much as precision, since a miss leaks.</summary>
    public double? F2 => Recall is not { } r || Precision is not { } p ? null : (p + r) == 0 ? 0 : 5 * p * r / ((4 * p) + r);

    public double? LeakRate => Characters == 0 ? null : (double)LeakedCharacters / Characters;
}

/// <summary>Released (sensitive: false) labels in a slice and how many any detection flagged.</summary>
public sealed record ReleaseMetrics(int Labels, int Flagged)
{
    public double? FlaggedRate => Labels == 0 ? null : (double)Flagged / Labels;
}

public sealed record Scorecard(
    Metrics Overall,
    IReadOnlyDictionary<string, Metrics> ByCategory,
    IReadOnlyDictionary<string, Metrics> ByTag,
    ReleaseMetrics Released,
    IReadOnlyDictionary<string, ReleaseMetrics> ReleasedByCategory,
    IReadOnlyDictionary<string, ReleaseMetrics> ReleasedByTag,
    IReadOnlyList<LabelOutcome> Labels,
    IReadOnlyList<DetectionOutcome> Detections);

/// <summary>
/// Scores detections against gold labels. Item-level: a sensitive label counts as detected when a detection
/// of its category overlaps it, and a detection counts as a true positive when it overlaps a sensitive label
/// of its category. Character-level: the leak rate is the share of the sensitive labels' printed characters
/// that no detection (of any category) covers, which is what would be released if only the suggestions
/// were redacted.
/// </summary>
public static class Scorer
{
    public static Scorecard Score(IEnumerable<ScoredDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var labels = new List<LabelOutcome>();
        var detections = new List<DetectionOutcome>();

        foreach (var doc in documents)
        {
            foreach (var label in doc.Labels)
            {
                var overlapping = doc.Detections.Where(d => d.Overlaps(label.Segments)).ToList();
                var same = overlapping.Any(d => d.Category == label.Category);
                var characters = 0;
                var covered = 0;
                foreach (var segment in label.Segments)
                {
                    for (var i = segment.Start; i < segment.End; i++)
                    {
                        if (char.IsWhiteSpace(doc.Text[i]))
                        {
                            continue;
                        }

                        characters++;
                        if (overlapping.Any(d => d.Segments.Any(s => s.Start <= i && i < s.End)))
                        {
                            covered++;
                        }
                    }
                }

                labels.Add(new LabelOutcome(label, same, !same && overlapping.Count > 0, characters, covered));
            }

            foreach (var detection in doc.Detections)
            {
                var hits = doc.Labels.Where(l => detection.Overlaps(l.Segments)).ToList();
                var kind = hits.Any(l => l.Sensitive && l.Category == detection.Category) ? DetectionKind.TruePositive
                    : hits.Any(l => l.Sensitive) ? DetectionKind.WrongCategory
                    : hits.Count > 0 ? DetectionKind.HardNegative
                    : DetectionKind.Unlabeled;
                var text = string.Join(" | ", detection.Segments.Select(s => doc.Text[s.Start..s.End].Replace('\n', ' ')));
                detections.Add(new DetectionOutcome(doc.DocumentId, detection, kind, text, hits.Select(l => l.LabelId).ToList()));
            }
        }

        var sensitive = labels.Where(l => l.Label.Sensitive).ToList();
        var released = labels.Where(l => !l.Label.Sensitive).ToList();
        var categories = Categories.All.Select(c => c.Code).ToList();
        var tags = labels.SelectMany(l => l.Label.Tags).Distinct().Order(StringComparer.Ordinal).ToList();

        return new Scorecard(
            Measure(sensitive, detections),
            categories.ToDictionary(c => c, c => Measure(sensitive.Where(l => l.Label.Category == c), detections.Where(d => d.Detection.Category == c))),
            tags.Where(t => sensitive.Any(l => l.Label.Tags.Contains(t)))
                .ToDictionary(t => t, t => Measure(sensitive.Where(l => l.Label.Tags.Contains(t)), [])),
            Release(released),
            categories.ToDictionary(c => c, c => Release(released.Where(l => l.Label.Category == c))),
            tags.Where(t => released.Any(l => l.Label.Tags.Contains(t)))
                .ToDictionary(t => t, t => Release(released.Where(l => l.Label.Tags.Contains(t)))),
            labels,
            detections);
    }

    private static Metrics Measure(IEnumerable<LabelOutcome> sensitiveLabels, IEnumerable<DetectionOutcome> detections)
    {
        var l = sensitiveLabels.ToList();
        var d = detections.ToList();
        var characters = l.Sum(x => x.Characters);
        return new Metrics(
            l.Count,
            l.Count(x => x.Detected),
            d.Count,
            d.Count(x => x.Kind == DetectionKind.TruePositive),
            characters,
            characters - l.Sum(x => x.Covered));
    }

    private static ReleaseMetrics Release(IEnumerable<LabelOutcome> releasedLabels)
    {
        var l = releasedLabels.ToList();
        return new ReleaseMetrics(l.Count, l.Count(x => x.Flagged));
    }
}
