using System.Text.RegularExpressions;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.Infrastructure.Documents;
using Redactor.SyntheticData.Generation;
using Redactor.SyntheticData.Templates;

namespace Redactor.SyntheticData.Tests;

public class DatasetGeneratorTests
{
    // Two documents per template; small enough to run quickly, large enough to cover every template twice.
    private static readonly Lazy<IReadOnlyList<GeneratedDocument>> Sample = new(() => DatasetGenerator.Generate(20, 7));

    [Fact]
    public void The_plan_splits_every_template_70_30()
    {
        var plan = DatasetGenerator.Plan(100);

        plan.Count(p => p.Split == DatasetGenerator.DevSplit).ShouldBe(70);
        plan.Count(p => p.Split == DatasetGenerator.TestSplit).ShouldBe(30);
        plan.Select(p => p.Id).Distinct().Count().ShouldBe(100);
        foreach (var template in TemplateCatalog.All)
        {
            plan.Count(p => p.Template == template && p.Split == DatasetGenerator.DevSplit).ShouldBe(7, template.Name);
            plan.Count(p => p.Template == template && p.Split == DatasetGenerator.TestSplit).ShouldBe(3, template.Name);
        }

        plan[0].Id.ShouldBe("dev-001");
        plan.First(p => p.Split == DatasetGenerator.TestSplit).Id.ShouldBe("test-001");
    }

    [Fact]
    public void Template_names_are_unique()
    {
        TemplateCatalog.All.Select(t => t.Name).Distinct().Count().ShouldBe(TemplateCatalog.All.Count);
        TemplateCatalog.All.Count.ShouldBe(10);
    }

    [Fact]
    public void Every_label_is_found_in_the_text_PdfPig_extracts()
    {
        var problems = Sample.Value.SelectMany(d => d.Problems).ToList();

        problems.ShouldBeEmpty(string.Join("; ", problems.Select(p => $"{p.DocumentId} {p.Kind} {p.Category} \"{p.Text}\"")));
        Sample.Value.ShouldAllBe(d => d.Labels.Count >= 5);
    }

    [Fact]
    public void Labels_cover_exactly_their_text()
    {
        foreach (var doc in Sample.Value)
        {
            foreach (var label in doc.Labels)
            {
                var covered = LabelLocator.SegmentText(doc.Text, label.Segments);
                Squeeze(covered).ShouldBe(Squeeze(label.Text), label.LabelId);
                label.Segments[0].Start.ShouldBe(label.CharStart);
                label.Segments[^1].End.ShouldBe(label.CharEnd);
            }

            doc.Labels.Select(l => l.LabelId).ShouldBeUnique();
            doc.Labels.Select(l => l.CharStart).ShouldBeInOrder();
        }
    }

    [Fact]
    public void Generation_is_reproducible()
    {
        var plan = DatasetGenerator.Plan(20);
        var extractor = new PdfPigExtractor();

        foreach (var planned in plan.Take(TemplateCatalog.All.Count))
        {
            var again = DatasetGenerator.GenerateOne(planned, 7, extractor);
            var first = Sample.Value[planned.Index];
            again.Pdf.ShouldBe(first.Pdf, planned.Id);
            again.Labels.ShouldBe(first.Labels, LabelComparer.Instance, ignoreOrder: false, customMessage: planned.Id);
        }
    }

    [Fact]
    public void A_different_seed_gives_different_documents()
    {
        var planned = DatasetGenerator.Plan(1)[0];
        var a = DatasetGenerator.GenerateOne(planned, 1, new PdfPigExtractor());
        var b = DatasetGenerator.GenerateOne(planned, 2, new PdfPigExtractor());

        a.Text.Text.ShouldNotBe(b.Text.Text);
    }

