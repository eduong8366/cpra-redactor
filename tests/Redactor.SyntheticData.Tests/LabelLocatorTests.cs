using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.Detection.Text;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Tests;

public class LabelLocatorTests
{
    private static readonly string[] Footer = ["SYNTHETIC TEST DOCUMENT.", "Page 1 of 2"];
    private static readonly string[] Header = ["City of Riverbend", "Code Enforcement"];

    [Fact]
    public void Finds_a_value_on_one_line()
    {
        var text = Canonical(["Call Maria Lopez at (916) 555-0142 today."]);

        var result = Locate(text, Pending("(916) 555-0142", Categories.Phone));

        result.Problems.ShouldBeEmpty();
        var label = result.Labels.ShouldHaveSingleItem();
        text.Slice(label.CharStart, label.CharEnd).ShouldBe("(916) 555-0142");
        label.Segments.ShouldBe([new CharRange(label.CharStart, label.CharEnd)]);
        label.Page.ShouldBe(1);
        label.EndPage.ShouldBe(1);
        label.Occurrence.ShouldBe(1);
        label.Tags.ShouldBeEmpty();
    }

    [Fact]
    public void Finds_a_value_wrapped_onto_the_next_line()
    {
        var text = Canonical(["Mailing address: 4521 Sycamore Lane,", "Riverbend, CA 95899"]);

        var result = Locate(text, Pending("4521 Sycamore Lane, Riverbend, CA 95899", Categories.HomeAddress));

        var label = result.Labels.ShouldHaveSingleItem();
        text.Slice(label.CharStart, label.CharEnd).ShouldBe("4521 Sycamore Lane,\nRiverbend, CA 95899");
        label.Tags.ShouldBe([LabelTags.LineWrapped]);
    }

    [Fact]
    public void A_page_spanning_value_leaves_out_the_footer_and_header_between_its_parts()
    {
        var text = Canonical(
            ["Owner's address: 7897 Willowbrook Drive", .. Footer],
            [.. Header, "Riverbend, CA 95898", "More text."]);

        var result = Locate(text, Pending("7897 Willowbrook Drive Riverbend, CA 95898", Categories.HomeAddress));

        result.Problems.ShouldBeEmpty();
        var label = result.Labels.ShouldHaveSingleItem();
        label.Segments.Count.ShouldBe(2);
        text.Slice(label.Segments[0].Start, label.Segments[0].End).ShouldBe("7897 Willowbrook Drive");
        text.Slice(label.Segments[1].Start, label.Segments[1].End).ShouldBe("Riverbend, CA 95898");
        label.Page.ShouldBe(1);
        label.EndPage.ShouldBe(2);
        label.Tags.ShouldBe([LabelTags.PageSpanning]);
    }

    [Fact]
    public void A_page_gap_is_limited_to_a_few_furniture_lines()
    {
        var manyLines = Enumerable.Range(1, LabelLocator.MaxFurnitureLines + 1).Select(i => $"Line {i}").ToArray();
        var text = Canonical(["Address: 7897 Willowbrook Drive", .. manyLines], ["Riverbend, CA 95898"]);

        var result = Locate(text, Pending("7897 Willowbrook Drive Riverbend, CA 95898", Categories.HomeAddress));

        result.Labels.ShouldBeEmpty();
        result.Problems.ShouldHaveSingleItem().Kind.ShouldBe(LocateProblemKind.NotFound);
    }

    [Fact]
    public void Finds_a_hyphenated_name_broken_after_the_hyphen()
    {
        var text = Canonical(["The tenant, Hana Kowalski-", "Nakamura, reported a leak."]);

        var result = Locate(text, Pending("Hana Kowalski-Nakamura", Categories.PersonName));

        var label = result.Labels.ShouldHaveSingleItem();
        label.Text.ShouldBe("Hana Kowalski-Nakamura");
        label.Tags.ShouldBe([LabelTags.HyphenBreak, LabelTags.LineWrapped]);
    }

    [Fact]
    public void Finds_a_word_broken_inside_a_narrow_table_cell()
    {
        var text = Canonical(["annemarie.jeffers", "on@example.net"]);

        var result = Locate(text, Pending("annemarie.jefferson@example.net", Categories.Email));

        var label = result.Labels.ShouldHaveSingleItem();
        label.Tags.ShouldBe([LabelTags.LineWrapped, LabelTags.WordBreak]);
    }

