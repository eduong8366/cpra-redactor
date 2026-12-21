using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Output;

internal sealed record ManifestDocument(string Id, string Split, string Template, int Seed, int Attempts, int Pages, int Labels, string Sha256);

internal sealed record SplitSummary(int Documents, int Labels, int SensitiveLabels);

internal sealed record Manifest(
    int FormatVersion,
    int Seed,
    int Count,
    string Extractor,
    string DatasetSha256,
    IReadOnlyDictionary<string, SplitSummary> Splits,
    IReadOnlyList<ManifestDocument> Documents);

/// <summary>
/// The dataset on disk: <c>manifest.json</c> at the root and, per split, the PDFs and <c>labels.jsonl</c>
/// (one <see cref="GoldLabel"/> per line, ordered by document and offset). Nothing time-dependent is written,
/// so generating twice with the same seed gives the same files.
/// </summary>
internal static class DatasetFiles
{
    public const string ManifestFile = "manifest.json";
    public const string LabelsFile = "labels.jsonl";
    public const int FormatVersion = 1;

    public static readonly string[] Splits = [DatasetGenerator.DevSplit, DatasetGenerator.TestSplit];

    private static readonly JsonSerializerOptions LineOptions = new(JsonSerializerDefaults.Web)
    {
        // Keep apostrophes and similar characters readable; the files are data, never embedded in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions ManifestOptions = new(LineOptions) { WriteIndented = true };

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string Extractor =>
        $"PdfPig {typeof(UglyToad.PdfPig.PdfDocument).Assembly.GetName().Version?.ToString(3)}: nearest-neighbour words, Docstrum blocks, unsupervised reading order";

    public static Manifest Write(string root, int seed, IReadOnlyList<GeneratedDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        foreach (var split in Splits)
        {
            var dir = Path.Combine(root, split);
            Directory.CreateDirectory(dir);
            foreach (var old in Directory.EnumerateFiles(dir, "*.pdf"))
            {
                File.Delete(old);
            }
        }

        foreach (var doc in documents)
        {
            File.WriteAllBytes(PdfPath(root, doc.Plan.Split, doc.Plan.Id), doc.Pdf);
        }

        foreach (var split in Splits)
        {
            var lines = documents
                .Where(d => d.Plan.Split == split)
                .OrderBy(d => d.Plan.Id, StringComparer.Ordinal)
                .SelectMany(d => d.Labels)
                .Select(l => JsonSerializer.Serialize(l, LineOptions) + "\n");
            File.WriteAllText(Path.Combine(root, split, LabelsFile), string.Concat(lines), Utf8);
        }

        var manifestDocs = documents
            .OrderBy(d => d.Plan.Split, StringComparer.Ordinal)
            .ThenBy(d => d.Plan.Id, StringComparer.Ordinal)
            .Select(d => new ManifestDocument(d.Plan.Id, d.Plan.Split, d.Plan.Template.Name, d.Seed, d.Attempts, d.Text.Pages.Count, d.Labels.Count, Sha256(d.Pdf)))
            .ToList();

        var splits = Splits.ToDictionary(
            s => s,
            s => new SplitSummary(
                documents.Count(d => d.Plan.Split == s),
                documents.Where(d => d.Plan.Split == s).Sum(d => d.Labels.Count),
                documents.Where(d => d.Plan.Split == s).Sum(d => d.Labels.Count(l => l.Sensitive))));

        var manifest = new Manifest(FormatVersion, seed, documents.Count, Extractor, DatasetHash(root, manifestDocs), splits, manifestDocs);
        File.WriteAllText(Path.Combine(root, ManifestFile), JsonSerializer.Serialize(manifest, ManifestOptions).ReplaceLineEndings("\n") + "\n", Utf8);
        return manifest;
    }

    public static Manifest ReadManifest(string root) =>
        JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(root, ManifestFile)), ManifestOptions)
        ?? throw new InvalidDataException("The manifest is empty.");

    public static IReadOnlyList<GoldLabel> ReadLabels(string root, string split) =>
        File.ReadAllLines(Path.Combine(root, split, LabelsFile))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<GoldLabel>(line, LineOptions) ?? throw new InvalidDataException("Empty label line."))
            .ToList();

    public static string PdfPath(string root, string split, string id) => Path.Combine(root, split, id + ".pdf");

    /// <summary>
    /// SHA-256 over each split's <c>labels.jsonl</c> and the hashes of its PDFs. Evaluation reports record it,
    /// so a result can be tied to the exact dataset it came from.
    /// </summary>
    public static string DatasetHash(string root, IReadOnlyList<ManifestDocument> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var split in Splits)
        {
            hash.AppendData(File.ReadAllBytes(Path.Combine(root, split, LabelsFile)));
            foreach (var doc in documents.Where(d => d.Split == split).OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                hash.AppendData(Encoding.ASCII.GetBytes($"{doc.Id} {doc.Sha256}\n"));
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    public static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The repository root (the folder with Redactor.slnx), searched upward from <paramref name="start"/>.</summary>
    public static string? FindRepositoryRoot(string start)
    {
        for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Redactor.slnx")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}
