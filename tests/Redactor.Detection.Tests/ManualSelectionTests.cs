using Redactor.Detection.Text;
using Shouldly;

namespace Redactor.Detection.Tests;

public sealed class ManualSelectionTests
{
    [Fact]
    public void A_selection_is_trimmed_of_surrounding_whitespace()
    {
        var text = Doc.Lines("Name: Jordan Avery", "Phone: none");
        var start = text.Text.IndexOf(" Jordan", StringComparison.Ordinal);
        var end = text.Text.IndexOf("Phone", StringComparison.Ordinal);

        var ranges = ManualSelection.FromRange(text, start, end);

        Doc.Slice(text, ranges).ShouldBe("Jordan Avery");
    }

    [Fact]
    public void A_selection_across_lines_stays_one_range()
    {
        var text = Doc.Lines("Lives at 12 Elm", "Street, Riverton");
        var start = text.Text.IndexOf("12", StringComparison.Ordinal);
        var end = text.Text.IndexOf(", Riverton", StringComparison.Ordinal);

        var ranges = ManualSelection.FromRange(text, start, end);

        ranges.Count.ShouldBe(1);
        Doc.Slice(text, ranges).ShouldBe("12 Elm\nStreet");
    }

    [Fact]
    public void A_selection_across_a_page_break_is_split_at_the_break()
    {
        var text = Doc.Pages(["Account ends 4471"], ["8890 is closed"]);
        var start = text.Text.IndexOf("4471", StringComparison.Ordinal);
        var end = text.Text.IndexOf(" is closed", StringComparison.Ordinal);

        var ranges = ManualSelection.FromRange(text, start, end);

        Doc.Slice(text, ranges).ShouldBe("4471|8890");
        ranges.ShouldAllBe(r => !text.Slice(r.Start, r.End).Contains(CanonicalText.PageSeparator, StringComparison.Ordinal));
    }

    [Fact]
    public void A_selection_of_whitespace_only_is_empty()
    {
        var text = Doc.Lines("one two");
        var space = text.Text.IndexOf(' ', StringComparison.Ordinal);

        ManualSelection.FromRange(text, space, space + 1).ShouldBeEmpty();
    }

    [Fact]
    public void A_selection_outside_the_text_is_refused()
    {
        var text = Doc.Lines("short");

        Should.Throw<ArgumentOutOfRangeException>(() => ManualSelection.FromRange(text, 0, 99));
        Should.Throw<ArgumentOutOfRangeException>(() => ManualSelection.FromRange(text, 3, 2));
    }

    [Fact]
    public void A_box_covers_the_letters_whose_centres_are_inside_it()
    {
        // "Name: Jordan" starts at x = 72; letters are 6 pt wide, so "Jordan" spans x 108–144.
        var text = Doc.Lines("Name: Jordan", "Next line");
        var box = new BoundingBox(107, Doc.Top - 1, 145, Doc.Top + 11);

        var ranges = ManualSelection.FromArea(text, 1, box);

        Doc.Slice(text, ranges).ShouldBe("Jordan");
    }

    [Fact]
    public void A_box_over_a_column_gives_one_range_per_line()
    {
        // Values at x 120 on both lines, labels to their left: the letters inside are not contiguous.
        var text = Doc.Lines("Cell: 555 xx", "Home: 777 yy");
        var box = new BoundingBox(107, Doc.Top - Doc.LineHeight - 1, 127, Doc.Top + 11);

        var ranges = ManualSelection.FromArea(text, 1, box);

        Doc.Slice(text, ranges).ShouldBe("555|777");
    }

    [Fact]
    public void A_box_only_looks_at_its_own_page()
    {
        var text = Doc.Pages(["Jordan"], ["Jordan"]);
        var box = new BoundingBox(0, 0, 612, 792);

        var ranges = ManualSelection.FromArea(text, 2, box);

        ranges.ShouldHaveSingleItem().Start.ShouldBeGreaterThan(text.Pages[0].CharEnd);
    }

    [Fact]
    public void A_box_over_no_text_is_empty()
    {
        var text = Doc.Lines("Signature:");

        ManualSelection.FromArea(text, 1, new BoundingBox(300, 100, 400, 150)).ShouldBeEmpty();
    }
}