    [Fact]
    public void The_sample_covers_every_category_and_the_planned_hard_cases()
    {
        var labels = Sample.Value.SelectMany(d => d.Labels).ToList();

        foreach (var category in Categories.All)
        {
            labels.ShouldContain(l => l.Category == category.Code && l.Sensitive, category.Code);
        }

        string[] planned =
        [
            LabelTags.LineWrapped, LabelTags.PageSpanning, LabelTags.LookAlike, LabelTags.OfficialCapacity,
            LabelTags.PublicInfo, LabelTags.SurnameOnly, LabelTags.Table, LabelTags.FormField, LabelTags.HyphenatedName,
        ];
        foreach (var tag in planned)
        {
            labels.ShouldContain(l => l.Tags.Contains(tag), tag);
        }

        labels.Where(l => l.Tags.Contains(LabelTags.PageSpanning)).ShouldAllBe(l => l.Segments.Count > 1 && l.EndPage > l.Page);
        labels.Where(l => l.Tags.Contains(LabelTags.OfficialCapacity) || l.Tags.Contains(LabelTags.LookAlike)).ShouldAllBe(l => !l.Sensitive);
    }

    [Fact]
    public void Every_case_file_has_a_page_spanning_address()
    {
        var caseFiles = Sample.Value.Where(d => d.Plan.Template is CaseFile).ToList();

        caseFiles.ShouldNotBeEmpty();
        caseFiles.ShouldAllBe(d => d.Labels.Any(l => l.Category == Categories.HomeAddress && l.Tags.Contains(LabelTags.PageSpanning)));
    }

    [Fact]
    public void Generated_values_are_fictional_and_well_formed()
    {
        var labels = Sample.Value.SelectMany(d => d.Labels).ToList();

        // Phone numbers are in the 555-0100..0199 range reserved for fiction.
        labels.Where(l => l.Category == Categories.Phone).ShouldAllBe(l => Regex.IsMatch(l.Text, @"^\(?\d{3}\)?[ .-]555[.-]01\d\d$"));

        // Email domains are reserved example domains.
        labels.Where(l => l.Category == Categories.Email).ShouldAllBe(l => Regex.IsMatch(l.Text, @"@(example\.(com|net|org)|mail\.example|cityofriverbend\.example)$"));

        // Look-alike case numbers either use an invalid SSN area (9xx) or sit next to "Case number".
        foreach (var ssn in labels.Where(l => l.Category == Categories.Ssn))
        {
            Regex.IsMatch(ssn.Text, @"^\d{3}-\d{2}-\d{4}$").ShouldBeTrue(ssn.Text);
            var area = int.Parse(ssn.Text[..3], System.Globalization.CultureInfo.InvariantCulture);
            if (ssn.Sensitive)
            {
                area.ShouldBeInRange(1, 899);
                area.ShouldNotBe(666);
            }
        }

        foreach (var number in labels.Where(l => l.Category == Categories.FinancialAccount).Select(l => l.Text.Replace(" ", string.Empty, StringComparison.Ordinal)))
        {
            number.ShouldAllBe(c => char.IsAsciiDigit(c));
            switch (number.Length)
            {
                case 16:
                    LuhnValid(number).ShouldBeTrue(number);
                    break;
                case 9:
                    AbaValid(number).ShouldBeTrue(number);
                    break;
                default:
                    number.Length.ShouldBeInRange(10, 12);
                    break;
            }
        }

        labels.Where(l => l.Category == Categories.DriversLicense).ShouldAllBe(l => Regex.IsMatch(l.Text, "^[A-Z][0-9]{7}$"));
    }

    private static string Squeeze(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c)));

    private static bool LuhnValid(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[digits.Length - 1 - i] - '0';
            if (i % 2 == 1)
            {
                d = d * 2 > 9 ? (d * 2) - 9 : d * 2;
            }

            sum += d;
        }

        return sum % 10 == 0;
    }

    private static bool AbaValid(string d)
    {
        int D(int i) => d[i] - '0';
        return ((3 * (D(0) + D(3) + D(6))) + (7 * (D(1) + D(4) + D(7))) + D(2) + D(5) + D(8)) % 10 == 0;
    }

    private sealed class LabelComparer : IEqualityComparer<GoldLabel>
    {
        public static readonly LabelComparer Instance = new();

        public bool Equals(GoldLabel? x, GoldLabel? y) =>
            x is not null && y is not null && x with { Segments = [], Tags = [] } == y with { Segments = [], Tags = [] }
            && x.Segments.SequenceEqual(y.Segments) && x.Tags.SequenceEqual(y.Tags);

        public int GetHashCode(GoldLabel obj) => HashCode.Combine(obj.LabelId, obj.CharStart);
    }
}
