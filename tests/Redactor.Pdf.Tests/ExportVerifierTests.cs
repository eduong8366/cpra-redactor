using System.Text;
using iText.Kernel.Pdf;
using Redactor.Application.Exports;
using Redactor.Detection.Regions;
using Redactor.Detection.Text;
using Redactor.Infrastructure.Documents;
using Redactor.Infrastructure.Exports;
using Redactor.Tests.Shared;

namespace Redactor.Pdf.Tests;

/// <summary>The redactor, the sanitizer and the verifier on the edge fixtures of the test strategy.</summary>
public sealed class ExportVerifierTests
{
    private readonly PdfPigExtractor _extractor = new();
    private readonly PdfSweepRedactor _redactor = new();
    private readonly ExportVerifier _verifier = new();

    [Fact]
    public void Every_hiding_place_is_removed_and_the_kept_words_stay()
    {
        var pdf = ExportFixtures.HiddenPlaces();
        var (input, boxes) = RedactAll(pdf, ExportFixtures.Secret);

        var redacted = _redactor.Redact(pdf, boxes);
        var report = _verifier.Verify(pdf, redacted, input);

        report.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}").ShouldBeEmpty();
        Encoding.Latin1.GetString(redacted).ShouldNotContain(ExportFixtures.Secret);
        var text = _extractor.Extract(redacted).Text;
        text.ShouldNotContain(ExportFixtures.Secret);
        text.ShouldContain("Visitor:");
        text.ShouldContain("signed in at noon.");
        text.ShouldContain("Escort");
        text.ShouldContain("Layered note");

