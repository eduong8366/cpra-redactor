using Redactor.SyntheticData.Generation;
using Redactor.SyntheticData.Output;

namespace Redactor.SyntheticData.Tests;

/// <summary>
/// Guards the dataset in <c>data/synthetic</c>: it still lines up with the current extractor, and it is what
/// the generator produces today (so a template change without regenerating is caught).
/// </summary>
public class CommittedDatasetTests
{
    private static readonly string Root = Path.Combine(
        DatasetFiles.FindRepositoryRoot(AppContext.BaseDirectory) ?? throw new InvalidOperationException("Repository root not found."),
        "data",
        "synthetic");

    [Fact]
    public void The_committed_dataset_verifies_against_the_current_extractor()
    {
        var problems = DatasetVerifier.Verify(Root);

        problems.ShouldBeEmpty(string.Join("\n", problems));
    }

    [Fact]
    public void The_committed_dataset_is_100_documents_split_70_30()
    {
        var manifest = DatasetFiles.ReadManifest(Root);

        manifest.Count.ShouldBe(100);
        manifest.Splits[DatasetGenerator.DevSplit].Documents.ShouldBe(70);
        manifest.Splits[DatasetGenerator.TestSplit].Documents.ShouldBe(30);
        manifest.Extractor.ShouldBe(DatasetFiles.Extractor);
    }

    [Fact]
    public void Regenerating_with_the_committed_seed_reproduces_the_committed_files()
    {
        var manifest = DatasetFiles.ReadManifest(Root);
        var output = Directory.CreateTempSubdirectory("synthetic-");
        try
        {
            var regenerated = DatasetFiles.Write(output.FullName, manifest.Seed, DatasetGenerator.Generate(manifest.Count, manifest.Seed));

            regenerated.DatasetSha256.ShouldBe(
                manifest.DatasetSha256,
                "The templates changed without regenerating. Run: dotnet run --project tools/Redactor.SyntheticData -- --count 100 --seed 42");
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }
}
