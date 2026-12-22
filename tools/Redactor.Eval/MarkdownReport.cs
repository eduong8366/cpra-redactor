using System.Globalization;
using System.Text;

namespace Redactor.Eval;

/// <summary>Writes an <see cref="EvalReport"/> as Markdown for docs/eval.</summary>
internal static class MarkdownReport
{
    public static string Write(EvalReport report)
    {
        var r = report.Run;
        var s = report.Summary;
        var md = new StringBuilder();
        md.AppendLine(CultureInfo.InvariantCulture, $"# Evaluation: {r.Name}");
        md.AppendLine();
        md.AppendLine("Written by `tools/Redactor.Eval`. The documents and labels are synthetic ([labeling guide](../labeling-guide.md)); the labels follow a dataset convention, not a legal ruling.");
        md.AppendLine();
        md.AppendLine("| Run | |");
        md.AppendLine("|---|---|");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Mode | {r.Mode}, rule set `{r.RulesVersion}` |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Split | `{r.Split}`: {s.Documents} documents, {s.Pages} pages, {s.SensitiveLabels} sensitive and {s.ReleasedLabels} released labels |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Dataset SHA-256 | `{r.DatasetSha256}` |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Commit | `{r.GitCommit}`{(r.GitDirty ? " with uncommitted changes" : string.Empty)} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Extractor | {r.Extractor} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Date | {r.CreatedUtc:yyyy-MM-dd HH:mm} UTC ({r.ElapsedSeconds.ToString(CultureInfo.InvariantCulture)} s) |");
        md.AppendLine();

        md.AppendLine("## Summary");
        md.AppendLine();
        md.AppendLine("| Scope | Sensitive labels | Recall | Precision | F2 | Character leak rate |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|");
        md.AppendLine(CultureInfo.InvariantCulture, $"| Categories the rules cover | {s.RuleCategories.Labels} | {Pct(s.RuleCategories.Recall)} | {Pct(s.RuleCategories.Precision)} | {Num(s.RuleCategories.F2)} | {Pct(s.RuleCategories.LeakRate)} |");
        md.AppendLine(CultureInfo.InvariantCulture, $"| All categories | {s.AllCategories.Labels} | {Pct(s.AllCategories.Recall)} | {Pct(s.AllCategories.Precision)} | {Num(s.AllCategories.F2)} | {Pct(s.AllCategories.LeakRate)} |");
        md.AppendLine();
        md.AppendLine(CultureInfo.InvariantCulture, $"Released values (`sensitive: false`) flagged by mistake: {s.Released.Flagged} of {s.Released.Labels} ({Pct(s.Released.FlaggedRate)}).");
        md.AppendLine();
        if (r.Split == "dev")
        {
            md.AppendLine("The rules were developed while looking at this split, so these numbers are optimistic. The held-out `test` split is measured once, in S11, for the rules-only versus rules-plus-AI comparison.");
            md.AppendLine();
        }


        md.AppendLine("## By category");
        md.AppendLine();
        md.AppendLine("| Category | Rules | Sensitive | Detected | Recall | Detections | Precision | F2 | Leak rate | Released flagged |");
        md.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var c in s.Categories)
        {
            var m = c.Metrics;
            md.AppendLine(CultureInfo.InvariantCulture, $"| `{c.Code}` {c.Name} | {(c.CoveredByRules ? "yes" : "no (AI, S10)")} | {m.Labels} | {m.Detected} | {Pct(m.Recall)} | {m.Detections} | {Pct(m.Precision)} | {Num(m.F2)} | {Pct(m.LeakRate)} | {Release(c.Released)} |");
        }

        md.AppendLine();
        md.AppendLine("## Hard cases by tag");
        md.AppendLine();
        md.AppendLine("Recall and leak rate over the sensitive labels with each tag (all categories, so tags on names and addresses show what the rules leave to the AI detector), and how many released labels with the tag were flagged.");
        md.AppendLine();
        md.AppendLine("| Tag | Sensitive | Detected | Recall | Leak rate | Released flagged |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|");
        foreach (var t in s.Tags)
        {
            var m = t.Sensitive;
            md.AppendLine(CultureInfo.InvariantCulture, $"| `{t.Tag}` | {m?.Labels.ToString(CultureInfo.InvariantCulture) ?? "–"} | {m?.Detected.ToString(CultureInfo.InvariantCulture) ?? "–"} | {Pct(m?.Recall)} | {Pct(m?.LeakRate)} | {(t.Released is { } rel ? Release(rel) : "–")} |");
        }

