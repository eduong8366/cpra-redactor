using Redactor.Detection.Regions;
using Redactor.Detection.Rules;
using Redactor.Detection.Text;
using static Redactor.Detection.Tests.Doc;

namespace Redactor.Detection.Tests;

public sealed class SpanToolsTests
{
    private static readonly string[][] TwoPagesWithFurniture =
    [
        ["City of Testville", "Code Enforcement", "Owner lives at 7897 Willowbrook", "Drive", "Page 1 of 2"],
        ["City of Testville", "Code Enforcement", "Riverbend, CA 95898 since 2019.", "Page 2 of 2"],
    ];

    private static DetectedSpan Span(string category, double confidence, string id, params (int Start, int End)[] ranges) =>
        new(category, ranges.Select(r => new CharRange(r.Start, r.End)).ToList(), confidence, id, "test");

    [Fact]
    public void Running_headers_and_footers_are_found_on_multi_page_documents_only()
    {
        var text = Pages(TwoPagesWithFurniture);
        var furniture = PageFurniture.Find(new TextLayout(text)).Select(r => text.Slice(r.Start, r.End));

        furniture.ShouldBe(["City of Testville", "Code Enforcement", "Page 1 of 2", "City of Testville", "Code Enforcement", "Page 2 of 2"]);
        PageFurniture.Find(new TextLayout(Lines("City of Testville", "Page 1 of 1"))).ShouldBeEmpty();
    }

    [Fact]
    public void The_body_view_maps_back_to_separate_segments_around_furniture()
    {
        var text = Pages(TwoPagesWithFurniture);
        var view = PageFurniture.BodyView(new TextLayout(text));

        view.Text.ShouldBe("Owner lives at 7897 Willowbrook\nDrive\nRiverbend, CA 95898 since 2019.");
        var start = view.Text.IndexOf("7897", StringComparison.Ordinal);
        var end = view.Text.IndexOf(" since", StringComparison.Ordinal);
        Slice(text, view.ToSegments(start, end)).ShouldBe("7897 Willowbrook\nDrive|Riverbend, CA 95898");
    }

    [Fact]
    public void Same_category_overlaps_merge_and_a_contained_weaker_detection_of_another_category_is_dropped()
    {
        var merged = SpanMerger.Merge(
        [
            Span(Categories.FinancialAccount, 0.85, "rule:account", (10, 19)),
            Span(Categories.FinancialAccount, 0.9, "rule:routing", (10, 19)),
            Span(Categories.Phone, 0.8, "rule:phone", (12, 18)),
            Span(Categories.Email, 0.9, "rule:email", (30, 40)),
            Span(Categories.Email, 0.9, "rule:email", (38, 45)),
        ]);

        merged.Count.ShouldBe(2);
        merged[0].ShouldBe(Span(Categories.FinancialAccount, 0.9, "rule:account+rule:routing", (10, 19)) with { Reason = "test" }, new SpanComparer());
        merged[1].Segments.ShouldBe([new CharRange(30, 45)]);
    }

    [Fact]
    public void Regions_cover_only_the_value_letters_one_rectangle_per_line()
    {
        var text = Lines("SSN:123-45-6789 on file", "(279)", "555-0186");
        var ssnStart = text.Text.IndexOf('1', StringComparison.Ordinal);

        var ssn = RegionBuilder.Build(text, [new CharRange(ssnStart, ssnStart + 11)]).ShouldHaveSingleItem();
        ssn.Box.X0.ShouldBe(Margin + (4 * CharWidth));
        ssn.Box.X1.ShouldBe(Margin + (15 * CharWidth));

        var phoneStart = text.Text.IndexOf('(', StringComparison.Ordinal);
        var phone = RegionBuilder.Build(text, [new CharRange(phoneStart, text.Text.Length)]);
        phone.Count.ShouldBe(2);
        phone[0].Box.Y0.ShouldBe(Top - LineHeight);
        phone[1].Box.Y0.ShouldBe(Top - (2 * LineHeight));
    }

