using Redactor.Detection.Evaluation;
using Redactor.Infrastructure.Documents;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Output;

/// <summary>
/// Checks a dataset on disk against the current extractor: the files match the manifest, and in every PDF
/// each label's offsets still cover its text, on the recorded pages, and locating the labels again gives the
/// same offsets. If a PdfPig upgrade or an extractor change alters the canonical text, this fails.
/// </summary>
internal static class DatasetVerifier
{
    public static IReadOnlyList<string> Verify(string root)
    {
        var problems = new List<string>();
        var manifest = DatasetFiles.ReadManifest(root);
        var extractor = new PdfPigExtractor();

        if (DatasetFiles.DatasetHash(root, manifest.Documents) != manifest.DatasetSha256)
        {
            problems.Add("The dataset hash does not match the manifest.");
        }

        var labels = DatasetFiles.Splits
            .SelectMany(s => DatasetFiles.ReadLabels(root, s))
            .ToLookup(l => l.DocumentId, StringComparer.Ordinal);

        var unknown = labels.Select(g => g.Key).Except(manifest.Documents.Select(d => d.Id), StringComparer.Ordinal).ToList();
        problems.AddRange(unknown.Select(id => $"{id}: labels for a document that is not in the manifest."));

        foreach (var doc in manifest.Documents)
        {
            var path = DatasetFiles.PdfPath(root, doc.Split, doc.Id);
            if (!File.Exists(path))
            {
                problems.Add($"{doc.Id}: the PDF is missing.");
                continue;
            }

            var pdf = File.ReadAllBytes(path);
            if (DatasetFiles.Sha256(pdf) != doc.Sha256)
            {
                problems.Add($"{doc.Id}: the PDF does not match its hash in the manifest.");
            }

            var docLabels = labels[doc.Id].ToList();
            if (docLabels.Count != doc.Labels)
            {
                problems.Add($"{doc.Id}: {docLabels.Count} labels, the manifest says {doc.Labels}.");
            }

            var text = extractor.Extract(pdf);
            foreach (var label in docLabels)
            {
                var segments = label.Segments;
                var ordered = segments.Count > 0
                    && segments[0].Start == label.CharStart && segments[^1].End == label.CharEnd
                    && segments.All(s => s.Start >= 0 && s.Start < s.End && s.End <= text.Text.Length)
                    && segments.Zip(segments.Skip(1)).All(p => p.First.End < p.Second.Start);
                if (!ordered)
                {
                    problems.Add($"{label.LabelId}: its segments are out of order, outside the text, or do not match [{label.CharStart}, {label.CharEnd}).");
                    continue;
                }

                var found = LabelLocator.Normalize(LabelLocator.SegmentText(text, segments));
                if (WithoutWhitespace(found) != WithoutWhitespace(label.Text))
                {
                    problems.Add($"{label.LabelId} ({label.Category}): expected \"{label.Text}\", the offsets now cover \"{found}\".");
                }
            }

            // Locating again from the label texts must give the same offsets, pages and tags.
            var pending = docLabels
                .OrderBy(l => l.CharStart)
                .Select(l => new PendingLabel(l.Text, l.Category, l.Sensitive, l.Tags.Except(ComputedTags).ToList()))
                .ToList();
            var again = LabelLocator.Locate(doc.Id, text, pending);
            problems.AddRange(again.Problems.Select(p => $"{doc.Id}: {p.Category} \"{p.Text}\" {p.Kind} (expected {p.Expected}, found {p.Found})."));
            if (again.Problems.Count == 0 && !again.Labels.SequenceEqual(docLabels.OrderBy(l => l.CharStart), GoldLabelComparer.Instance))
            {
                problems.Add($"{doc.Id}: locating the labels again gives different offsets, pages or tags.");
            }
        }

        return problems;
    }

    private static readonly string[] ComputedTags = [LabelTags.LineWrapped, LabelTags.PageSpanning, LabelTags.HyphenBreak, LabelTags.WordBreak];

    // Word breaks put a line break inside a word; re-locating the labels below still checks the exact offsets.
    private static string WithoutWhitespace(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));

    private sealed class GoldLabelComparer : IEqualityComparer<GoldLabel>
    {
        public static readonly GoldLabelComparer Instance = new();

        public bool Equals(GoldLabel? x, GoldLabel? y) =>
            x is not null && y is not null
            && x.LabelId == y.LabelId && x.Category == y.Category && x.Sensitive == y.Sensitive && x.Text == y.Text
            && x.Occurrence == y.Occurrence && x.CharStart == y.CharStart && x.CharEnd == y.CharEnd
            && x.Segments.SequenceEqual(y.Segments) && x.Page == y.Page && x.EndPage == y.EndPage && x.Tags.SequenceEqual(y.Tags);

        public int GetHashCode(GoldLabel obj) => HashCode.Combine(obj.LabelId, obj.CharStart, obj.CharEnd);
    }
}