    [Fact]
    public void Longer_values_claim_their_text_before_shorter_ones()
    {
        var text = Canonical(["The tenant, Maria Lopez, called. Lopez said the heat is out."]);

        var result = Locate(text, Pending("Maria Lopez", Categories.PersonName), Pending("Lopez", Categories.PersonName));

        result.Problems.ShouldBeEmpty();
        result.Labels.Select(l => text.Slice(l.CharStart, l.CharEnd)).ShouldBe(["Maria Lopez", "Lopez"]);
        result.Labels[1].CharStart.ShouldBe(text.Text.IndexOf("Lopez said", StringComparison.Ordinal));
    }

    [Fact]
    public void Matches_only_whole_words()
    {
        var text = Canonical(["Meet at the Hillcrest gate."]);

        var result = Locate(text, Pending("Hill", Categories.PersonName));

        result.Problems.ShouldHaveSingleItem().Kind.ShouldBe(LocateProblemKind.NotFound);
    }

    [Fact]
    public void Matching_is_case_sensitive()
    {
        var text = Canonical(["Will Price said the unit price was fair."]);

        var result = Locate(text, Pending("Price", Categories.PersonName));

        result.Problems.ShouldBeEmpty();
        result.Labels.ShouldHaveSingleItem().CharStart.ShouldBe(5);
    }

    [Fact]
    public void A_value_that_also_appears_unlabeled_is_reported_as_too_many()
    {
        var text = Canonical(["Ms. Bell rang the bell. Bell left."]);

        var result = Locate(text, Pending("Bell", Categories.PersonName));

        var problem = result.Problems.ShouldHaveSingleItem();
        problem.Kind.ShouldBe(LocateProblemKind.TooMany);
        problem.Expected.ShouldBe(1);
        problem.Found.ShouldBe(2);
    }

    [Fact]
    public void A_value_written_more_often_than_it_appears_is_reported_as_too_few()
    {
        var text = Canonical(["Call 916-555-0142."]);

        var result = Locate(text, Pending("916-555-0142", Categories.Phone), Pending("916-555-0142", Categories.Phone));

        result.Problems.ShouldHaveSingleItem().Kind.ShouldBe(LocateProblemKind.TooFew);
    }

    [Fact]
    public void Occurrences_are_numbered_in_reading_order_and_ids_follow_offsets()
    {
        var text = Canonical(["Reach 916-555-0142 or x@example.com.", "Again: 916-555-0142."]);

        var result = Locate(
            text,
            Pending("916-555-0142", Categories.Phone),
            Pending("x@example.com", Categories.Email),
            Pending("916-555-0142", Categories.Phone));

        result.Labels.Select(l => (l.LabelId, l.Text, l.Occurrence)).ShouldBe(
        [
            ("doc-01", "916-555-0142", 1),
            ("doc-02", "x@example.com", 1),
            ("doc-03", "916-555-0142", 2),
        ]);
    }

    [Theory]
    [InlineData("a  b", "a b")]
    [InlineData("4521 Sycamore Lane\nRiverbend", "4521 Sycamore Lane Riverbend")]
    [InlineData("Ruiz-\nDelgado", "Ruiz-Delgado")]
    [InlineData("Ruiz- Delgado", "Ruiz- Delgado")]
    [InlineData(" trimmed ", "trimmed")]
    public void Normalize_collapses_whitespace_and_breaks_after_hyphens(string input, string expected) =>
        LabelLocator.Normalize(input).ShouldBe(expected);

    private static LocateResult Locate(CanonicalText text, params PendingLabel[] pending) => LabelLocator.Locate("doc", text, pending);

    private static PendingLabel Pending(string text, string category) => new(text, category, true, []);

    /// <summary>Builds canonical text from pages of lines; words are split on spaces and boxes are dummies.</summary>
    private static CanonicalText Canonical(params string[][] pages) =>
        CanonicalTextBuilder.Build(pages.Select((lines, p) => new SourcePage(
            p + 1,
            612,
            792,
            0,
            lines.Select(line => new SourceLine(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(word => new SourceWord(word.Select(c => new SourceLetter(c.ToString(), new BoundingBox(0, 0, 1, 1))).ToList()))
                .ToList())).ToList())));
}
