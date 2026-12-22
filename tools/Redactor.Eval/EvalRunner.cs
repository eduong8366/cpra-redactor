using System.Diagnostics;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Rules;
using Redactor.Infrastructure.Documents;

namespace Redactor.Eval;

/// <summary>Extracts each document of a split with the application's extractor, runs the rules and scores them.</summary>
internal static class EvalRunner
{
    public const string RulesOnly = "rules-only";

    public static EvalReport Run(Dataset dataset, string split, string name, string repositoryRoot)
    {
        var clock = Stopwatch.StartNew();
        var extractor = new PdfPigExtractor();
        var labels = dataset.Labels(split).ToLookup(l => l.DocumentId, StringComparer.Ordinal);
        var documents = new List<ScoredDocument>();
        var pages = 0;

        foreach (var doc in dataset.Manifest.Documents.Where(d => d.Split == split).OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            var text = extractor.Extract(File.ReadAllBytes(dataset.PdfPath(doc)));
            pages += text.Pages.Count;
            documents.Add(new ScoredDocument(doc.Id, text.Text, labels[doc.Id].ToList(), RuleEngine.Detect(text)));
        }

        var card = Scorer.Score(documents);
        var (commit, dirty) = Git.Head(repositoryRoot);
        var run = new RunInfo(
            name,
            RulesOnly,
            DateTime.UtcNow,
            commit,
            dirty,
            split,
            dataset.Manifest.DatasetSha256,
            dataset.Manifest.Extractor,
            RuleEngine.Version,
            Math.Round(clock.Elapsed.TotalSeconds, 1));

        return EvalReport.Build(run, pages, card);
    }
}

internal static class Git
{
    /// <summary>The commit checked out and whether there are uncommitted changes outside docs/; "unknown" outside a repository.</summary>
    public static (string Commit, bool Dirty) Head(string repositoryRoot)
    {
        var commit = RunGit(repositoryRoot, "rev-parse", "HEAD")?.Trim();

        // Reports are written to docs/, so they do not count as changes to the code that produced them.
        var status = RunGit(repositoryRoot, "status", "--porcelain", "--", ".", ":(exclude)docs");
        return (string.IsNullOrEmpty(commit) ? "unknown" : commit, !string.IsNullOrWhiteSpace(status));
    }

    private static string? RunGit(string directory, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo("git")
            {
                WorkingDirectory = directory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
