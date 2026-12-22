using System.Text.Json;
using Redactor.Application.Exports;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Regions;
using Redactor.Detection.Text;
using Redactor.Infrastructure.Documents;
using Redactor.Infrastructure.Exports;
using Xunit.Abstractions;

namespace Redactor.Pdf.Tests;

/// <summary>
/// The redaction leak test (design plan, section 6) over the whole synthetic dataset: every sensitive gold
/// item is redacted, the export must pass every production check, and every word away from the redactions
/// (the hard negatives included) must still be extractable.
/// </summary>
public sealed class RedactionLeakTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string Root = Path.Combine(FindRepositoryRoot(), "data", "synthetic");
    private static readonly Lazy<ILookup<string, GoldLabel>> Labels = new(() =>
        new[] { "dev", "test" }
            .SelectMany(split => File.ReadAllLines(Path.Combine(Root, split, "labels.jsonl")))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<GoldLabel>(line, Json)!)
            .ToLookup(l => l.DocumentId));

    private readonly PdfPigExtractor _extractor = new();
    private readonly PdfSweepRedactor _redactor = new();
    private readonly ExportVerifier _verifier = new();

    public static TheoryData<string> Documents()
    {
        var data = new TheoryData<string>();
        foreach (var split in new[] { "dev", "test" })
        {
            foreach (var file in Directory.GetFiles(Path.Combine(Root, split), "*.pdf").Order(StringComparer.Ordinal))
            {
                data.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public void Every_sensitive_item_is_removed_and_everything_else_is_kept(string documentId)
    {
        var pdf = File.ReadAllBytes(Path.Combine(Root, documentId.Split('-')[0], documentId + ".pdf"));
        var text = _extractor.Extract(pdf);
        var sensitive = Labels.Value[documentId].Where(l => l.Sensitive).ToList();
        var (input, boxes) = Redactions(text, sensitive);

        var redacted = _redactor.Redact(pdf, boxes);
        var report = _verifier.Verify(pdf, redacted, input);

        foreach (var check in report.Checks.Where(c => !c.Passed))
        {
            output.WriteLine($"{check.Id}: {check.Detail} [{string.Join(",", check.SuggestionIds ?? [])}]");
        }

        report.Passed.ShouldBeTrue();

        // No over-redaction: every word that does not touch a redacted range is still there.
        var after = _extractor.Extract(redacted);
        var remaining = after.Words.Select(w => after.Slice(w.CharStart, w.CharEnd)).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        var segments = sensitive.SelectMany(l => l.Segments).ToList();
        var missing = new List<string>();
        foreach (var word in text.Words.Where(w => !segments.Any(s => s.Start < w.CharEnd && w.CharStart < s.End)))
        {
            var value = text.Slice(word.CharStart, word.CharEnd);
            if (remaining.TryGetValue(value, out var count) && count > 0)
            {
                remaining[value] = count - 1;
            }
            else
            {
                missing.Add($"p{word.PageNumber}:{value}");
            }
        }

        missing.ShouldBeEmpty();
    }

    internal static (VerificationInput Input, IReadOnlyList<RedactionBox> Boxes) Redactions(CanonicalText text, IReadOnlyList<GoldLabel> labels)
    {
        var layout = new TextLayout(text);
        var boxes = new List<RedactionBox>();
        var values = new List<RedactedValue>();
        var ranges = new List<(int, int)>();
        for (var i = 0; i < labels.Count; i++)
        {
            var label = labels[i];
            boxes.AddRange(RegionBuilder.Build(layout, label.Segments).Select(r => new RedactionBox(r.PageNumber, r.Box.X0, r.Box.Y0, r.Box.X1, r.Box.Y1)));
            foreach (var segment in label.Segments)
            {
                values.Add(new RedactedValue(i + 1, text.Slice(segment.Start, segment.End)));
                ranges.Add((segment.Start, segment.End));
            }
        }

        return (new VerificationInput(boxes, values, text.Text, ranges), boxes);
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Redactor.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }
}
