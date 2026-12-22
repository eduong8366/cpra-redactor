using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Redactor.Detection.Evaluation;

namespace Redactor.Eval;

internal sealed record DatasetDocument(string Id, string Split, string Template, int Pages, int Labels, string Sha256);

internal sealed record DatasetManifest(int FormatVersion, int Seed, string Extractor, string DatasetSha256, IReadOnlyList<DatasetDocument> Documents);

/// <summary>
/// Reads the synthetic dataset (see docs/labeling-guide.md) and checks it is the one the manifest describes:
/// every PDF's hash and the dataset hash are recomputed, so a report can only cite a dataset it really read.
/// </summary>
internal sealed class Dataset
{
    public static readonly string[] Splits = ["dev", "test"];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private Dataset(string root, DatasetManifest manifest)
    {
        Root = root;
        Manifest = manifest;
    }

    public string Root { get; }

    public DatasetManifest Manifest { get; }

    public static Dataset Open(string root)
    {
        var manifest = JsonSerializer.Deserialize<DatasetManifest>(File.ReadAllText(Path.Combine(root, "manifest.json")), Json)
            ?? throw new InvalidDataException("The manifest is empty.");
        var dataset = new Dataset(root, manifest);

        foreach (var doc in manifest.Documents)
        {
            var actual = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(dataset.PdfPath(doc))));
            if (actual != doc.Sha256)
            {
                throw new InvalidDataException($"{doc.Id}.pdf does not match its hash in the manifest. Regenerate or restore the dataset.");
            }
        }

        if (dataset.ComputeHash() != manifest.DatasetSha256)
        {
            throw new InvalidDataException("The dataset hash does not match the manifest: a labels file was changed.");
        }

        return dataset;
    }

    public string PdfPath(DatasetDocument doc) => Path.Combine(Root, doc.Split, doc.Id + ".pdf");

    public IReadOnlyList<GoldLabel> Labels(string split) =>
        File.ReadAllLines(Path.Combine(Root, split, "labels.jsonl"))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<GoldLabel>(line, Json) ?? throw new InvalidDataException("Empty label line."))
            .ToList();

    /// <summary>Same definition as the generator's: each split's labels file, then its PDFs' ids and hashes.</summary>
    private string ComputeHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var split in Splits)
        {
            hash.AppendData(File.ReadAllBytes(Path.Combine(Root, split, "labels.jsonl")));
            foreach (var doc in Manifest.Documents.Where(d => d.Split == split).OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                hash.AppendData(Encoding.ASCII.GetBytes($"{doc.Id} {doc.Sha256}\n"));
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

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
