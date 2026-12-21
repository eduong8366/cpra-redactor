using Redactor.Application.Documents;
using Redactor.Detection.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using UglyToad.PdfPig.DocumentLayoutAnalysis.ReadingOrderDetector;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// PdfPig-based reading. Reading order: nearest-neighbour words, Docstrum blocks and lines, then the
/// unsupervised reading-order detector over the blocks. The synthetic dataset (S5) checks the result.
/// </summary>
public sealed class PdfPigExtractor : IPdfExtractor
{
    // Lenient parsing would quietly accept damaged files whose text we might then misread.
    private static readonly ParsingOptions Options = new() { UseLenientParsing = false, ClipPaths = false };

    public PdfInspection Inspect(ReadOnlyMemory<byte> pdf)
    {
        try
        {
            using var document = PdfDocument.Open(pdf.ToArray(), Options);
            if (document.IsEncrypted)
            {
                return PdfInspection.EncryptedFile;
            }

            var pagesWithText = 0;
            var imageOnly = new List<int>();
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                var page = document.GetPage(number);
                if (page.Letters.Any(l => !string.IsNullOrWhiteSpace(l.Value)))
                {
                    pagesWithText++;
                }
                else if (page.GetImages().Any())
                {
                    imageOnly.Add(number);
                }
            }

            return new PdfInspection(true, false, document.NumberOfPages, pagesWithText, imageOnly);
        }
        catch (PdfDocumentEncryptedException)
        {
            return PdfInspection.EncryptedFile;
        }
#pragma warning disable CA1031 // Any parser failure means the file is unreadable; the caller reports that to the user.
        catch (Exception)
#pragma warning restore CA1031
        {
            return PdfInspection.Unreadable;
        }
    }

    public CanonicalText Extract(ReadOnlyMemory<byte> pdf)
    {
        PdfDocument document;
        try
        {
            document = PdfDocument.Open(pdf.ToArray(), Options);
        }
        catch (Exception ex) when (ex is PdfDocumentFormatException or PdfDocumentEncryptedException or InvalidOperationException or ArgumentException)
        {
            throw new PdfUnreadableException($"The PDF could not be parsed ({ex.GetType().Name}).", ex);
        }

        using (document)
        {
            var pages = new List<SourcePage>(document.NumberOfPages);
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                pages.Add(ReadPage(document.GetPage(number)));
            }

            return CanonicalTextBuilder.Build(pages);
        }
    }

    private static SourcePage ReadPage(Page page)
    {
        var lines = new List<SourceLine>();
        var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters).ToList();
        if (words.Count > 0)
        {
            var blocks = DocstrumBoundingBoxes.Instance.GetBlocks(words);
            var ordered = UnsupervisedReadingOrderDetector.Instance.Get(blocks);
            foreach (var block in ordered)
            {
                foreach (var line in block.TextLines)
                {
                    lines.Add(new SourceLine(line.Words.Select(ToSourceWord).ToList()));
                }
            }
        }

        return new SourcePage(page.Number, page.Width, page.Height, page.Rotation.Value, lines);
    }

    private static SourceWord ToSourceWord(Word word) =>
        new(word.Letters.Select(l => new SourceLetter(l.Value, ToBox(l.BoundingBox))).ToList());

    /// <summary>The axis-aligned bounds of a possibly rotated rectangle.</summary>
    private static BoundingBox ToBox(PdfRectangle r)
    {
        double[] xs = [r.BottomLeft.X, r.BottomRight.X, r.TopLeft.X, r.TopRight.X];
        double[] ys = [r.BottomLeft.Y, r.BottomRight.Y, r.TopLeft.Y, r.TopRight.Y];
        return new BoundingBox(xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }
}