    [Fact]
    public void Regions_follow_a_value_across_pages()
    {
        var text = Pages(TwoPagesWithFurniture);
        var view = PageFurniture.BodyView(new TextLayout(text));
        var start = view.Text.IndexOf("7897", StringComparison.Ordinal);
        var end = view.Text.IndexOf(" since", StringComparison.Ordinal);

        RegionBuilder.Build(text, view.ToSegments(start, end)).Select(r => r.PageNumber).ShouldBe([1, 1, 2]);
    }

    [Fact]
    public void Locator_finds_an_exact_value_and_uses_context_to_pick_a_repeat()
    {
        var text = Lines("Price said no. Later, the owner Price agreed.");
        var layout = new TextLayout(text);

        var first = SpanLocator.Locate(layout, "Price");
        first.Method.ShouldBe(LocateMethod.Exact);
        first.Candidates.ShouldBe(2);
        first.Segments.ShouldBe([new CharRange(0, 5)]);

        var second = SpanLocator.Locate(layout, "Price", contextBefore: "the owner");
        second.Segments.ShouldBe([new CharRange(32, 37)]);
    }

    [Fact]
    public void Locator_normalizes_whitespace_quotes_dashes_and_line_end_hyphens()
    {
        var text = Lines("Met with Hana Kowalski-", "Nakamura at O\u2019Brien\u2019s \u2013 unit 4.");
        var layout = new TextLayout(text);

        Slice(text, SpanLocator.Locate(layout, "Hana Kowalski-Nakamura").Segments).ShouldBe("Hana Kowalski-\nNakamura");
        Slice(text, SpanLocator.Locate(layout, "O'Brien's - unit 4").Segments).ShouldBe("O\u2019Brien\u2019s \u2013 unit 4");
        SpanLocator.Locate(layout, "hana kowalski-nakamura").Method.ShouldBe(LocateMethod.IgnoreCase);
    }

    [Fact]
    public void Locator_does_not_match_inside_a_word()
    {
        SpanLocator.Locate(new TextLayout(Lines("Leeds and Wong-Lee")), "Lee").Segments.ShouldBe([new CharRange(15, 18)]);
    }

    [Fact]
    public void Locator_falls_back_to_a_bounded_fuzzy_match()
    {
        var text = Lines("annemarie.jefferson@exam", "ple.net");
        var found = SpanLocator.Locate(new TextLayout(text), "annemarie.jefferson@example.net");

        found.Method.ShouldBe(LocateMethod.Fuzzy);
        found.EditDistance.ShouldBe(1);
        Slice(text, found.Segments).ShouldBe("annemarie.jefferson@exam\nple.net");
        SpanLocator.Locate(new TextLayout(text), "someone.else@example.org").Found.ShouldBeFalse();
    }

    [Fact]
    public void Locator_finds_a_value_across_a_page_break_and_respects_the_search_range()
    {
        var text = Pages(TwoPagesWithFurniture);
        var layout = new TextLayout(text);

        Slice(text, SpanLocator.Locate(layout, "7897 Willowbrook Drive Riverbend, CA 95898").Segments)
            .ShouldBe("7897 Willowbrook\nDrive|Riverbend, CA 95898");

        var page2 = text.Pages[1];
        SpanLocator.Locate(layout, "Willowbrook", within: new CharRange(page2.CharStart, page2.CharEnd)).Found.ShouldBeFalse();
    }

    private sealed class SpanComparer : IEqualityComparer<DetectedSpan>
    {
        public bool Equals(DetectedSpan? x, DetectedSpan? y) =>
            x is not null && y is not null && x.Category == y.Category && x.Confidence == y.Confidence
            && x.DetectorId == y.DetectorId && x.Segments.SequenceEqual(y.Segments);

        public int GetHashCode(DetectedSpan obj) => obj.Category.GetHashCode(StringComparison.Ordinal);
    }
}