        md.AppendLine();
        md.AppendLine("## Detectors");
        md.AppendLine();
        md.AppendLine("| Id | Category | What it looks for |");
        md.AppendLine("|---|---|---|");
        foreach (var d in report.Detectors)
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"| `{d.Id}` | `{d.Category}` | {d.Description} |");
        }

        var covered = s.Categories.Where(c => c.CoveredByRules).Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        var missedRules = report.Missed.Where(m => covered.Contains(m.Category)).ToList();
        md.AppendLine();
        md.AppendLine("## Missed items");
        md.AppendLine();
        md.AppendLine("Sensitive labels that no detection of their category overlaps, or that are only partly covered.");
        md.AppendLine();
        if (missedRules.Count == 0)
        {
            md.AppendLine("In the categories the rules cover: none.");
        }
        else
        {
            md.AppendLine("| Label | Category | Text | Tags | Covered characters |");
            md.AppendLine("|---|---|---|---|---:|");
            foreach (var m in missedRules)
            {
                md.AppendLine(CultureInfo.InvariantCulture, $"| {m.LabelId} | `{m.Category}`{(m.FlaggedAsOtherCategory ? " (flagged as another category)" : string.Empty)} | {Cell(m.Text)} | {string.Join(", ", m.Tags)} | {m.Covered} of {m.Characters} |");
            }
        }

        md.AppendLine();
        md.AppendLine("Categories the rules do not cover (left to the AI detector in S10):");
        md.AppendLine();
        foreach (var c in s.Categories.Where(c => !c.CoveredByRules))
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"- `{c.Code}`: {c.Metrics.Labels - c.Metrics.Detected} of {c.Metrics.Labels} missed.");
        }

        md.AppendLine();
        md.AppendLine("## False positives");
        md.AppendLine();
        md.AppendLine("Detections that do not overlap a sensitive label of their category. *HardNegative*: a labeled value that is released under the guide (an office's phone number, an official's work email, a case number shaped like an SSN). *Unlabeled*: text with no label. *WrongCategory*: a sensitive value, named as another category.");
        md.AppendLine();
        foreach (var group in report.FalsePositives.GroupBy(f => (f.Kind, f.Category)).OrderBy(g => g.Key.Kind, StringComparer.Ordinal).ThenBy(g => g.Key.Category, StringComparer.Ordinal))
        {
            md.AppendLine(CultureInfo.InvariantCulture, $"- **{group.Key.Kind}, `{group.Key.Category}`**: {group.Count()}");
        }

        if (report.FalsePositives.Count > 0)
        {
            md.AppendLine();
            md.AppendLine("| Document | Kind | Category | Detector | Text | Labels |");
            md.AppendLine("|---|---|---|---|---|---|");
            foreach (var f in report.FalsePositives)
            {
                md.AppendLine(CultureInfo.InvariantCulture, $"| {f.DocumentId} | {f.Kind} | `{f.Category}` | `{f.Detector}` | {Cell(f.Text)} | {string.Join(", ", f.LabelIds)} |");
            }
        }

        md.AppendLine();
        md.AppendLine("## Definitions");
        md.AppendLine();
        md.AppendLine("- **Recall**: sensitive labels overlapped by a detection of the same category, divided by all sensitive labels.");
        md.AppendLine("- **Precision**: detections that overlap a sensitive label of their category, divided by all detections.");
        md.AppendLine("- **F2**: 5PR / (4P + R). Recall counts four times as much as precision, because a miss releases private information while an extra suggestion costs a reviewer a click.");
        md.AppendLine("- **Character leak rate**: printed characters of sensitive labels (their `segments`) that no detection of any category covers, divided by all such characters. It is what would be released if exactly the suggestions were redacted.");
        md.AppendLine("- **Released flagged**: labels marked `sensitive: false` that any detection overlaps.");
        md.AppendLine();
        md.AppendLine("Reproduce with:");
        md.AppendLine();
        md.AppendLine("```");
        md.AppendLine(CultureInfo.InvariantCulture, $"dotnet run --project tools/Redactor.Eval -- --split {r.Split}");
        md.AppendLine("```");
        return md.ToString().ReplaceLineEndings("\n");
    }

    private static string Pct(double? value) => value is { } v ? (v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%" : "–";

    private static string Num(double? value) => value is { } v ? v.ToString("0.000", CultureInfo.InvariantCulture) : "–";

    private static string Release(ReleaseRow row) => row.Labels == 0 ? "–" : $"{row.Flagged} of {row.Labels}";

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);
}
