using Redactor.Detection.Text;

namespace Redactor.Detection.Tests;

public sealed class CanonicalTextBuilderTests
{
    private const double LetterWidth = 6;

    /// <summary>A word whose letters are laid out left to right from <paramref name="x"/> on baseline <paramref name="y"/>.</summary>
    private static SourceWord Word(string text, double x = 0, double y = 700) =>
        new(text.Select((c, i) => new SourceLetter(c.ToString(), new BoundingBox(x + (i * LetterWidth), y, x + ((i + 1) * LetterWidth), y + 10))).ToList());

    private static SourceLine Line(params string[] words) =>
        new(words.Select((w, i) => Word(w, x: i * 100)).ToList());

    private static SourcePage Page(int number, params SourceLine[] lines) =>
        new(number, 612, 792, 0, lines);

    [Fact]
    public void Words_are_separated_by_spaces_lines_by_newlines_and_pages_by_form_feeds()
    {
        var text = CanonicalTextBuilder.Build(
        [
            Page(1, Line("Dear", "Ms.", "Ruiz,"), Line("Thank", "you.")),
            Page(2, Line("Page", "two")),
        ]);

        text.Text.ShouldBe("Dear Ms. Ruiz,\nThank you.\fPage two");
    }

    [Fact]
    public void Word_offsets_slice_back_to_the_word_text()
    {
        var text = CanonicalTextBuilder.Build([Page(1, Line("Call", "555-0100"), Line("today"))]);

        text.Words.Select(w => text.Slice(w.CharStart, w.CharEnd)).ShouldBe(["Call", "555-0100", "today"]);
        text.Words.Select(w => w.LineIndex).ShouldBe([0, 0, 1]);
    }

    [Fact]
    public void Every_letter_maps_to_one_character_and_keeps_its_box()
    {
        var text = CanonicalTextBuilder.Build([Page(1, Line("SSN:123"))]);

        text.Letters.Count.ShouldBe(7);
        text.Letters.Select(l => text.Slice(l.CharStart, l.CharEnd)).ShouldBe(["S", "S", "N", ":", "1", "2", "3"]);
        text.Letters[4].Box.ShouldBe(new BoundingBox(24, 700, 30, 710));
    }

    [Fact]
    public void A_word_box_is_the_union_of_its_letter_boxes()
    {
        var text = CanonicalTextBuilder.Build([Page(1, Line("abc"))]);

        text.Words.Single().Box.ShouldBe(new BoundingBox(0, 700, 18, 710));
    }

    [Fact]
    public void A_ligature_is_one_letter_spanning_two_characters()
    {
        var word = new SourceWord(
        [
            new SourceLetter("ﬁ", new BoundingBox(0, 0, 8, 10)),
            new SourceLetter("le", new BoundingBox(8, 0, 20, 10)),
        ]);

        var text = CanonicalTextBuilder.Build([new SourcePage(1, 612, 792, 0, [new SourceLine([word])])]);

        text.Text.ShouldBe("ﬁle");
        text.Letters.Select(l => (l.CharStart, l.CharEnd)).ShouldBe([(0, 1), (1, 3)]);
    }

    [Fact]
    public void Pages_record_their_text_range_and_geometry()
    {
        var text = CanonicalTextBuilder.Build(
        [
            new SourcePage(1, 612, 792, 90, [Line("one")]),
            Page(2, Line("two", "words")),
        ]);

        text.Pages[0].ShouldBe(new TextPage(1, 612, 792, 90, 0, 3));
        text.Pages[1].ShouldBe(new TextPage(2, 612, 792, 0, 4, 13));
        text.Slice(text.Pages[1].CharStart, text.Pages[1].CharEnd).ShouldBe("two words");
    }

    [Fact]
    public void A_blank_page_has_an_empty_range_and_keeps_its_separators()
    {
        var text = CanonicalTextBuilder.Build([Page(1, Line("a")), Page(2), Page(3, Line("c"))]);

        text.Text.ShouldBe("a\f\fc");
        text.Pages[1].CharStart.ShouldBe(text.Pages[1].CharEnd);
        text.Words.Select(w => w.PageNumber).ShouldBe([1, 3]);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\n")]
    [InlineData("\f")]
    [InlineData("\t")]
    [InlineData("\u00A0")]
    [InlineData("\u0000")]
    public void Whitespace_and_control_letters_are_dropped_so_separators_stay_unambiguous(string junk)
    {
        var word = new SourceWord(
        [
            new SourceLetter("a", new BoundingBox(0, 0, 5, 10)),
            new SourceLetter(junk, new BoundingBox(5, 0, 8, 10)),
            new SourceLetter("b", new BoundingBox(8, 0, 13, 10)),
        ]);

        var text = CanonicalTextBuilder.Build([new SourcePage(1, 612, 792, 0, [new SourceLine([word])])]);

        text.Text.ShouldBe("ab");
        text.Letters.Count.ShouldBe(2);
    }

    [Fact]
    public void Words_and_lines_left_empty_after_cleaning_are_skipped()
    {
        var blank = new SourceWord([new SourceLetter(" ", new BoundingBox(0, 0, 3, 10))]);
        var page = new SourcePage(1, 612, 792, 0,
        [
            Line("first"),
            new SourceLine([blank]),
            new SourceLine([blank, Word("second"), blank]),
        ]);

        var text = CanonicalTextBuilder.Build([page]);

        text.Text.ShouldBe("first\nsecond");
        text.Words.Select(w => w.LineIndex).ShouldBe([0, 1]);
    }

    [Fact]
    public void Separators_never_appear_inside_words()
    {
        var text = CanonicalTextBuilder.Build([Page(1, Line("a", "b"), Line("c")), Page(2, Line("d"))]);

        foreach (var word in text.Words)
        {
            text.Slice(word.CharStart, word.CharEnd).ShouldNotContain(' ');
        }

        var separators = Enumerable.Range(0, text.Text.Length)
            .Where(i => !text.Words.Any(w => i >= w.CharStart && i < w.CharEnd))
            .Select(i => text.Text[i]);
        separators.ShouldBe([' ', '\n', '\f']);
    }

    [Fact]
    public void Pages_must_be_numbered_from_one_without_gaps()
    {
        Should.Throw<ArgumentException>(() => CanonicalTextBuilder.Build([Page(1), Page(3)]));
    }

    [Fact]
    public void No_pages_gives_empty_text()
    {
        var text = CanonicalTextBuilder.Build([]);

        text.Text.ShouldBeEmpty();
        text.Pages.ShouldBeEmpty();
    }
}