        using var document = new PdfDocument(new PdfReader(new MemoryStream(redacted)));
        document.GetCatalog().GetPdfObject().KeySet().Select(k => k.GetValue()).Order().ShouldBe(["Pages", "Type"]);
        document.GetPage(1).GetPdfObject().ContainsKey(PdfName.Annots).ShouldBeFalse();
    }

    [Fact]
    public void An_unredacted_file_fails_every_leak_check()
    {
        var pdf = ExportFixtures.HiddenPlaces();
        var (input, _) = RedactAll(pdf, ExportFixtures.Secret);

        var report = _verifier.Verify(pdf, pdf, input);

        report.Passed.ShouldBeFalse();
        var failed = report.Checks.Where(c => !c.Passed).Select(c => c.Id).ToList();
        failed.ShouldContain("text.pdfpig");
        failed.ShouldContain("text.itext");
        failed.ShouldContain("glyphs.under-boxes");
        failed.ShouldContain("raw.bytes");
        failed.ShouldContain("structure.hidden");
        failed.ShouldContain("boxes.drawn");
        report.Checks.Single(c => c.Id == "text.pdfpig").SuggestionIds.ShouldBe([1]);
    }

    [Fact]
    public void The_report_never_quotes_a_value()
    {
        var pdf = ExportFixtures.HiddenPlaces();
        var (input, _) = RedactAll(pdf, ExportFixtures.Secret);

        var report = _verifier.Verify(pdf, pdf, input);

        report.Checks.ShouldAllBe(c => !c.Detail.Contains("Pat") && !c.Detail.Contains("Jones"));
    }

    [Fact]
    public void An_incremental_update_after_export_is_caught()
    {
        var pdf = TestPdfs.OneLine("Applicant Pat Jones, permit 2027-0042");
        var (input, boxes) = RedactAll(pdf, ExportFixtures.Secret);
        var redacted = _redactor.Redact(pdf, boxes);

        using var appended = new MemoryStream();
        using (var document = new PdfDocument(new PdfReader(new MemoryStream(redacted)), new PdfWriter(appended), new StampingProperties().UseAppendMode()))
        {
            document.GetDocumentInfo().SetKeywords("edited later");
        }

        var report = _verifier.Verify(pdf, appended.ToArray(), input);

        report.Checks.Single(c => c.Id == "file.single-revision").Passed.ShouldBeFalse();
        report.Checks.Single(c => c.Id == "structure.hidden").Passed.ShouldBeFalse();
    }

    [Fact]
    public void A_value_in_a_pdfpig_standard_font_line_is_removed_and_its_neighbours_kept()
    {
        var pdf = TestPdfs.OneLine("Applicant Pat Jones, permit 2027-0042");
        var (input, boxes) = RedactAll(pdf, ExportFixtures.Secret);

        var redacted = _redactor.Redact(pdf, boxes);

        ShouldPass(_verifier.Verify(pdf, redacted, input));
        var text = _extractor.Extract(redacted).Text;
        text.ShouldNotContain("Pat");
        text.ShouldNotContain("Jones");
        text.ShouldStartWith("Applicant");
        text.ShouldEndWith(", permit 2027-0042");
    }

    [Fact]
    public void A_rejected_occurrence_of_the_same_value_may_stay()
    {
        var pdf = TestPdfs.Text(["Pat Jones called.", "Later Pat Jones wrote."]);
        var text = _extractor.Extract(pdf);
        var first = text.Text.IndexOf(ExportFixtures.Secret, StringComparison.Ordinal);
        var (input, boxes) = Redact(text, [new CharRange(first, first + ExportFixtures.Secret.Length)]);

        var redacted = _redactor.Redact(pdf, boxes);
        var report = _verifier.Verify(pdf, redacted, input);

        ShouldPass(report);
        _extractor.Extract(redacted).Text.ShouldBe("called.\nLater Pat Jones wrote.");
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Redaction_works_on_rotated_pages(int rotation)
    {
        var pdf = ExportFixtures.Rotated(rotation, "SSN 123-45-6789 on file");
        var (input, boxes) = RedactAll(pdf, "123-45-6789");

        var redacted = _redactor.Redact(pdf, boxes);

        ShouldPass(_verifier.Verify(pdf, redacted, input));
        var text = _extractor.Extract(redacted);
        text.Text.ShouldNotContain("6789");
        text.Text.ShouldContain("on file");
        text.Pages.Single().Rotation.ShouldBe(rotation);
    }

    [Fact]
    public void A_box_over_no_text_is_drawn_and_verified()
    {
        var pdf = TestPdfs.OneLine("Signature below");
        var box = new RedactionBox(1, 300, 100, 450, 160);
        var input = new VerificationInput([box], [], _extractor.Extract(pdf).Text, []);

        var redacted = _redactor.Redact(pdf, [box]);
        var report = _verifier.Verify(pdf, redacted, input);

        ShouldPass(report);
        _extractor.Extract(redacted).Text.ShouldBe("Signature below");
    }

    [Fact]
    public void A_box_outside_the_document_is_refused()
    {
        var pdf = TestPdfs.OneLine("One page");

        Should.Throw<PdfRedactionException>(() => _redactor.Redact(pdf, [new RedactionBox(2, 10, 10, 50, 50)]))
            .Message.ShouldContain("page 2");
    }

    [WindowsFact]
    public void Pixels_under_a_box_are_cleared_from_an_image_on_windows()
    {
        var pdf = ExportFixtures.TextAndImage("Photo of the site");
        var box = new RedactionBox(1, 100, 550, 200, 650);
        var input = new VerificationInput([box], [], _extractor.Extract(pdf).Text, []);

        var redacted = _redactor.Redact(pdf, [box]);

        ShouldPass(_verifier.Verify(pdf, redacted, input));
        ImageBytes(redacted).ShouldNotBe(ImageBytes(pdf));
    }

    [NonWindowsFact]
    public void A_box_over_an_image_fails_the_export_where_images_cannot_be_edited()
    {
        var pdf = ExportFixtures.TextAndImage("Photo of the site");

        Should.Throw<PdfRedactionException>(() => _redactor.Redact(pdf, [new RedactionBox(1, 100, 550, 200, 650)]))
            .Message.ShouldContain("image");
    }

    private static void ShouldPass(VerificationReport report) =>
        report.Checks.Where(c => !c.Passed).Select(c => $"{c.Id}: {c.Detail}").ShouldBeEmpty();

    private static byte[] ImageBytes(byte[] pdf)
    {
        using var document = new PdfDocument(new PdfReader(new MemoryStream(pdf)));
        for (var i = 1; i < document.GetNumberOfPdfObjects(); i++)
        {
            if (document.GetPdfObject(i) is PdfStream stream && PdfName.Image.Equals(stream.GetAsName(PdfName.Subtype)))
            {
                return stream.GetBytes(true);
            }
        }

        return [];
    }

    private (VerificationInput Input, IReadOnlyList<RedactionBox> Boxes) RedactAll(byte[] pdf, string value)
    {
        var text = _extractor.Extract(pdf);
        var ranges = new List<CharRange>();
        for (var i = text.Text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.Text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
        {
            ranges.Add(new CharRange(i, i + value.Length));
        }

        ranges.ShouldNotBeEmpty();
        return Redact(text, ranges);
    }

    private static (VerificationInput Input, IReadOnlyList<RedactionBox> Boxes) Redact(CanonicalText text, IReadOnlyList<CharRange> ranges)
    {
        var boxes = RegionBuilder.Build(text, ranges).Select(r => new RedactionBox(r.PageNumber, r.Box.X0, r.Box.Y0, r.Box.X1, r.Box.Y1)).ToList();
        var values = ranges.Select(r => new RedactedValue(1, text.Slice(r.Start, r.End))).ToList();
        return (new VerificationInput(boxes, values, text.Text, ranges.Select(r => (r.Start, r.End)).ToList()), boxes);
    }
}
