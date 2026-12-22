using System.Globalization;
using System.Text;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Text;
using Redactor.Infrastructure.Documents;
using Redactor.SyntheticData.Generation;
using Redactor.SyntheticData.Output;

namespace Redactor.SyntheticData;

/// <summary>
/// Generates, verifies and shows the synthetic dataset.
/// <code>
/// dotnet run --project tools/Redactor.SyntheticData -- [generate] [--count 100] [--seed 42] [--out data/synthetic]
/// dotnet run --project tools/Redactor.SyntheticData -- verify [--dir data/synthetic]
/// dotnet run --project tools/Redactor.SyntheticData -- show dev-001 [--dir data/synthetic]
/// </code>
/// </summary>
internal static class Program
{
    private const string Usage = """
        Usage:
          generate [--count 100] [--seed 42] [--out <dir>]   Generate PDFs and labels (the default command)
          verify   [--dir <dir>]                             Check committed PDFs against their labels
          show     <document-id> [--dir <dir>]               Print a document's extracted text with its labels marked
        The default directory is data/synthetic in the repository.
        """;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            var command = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : "generate";
            var options = Options(args.SkipWhile(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray());
            return command switch
            {
                "generate" => Generate(
                    Int(options, "count", 100),
                    Int(options, "seed", 42),
                    options.GetValueOrDefault("out") ?? DefaultDirectory()),
                "verify" => Verify(options.GetValueOrDefault("dir") ?? DefaultDirectory()),
                "show" when args.Length > 1 => Show(args[1], options.GetValueOrDefault("dir") ?? DefaultDirectory()),
                _ => Fail(Usage),
            };
        }
        catch (ArgumentException ex)
        {
            return Fail($"{ex.Message}\n\n{Usage}");
        }
    }

    private static int Generate(int count, int seed, string root)
    {
        Console.WriteLine($"Generating {count} documents with seed {seed} into {root}");
        var documents = DatasetGenerator.Generate(count, seed);
        var failed = documents.Where(d => !d.Succeeded).ToList();
        if (failed.Count > 0)
        {
            Console.Error.WriteLine($"Label check FAILED for {failed.Count} document(s); nothing was written:");
            foreach (var (doc, problem) in failed.SelectMany(d => d.Problems.Select(p => (d, p))))
            {
                Console.Error.WriteLine($"  {problem.DocumentId} [{doc.Plan.Template.Name}, attempt {doc.Attempts}]: {problem.Kind} {problem.Category} \"{problem.Text}\" (labeled {problem.Expected}, found {problem.Found})");
            }

            return 1;
        }

        var manifest = DatasetFiles.Write(root, seed, documents);
        PrintSummary(documents.SelectMany(d => d.Labels).ToList(), documents.Count);
        var retried = documents.Count(d => d.Attempts > 1);
        Console.WriteLine($"Documents drawn again after a value collided with other text: {retried}");
        Console.WriteLine(string.Join(", ", manifest.Splits.Select(s => $"{s.Key}: {s.Value.Documents} documents, {s.Value.Labels} labels")));
        Console.WriteLine($"Label check passed: every label was found in the text PdfPig extracts.");
        Console.WriteLine($"Dataset SHA-256: {manifest.DatasetSha256}");
        return 0;
    }

    private static int Verify(string root)
    {
        Console.WriteLine($"Verifying {root}");
        var problems = DatasetVerifier.Verify(root);
        var manifest = DatasetFiles.ReadManifest(root);
        if (problems.Count > 0)
        {
            Console.Error.WriteLine($"Verification FAILED ({problems.Count} problem(s)):");
            foreach (var problem in problems)
            {
                Console.Error.WriteLine("  " + problem);
            }

            return 1;
        }

        var labels = DatasetFiles.Splits.SelectMany(s => DatasetFiles.ReadLabels(root, s)).ToList();
        PrintSummary(labels, manifest.Documents.Count);
        Console.WriteLine($"Verification passed: {manifest.Documents.Count} documents, {labels.Count} labels, dataset SHA-256 {manifest.DatasetSha256}.");
        return 0;
    }

    private static int Show(string id, string root)
    {
        var manifest = DatasetFiles.ReadManifest(root);
        var doc = manifest.Documents.FirstOrDefault(d => d.Id == id);
        if (doc is null)
        {
            return Fail($"No document {id} in {root}.");
        }

        var text = new PdfPigExtractor().Extract(File.ReadAllBytes(DatasetFiles.PdfPath(root, doc.Split, doc.Id))).Text;
        var labels = DatasetFiles.ReadLabels(root, doc.Split).Where(l => l.DocumentId == id).OrderBy(l => l.CharStart).ToList();

        Console.WriteLine($"{doc.Id} ({doc.Template}, {doc.Pages} page(s), {labels.Count} labels)");
        Console.WriteLine("Sensitive values are shown as [[CATEGORY: text]] and hard negatives as <<CATEGORY: text>>.");
        Console.WriteLine(new string('-', 80));
        var sb = new StringBuilder();
        var position = 0;
        var segments = labels
            .SelectMany(l => l.Segments.Select((s, i) => (Label: l, Segment: s, Part: i, Parts: l.Segments.Count)))
            .OrderBy(x => x.Segment.Start);
        foreach (var (label, segment, part, parts) in segments)
        {
            sb.Append(text, position, segment.Start - position);
            var (open, close) = label.Sensitive ? ("[[", "]]") : ("<<", ">>");
            var head = part == 0 ? $"{label.Category}: " : "…";
            var tail = part < parts - 1 ? "…" : string.Empty;
            sb.Append(CultureInfo.InvariantCulture, $"{open}{head}{text[segment.Start..segment.End]}{tail}{close}");
            position = segment.End;
        }

        sb.Append(text, position, text.Length - position);
        Console.WriteLine(sb.ToString().Replace(CanonicalText.PageSeparator.ToString(), "\n" + new string('=', 30) + " page break " + new string('=', 30) + "\n", StringComparison.Ordinal));
        Console.WriteLine(new string('-', 80));
        foreach (var label in labels)
        {
            var tags = label.Tags.Count > 0 ? $" [{string.Join(", ", label.Tags)}]" : string.Empty;
            Console.WriteLine($"{label.LabelId}  {(label.Sensitive ? "redact " : "release")}  {label.Category,-14} p{label.Page}{(label.EndPage != label.Page ? $"-{label.EndPage}" : string.Empty)}  \"{label.Text}\"{tags}");
        }

        return 0;
    }

    private static void PrintSummary(IReadOnlyList<GoldLabel> labels, int documents)
    {
        Console.WriteLine();
        Console.WriteLine($"{"Category",-16}{"Redact",8}{"Release",9}");
        foreach (var category in Categories.All)
        {
            Console.WriteLine($"{category.Code,-16}{labels.Count(l => l.Category == category.Code && l.Sensitive),8}{labels.Count(l => l.Category == category.Code && !l.Sensitive),9}");
        }

        Console.WriteLine($"{"Total",-16}{labels.Count(l => l.Sensitive),8}{labels.Count(l => !l.Sensitive),9}   in {documents} documents");
        Console.WriteLine();
        Console.WriteLine("Hard cases (labels per tag):");
        foreach (var tag in labels.SelectMany(l => l.Tags).GroupBy(t => t).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"  {tag.Key,-20}{tag.Count(),6}");
        }

        Console.WriteLine();
    }

    private static Dictionary<string, string> Options(string[] args)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                throw new ArgumentException($"Unexpected argument '{args[i]}'.");
            }

            options[args[i][2..]] = args[++i];
        }

        return options;
    }

    private static int Int(Dictionary<string, string> options, string name, int fallback)
    {
        if (!options.TryGetValue(name, out var value))
        {
            return fallback;
        }

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0
            ? n
            : throw new ArgumentException($"--{name} must be a positive whole number.");
    }

    private static string DefaultDirectory() =>
        Path.Combine(
            DatasetFiles.FindRepositoryRoot(Directory.GetCurrentDirectory()) ?? DatasetFiles.FindRepositoryRoot(AppContext.BaseDirectory)
                ?? throw new ArgumentException("Run inside the repository, or pass the directory explicitly."),
            "data",
            "synthetic");

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 2;
    }
}
