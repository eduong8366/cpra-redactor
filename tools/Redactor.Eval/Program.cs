using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Redactor.Eval;

/// <summary>
/// Measures detection on the synthetic dataset and writes Markdown and JSON reports.
/// <code>
/// dotnet run --project tools/Redactor.Eval -- [--split dev] [--name rules-only-dev] [--dir data/synthetic] [--out docs/eval]
/// </code>
/// The test split is held out for the final measurement (S11) and needs <c>--allow-test</c>.
/// </summary>
internal static class Program
{
    private const string Usage = """
        Usage: [--split dev] [--name <report name>] [--dir <dataset dir>] [--out <report dir>] [--allow-test]
          --split       dev (default) or test. The test split is held out; running on it needs --allow-test.
          --name        Report file name without extension (default: rules-only-<split>).
          --dir         Dataset directory (default: data/synthetic in the repository).
          --out         Report directory (default: docs/eval in the repository).
        """;

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Dictionary<string, string?> options;
        try
        {
            options = Options(args);
        }
        catch (ArgumentException ex)
        {
            return Fail($"{ex.Message}\n\n{Usage}");
        }

        var split = options.GetValueOrDefault("split") ?? "dev";
        if (!Dataset.Splits.Contains(split))
        {
            return Fail($"Unknown split '{split}'.\n\n{Usage}");
        }

        if (split == "test" && !options.ContainsKey("allow-test"))
        {
            return Fail("The test split is held out for the final evaluation (S11). Pass --allow-test to run on it anyway.");
        }

        var root = Dataset.FindRepositoryRoot(Directory.GetCurrentDirectory()) ?? Dataset.FindRepositoryRoot(AppContext.BaseDirectory);
        var datasetDir = options.GetValueOrDefault("dir") ?? (root is null ? null : Path.Combine(root, "data", "synthetic"));
        var outDir = options.GetValueOrDefault("out") ?? (root is null ? null : Path.Combine(root, "docs", "eval"));
        if (datasetDir is null || outDir is null)
        {
            return Fail("Run inside the repository, or pass --dir and --out.");
        }

        var name = options.GetValueOrDefault("name") ?? $"{EvalRunner.RulesOnly}-{split}";
        Console.WriteLine($"Evaluating {EvalRunner.RulesOnly} on {split} from {datasetDir}");

        var dataset = Dataset.Open(datasetDir);
        var report = EvalRunner.Run(dataset, split, name, root ?? datasetDir);

        Directory.CreateDirectory(outDir);
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var jsonPath = Path.Combine(outDir, name + ".json");
        var mdPath = Path.Combine(outDir, name + ".md");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, JsonOptions).ReplaceLineEndings("\n") + "\n", utf8);
        File.WriteAllText(mdPath, MarkdownReport.Write(report), utf8);

        var s = report.Summary;
        Console.WriteLine($"Rule categories: recall {s.RuleCategories.Recall:P1}, precision {s.RuleCategories.Precision:P1}, F2 {s.RuleCategories.F2:0.000}, leak {s.RuleCategories.LeakRate:P1}");
        Console.WriteLine($"All categories:  recall {s.AllCategories.Recall:P1}, leak {s.AllCategories.LeakRate:P1}");
        Console.WriteLine($"Released values flagged: {s.Released.Flagged} of {s.Released.Labels}");
        Console.WriteLine($"Wrote {mdPath} and {jsonPath}");
        return 0;
    }

    private static Dictionary<string, string?> Options(string[] args)
    {
        var options = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Unexpected argument '{args[i]}'.");
            }

            var key = args[i][2..];
            if (key == "allow-test")
            {
                options[key] = null;
                continue;
            }

            if (key is not ("split" or "name" or "dir" or "out") || i + 1 >= args.Length)
            {
                throw new ArgumentException($"Unknown option or missing value: '{args[i]}'.");
            }

            options[key] = args[++i];
        }

        return options;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 2;
    }
}
