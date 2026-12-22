using Redactor.Detection.Text;
using Redactor.Infrastructure.Documents;
using Redactor.Tests.Shared;

namespace Redactor.Pdf.Tests;

public sealed class PdfPigExtractorTests
{
    private readonly PdfPigExtractor _extractor = new();

    [Fact]
    public void Extracts_lines_and_pages_into_canonical_text()
    {
        var pdf = TestPdfs.Text(
            ["Dear Ms. Example,", "Your permit 2027-0042 is approved."],
            ["Second page line"]);

        var text = _extractor.Extract(pdf);

        text.Text.ShouldBe("Dear Ms. Example,\nYour permit 2027-0042 is approved.\fSecond page line");
        text.Pages.Count.ShouldBe(2);
    }

    [Fact]
    public void Word_boxes_are_in_pdf_points_where_the_text_was_drawn()
    {
        var text = _extractor.Extract(TestPdfs.OneLine("Hello world"));

        var hello = text.Words[0];
        text.Slice(hello.CharStart, hello.CharEnd).ShouldBe("Hello");
        hello.Box.X0.ShouldBe(72, tolerance: 1);
        hello.Box.Y0.ShouldBeInRange(715, 721);
        hello.Box.Y1.ShouldBeInRange(722, 732);

        var world = text.Words[1];
        world.Box.X0.ShouldBeGreaterThan(hello.Box.X1);
    }

    [Fact]
    public void Letter_boxes_increase_left_to_right_within_a_word()
    {
        var text = _extractor.Extract(TestPdfs.OneLine("SSN:123-45-6789"));

        text.Letters.Count.ShouldBe("SSN:123-45-6789".Length);
        text.Letters.Select(l => l.Box.X0).ShouldBeInOrder(SortDirection.Ascending);
        text.Letters.ShouldAllBe(l => l.Box.Width > 0 && l.Box.Height > 0);
    }

    [Fact]
    public void Every_word_and_letter_slice_matches_its_position_in_the_text()
    {
        var text = _extractor.Extract(TestPdfs.Text(["alpha beta", "gamma"], ["delta epsilon"]));

        text.Words.Select(w => text.Slice(w.CharStart, w.CharEnd)).ShouldBe(["alpha", "beta", "gamma", "delta", "epsilon"]);
        string.Concat(text.Letters.Select(l => text.Slice(l.CharStart, l.CharEnd))).ShouldBe("alphabetagammadeltaepsilon");
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Boxes_on_a_rotated_page_are_in_user_space_before_rotation(int rotation)
    {
        var text = _extractor.Extract(ExportFixtures.Rotated(rotation, "Rotated"));

        // The fixture draws at (72, 700) in user space; PdfPig reports the turned page, which is turned back.
        var first = text.Letters[0].Box;
        first.X0.ShouldBe(72, tolerance: 1.5);
        first.Y0.ShouldBeInRange(695, 702);
        text.Letters.Select(l => l.Box.X0).ShouldBeInOrder(SortDirection.Ascending);
        text.Pages[0].ShouldBe(new TextPage(1, 612, 792, rotation, 0, 7));
    }

    [Fact]
    public void Page_geometry_is_recorded()
    {
        var text = _extractor.Extract(TestPdfs.OneLine("x"));

        text.Pages[0].ShouldBe(new TextPage(1, TestPdfs.PageWidth, TestPdfs.PageHeight, 0, 0, 1));
    }

    [Fact]
    public void A_blank_page_yields_an_empty_page_range()
    {
        var text = _extractor.Extract(TestPdfs.WithBlankPage());

        text.Text.ShouldBe("Before the blank page\f");
        text.Pages[1].CharStart.ShouldBe(text.Pages[1].CharEnd);
    }

    [Fact]
    public void Inspect_reports_page_count_and_text_pages()
    {
        var inspection = _extractor.Inspect(TestPdfs.Pages(3));

        inspection.Readable.ShouldBeTrue();
        inspection.Encrypted.ShouldBeFalse();
        inspection.PageCount.ShouldBe(3);
        inspection.PagesWithText.ShouldBe(3);
        inspection.ImageOnlyPages.ShouldBeEmpty();
    }

    [Fact]
    public void Inspect_flags_a_scanned_document()
    {
        var inspection = _extractor.Inspect(TestPdfs.Scanned(2));

        inspection.PagesWithText.ShouldBe(0);
        inspection.ImageOnlyPages.ShouldBe([1, 2]);
    }

    [Fact]
    public void Inspect_flags_scanned_pages_inside_a_text_document()
    {
        var inspection = _extractor.Inspect(TestPdfs.WithScannedPages(4, 2, 4));

        inspection.PagesWithText.ShouldBe(2);
        inspection.ImageOnlyPages.ShouldBe([2, 4]);
    }

    [Fact]
    public void Inspect_does_not_flag_a_blank_page()
    {
        var inspection = _extractor.Inspect(TestPdfs.WithBlankPage());

        inspection.PagesWithText.ShouldBe(1);
        inspection.ImageOnlyPages.ShouldBeEmpty();
    }

    [Fact]
    public void Inspect_flags_an_encrypted_document()
    {
        var inspection = _extractor.Inspect(TestPdfs.Encrypted());

        inspection.Encrypted.ShouldBeTrue();
    }

    [Theory]
    [InlineData("%PDF-1.7\nnot really a pdf")]
    [InlineData("hello")]
    [InlineData("")]
    public void Inspect_reports_garbage_as_unreadable_instead_of_throwing(string content)
    {
        var inspection = _extractor.Inspect(System.Text.Encoding.ASCII.GetBytes(content));

        inspection.Readable.ShouldBeFalse();
    }

    [Fact]
    public void Extract_throws_a_typed_exception_for_garbage()
    {
        Should.Throw<Redactor.Application.Documents.PdfUnreadableException>(
            () => _extractor.Extract(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\ngarbage")));
    }
}
