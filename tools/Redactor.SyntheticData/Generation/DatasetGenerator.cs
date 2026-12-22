using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Text;
using Redactor.Infrastructure.Documents;
using Redactor.SyntheticData.Templates;

namespace Redactor.SyntheticData.Generation;

internal sealed record PlannedDocument(int Index, string Id, string Split, IDocumentTemplate Template);

internal sealed record GeneratedDocument(
    PlannedDocument Plan,
    int Seed,
    int Attempts,
    byte[] Pdf,
    CanonicalText Text,
    IReadOnlyList<GoldLabel> Labels,
    IReadOnlyList<LocateProblem> Problems)
{
    public bool Succeeded => Problems.Count == 0;
}

/// <summary>
/// Generates the dataset: each document is rendered with QuestPDF, read back with the application's PdfPig
/// extractor, and its labels are located in that canonical text. Every document has its own seed derived from
/// the dataset seed and its index, so documents are independent and the output is reproducible.
/// </summary>
internal static class DatasetGenerator
{
    public const string DevSplit = "dev";
    public const string TestSplit = "test";
    public const double DevShare = 0.7;

    /// <summary>
    /// A document is drawn again (with the next attempt's seed) only when a generated value collides with other
    /// text, so it cannot be located unambiguously. Values that are missing from the extracted text are never
    /// retried: that is an extraction problem the dataset exists to reveal.
    /// </summary>
    private const int MaxAttempts = 5;

    private static readonly DateTimeOffset FixedTimestamp = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    static DatasetGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        // Only the bundled Lato font, so the layout is the same on every machine.
        QuestPDF.Settings.UseSystemFonts = false;
    }

    /// <summary>
    /// Assigns templates round-robin and splits each template's documents 70/30, so both splits contain every
    /// template. Ids are numbered within each split: dev-001, …, test-001, ….
    /// </summary>
    public static IReadOnlyList<PlannedDocument> Plan(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        var templates = TemplateCatalog.All;
        var counters = new Dictionary<string, int> { [DevSplit] = 0, [TestSplit] = 0 };
        var plan = new List<PlannedDocument>(count);
        for (var i = 0; i < count; i++)
        {
            var t = i % templates.Count;
            var k = i / templates.Count;
            var ofTemplate = (count / templates.Count) + (t < count % templates.Count ? 1 : 0);
            var split = k < (int)Math.Round(ofTemplate * DevShare, MidpointRounding.AwayFromZero) ? DevSplit : TestSplit;
            var number = ++counters[split];
            plan.Add(new PlannedDocument(i, $"{split}-{number:D3}", split, templates[t]));
        }

        return plan;
    }

    public static IReadOnlyList<GeneratedDocument> Generate(int count, int seed)
    {
        var plan = Plan(count);
        var results = new GeneratedDocument[plan.Count];
        var extractor = new PdfPigExtractor();
        Parallel.For(0, plan.Count, i => results[i] = GenerateOne(plan[i], seed, extractor));
        return results;
    }

    public static GeneratedDocument GenerateOne(PlannedDocument planned, int datasetSeed, PdfPigExtractor extractor)
    {
        ArgumentNullException.ThrowIfNull(planned);
        ArgumentNullException.ThrowIfNull(extractor);
        GeneratedDocument? last = null;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var seed = DocumentSeed(datasetSeed, planned.Index, attempt);
            var ctx = new DocContext(planned.Id, seed);
            var pdf = Render(planned, ctx);
            var text = extractor.Extract(pdf);
            var located = LabelLocator.Locate(planned.Id, text, ctx.Labels);
            last = new GeneratedDocument(planned, seed, attempt, pdf, text, located.Labels, located.Problems);
            if (last.Succeeded || located.Problems.Any(p => p.Kind != LocateProblemKind.TooMany))
            {
                return last;
            }
        }

        return last!;
    }

    public static byte[] Render(PlannedDocument planned, DocContext ctx)
    {
        ArgumentNullException.ThrowIfNull(planned);
        ArgumentNullException.ThrowIfNull(ctx);
        var composed = 0;
        var document = Document
            .Create(container =>
            {
                composed++;
                planned.Template.Compose(container, ctx);
            })
            .WithMetadata(new DocumentMetadata
            {
                Title = $"Synthetic test document {planned.Id}",
                Subject = planned.Template.Name,
                Author = "Redactor.SyntheticData",
                Creator = "Redactor.SyntheticData",
                Producer = "Redactor.SyntheticData",
                Language = "en-US",
                CreationDate = FixedTimestamp,
                ModifiedDate = FixedTimestamp,
            });

        var pdf = document.GeneratePdf();

        // Templates record labels while composing; composing twice would record every label twice.
        if (composed != 1)
        {
            throw new InvalidOperationException($"{planned.Id}: the template was composed {composed} times.");
        }

        return pdf;
    }

    /// <summary>A well-mixed 32-bit seed (SplitMix64 finalizer) from the dataset seed, index and attempt.</summary>
    public static int DocumentSeed(int datasetSeed, int index, int attempt)
    {
        unchecked
        {
            var x = ((ulong)(uint)datasetSeed << 32) | ((ulong)(uint)index << 8) | (uint)attempt;
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (int)(x & 0x7FFFFFFF);
        }
    }
}
