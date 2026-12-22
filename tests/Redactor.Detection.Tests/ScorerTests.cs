using Redactor.Detection.Evaluation;
using Redactor.Detection.Rules;
using Redactor.Detection.Text;

namespace Redactor.Detection.Tests;

public sealed class ScorerTests
{
    // 0         1         2         3         4         5         6
    // 0123456789012345678901234567890123456789012345678901234567890123
    private const string Text = "Call 209-555-0150 or the office at 916-555-0110. SSN 123-45-6789.";

    private static GoldLabel Label(string id, string category, bool sensitive, int start, int end, params string[] tags) =>
        new("doc", id, category, sensitive, Text[start..end], 1, start, end, [new CharRange(start, end)], 1, 1, tags);

    private static DetectedSpan Detection(string category, int start, int end) =>
        new(category, [new CharRange(start, end)], 0.9, "rule:test", "test");

    [Fact]
    public void Scores_items_characters_and_released_values()
    {
        var labels = new[]
        {
            Label("doc-01", Categories.Phone, true, 5, 17),
            Label("doc-02", Categories.Phone, false, 35, 47, LabelTags.PublicInfo),
            Label("doc-03", Categories.Ssn, true, 53, 64, LabelTags.Table),
        };
        var detections = new[]
        {
            Detection(Categories.Phone, 5, 17),      // true positive
            Detection(Categories.Phone, 35, 47),     // flags a released value
            Detection(Categories.Phone, 53, 60),     // covers part of the SSN, wrong category
        };

        var card = Scorer.Score([new ScoredDocument("doc", Text, labels, detections)]);

        card.Overall.Labels.ShouldBe(2);
        card.Overall.Detected.ShouldBe(1);
        card.Overall.Recall.ShouldBe(0.5);
        card.Overall.Precision.ShouldBe(1.0 / 3);
        card.ByCategory[Categories.Phone].Precision.ShouldBe(1.0 / 3);
        card.ByCategory[Categories.Ssn].Recall.ShouldBe(0);

        // 12 phone characters covered; of the SSN's 11, the 7 in "123-45-" are covered (by the wrong category).
        card.Overall.Characters.ShouldBe(23);
        card.Overall.LeakedCharacters.ShouldBe(4);

        card.Released.ShouldBe(new ReleaseMetrics(1, 1));
        card.ReleasedByTag[LabelTags.PublicInfo].FlaggedRate.ShouldBe(1);
        card.ByTag[LabelTags.Table].Recall.ShouldBe(0);

        card.Detections.Select(d => d.Kind).ShouldBe([DetectionKind.TruePositive, DetectionKind.HardNegative, DetectionKind.WrongCategory]);
        card.Labels.Single(l => l.Label.LabelId == "doc-03").OtherCategory.ShouldBeTrue();
    }

    [Fact]
    public void F2_weighs_recall_over_precision()
    {
        var highRecall = new Metrics(10, 10, 20, 10, 0, 0);
        var highPrecision = new Metrics(10, 5, 5, 5, 0, 0);

        highRecall.F2.ShouldNotBeNull().ShouldBeGreaterThan(highPrecision.F2!.Value);
        new Metrics(0, 0, 0, 0, 0, 0).F2.ShouldBeNull();
    }
}
