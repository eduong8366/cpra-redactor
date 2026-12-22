using System.Text;
using iText.Kernel.Colors;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.PdfCleanup;
using Redactor.Application.Exports;

namespace Redactor.Infrastructure.Exports;

/// <summary>
/// Redacts with iText pdfSweep (AGPL, ADR 0002), then rebuilds the file with <see cref="PdfSanitizer"/>.
/// pdfSweep removes every glyph whose box touches a region, cuts vector paths at the region and clears image
/// pixels under it, then draws the black box. Image clearing uses System.Drawing, which .NET supports on
/// Windows only: elsewhere a box over an image fails the export instead of leaving the pixels.
/// </summary>
public sealed class PdfSweepRedactor : IPdfRedactor
{
    static PdfSweepRedactor() => Encoding.RegisterProvider(StandardEncodingProvider.Instance);

    public string Engine { get; } = $"iText pdfSweep {typeof(PdfCleaner).Assembly.GetName().Version?.ToString(3)} on iText Core {typeof(PdfDocument).Assembly.GetName().Version?.ToString(3)}";

    public byte[] Redact(byte[] pdf, IReadOnlyList<RedactionBox> boxes)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(boxes);

        byte[] swept;
        try
        {
            using var output = new MemoryStream();
            using (var document = new PdfDocument(new PdfReader(new MemoryStream(pdf)), new PdfWriter(output)))
            {
                var pageCount = document.GetNumberOfPages();
                var locations = new List<PdfCleanUpLocation>();
                foreach (var box in boxes)
                {
                    if (box.PageNumber < 1 || box.PageNumber > pageCount)
                    {
                        throw new PdfRedactionException($"A redaction is on page {box.PageNumber}, but the file has {pageCount} pages.");
                    }

                    if (box.Width > 0 && box.Height > 0)
                    {
                        locations.Add(new PdfCleanUpLocation(box.PageNumber, Snap(box), ColorConstants.BLACK));
                    }
                }

                if (locations.Count > 0)
                {
                    TextPositionNormalizer.NormalizeDocument(document);
                    PdfCleaner.CleanUp(document, locations, new CleanUpProperties());
                }
            }

            swept = output.ToArray();
        }
        catch (PdfRedactionException)
        {
            throw;
        }
        catch (Exception ex) when (IsImageSupportMissing(ex))
        {
            throw new PdfRedactionException(
                "A redaction box covers an image, and this server cannot edit images (image redaction needs a Windows host). Nothing was exported.",
                ex);
        }
        catch (iText.Kernel.Exceptions.PdfException ex)
        {
            throw new PdfRedactionException("The redaction engine could not process this file. Nothing was exported.", ex);
        }

        try
        {
            return PdfSanitizer.Sanitize(swept);
        }
        catch (iText.Kernel.Exceptions.PdfException ex)
        {
            throw new PdfRedactionException("The redacted file could not be rebuilt without its metadata. Nothing was exported.", ex);
        }
    }

    /// <summary>
    /// pdfSweep clips on a half-point grid and rounds regions down to it. Rounding each edge to the nearest
    /// grid line first keeps the drawn box within a quarter point of the region, and does not reach the next
    /// character, which starts where the last redacted character's advance ends (a region ends at its outline).
    /// </summary>
    internal static Rectangle Snap(RedactionBox box)
    {
        var x0 = Math.Round(box.X0 * 2, MidpointRounding.AwayFromZero) / 2;
        var y0 = Math.Round(box.Y0 * 2, MidpointRounding.AwayFromZero) / 2;
        var x1 = Math.Round(box.X1 * 2, MidpointRounding.AwayFromZero) / 2;
        var y1 = Math.Round(box.Y1 * 2, MidpointRounding.AwayFromZero) / 2;
        return new Rectangle((float)x0, (float)y0, (float)(x1 - x0), (float)(y1 - y0));
    }

    private static bool IsImageSupportMissing(Exception ex)
    {
        for (var e = (Exception?)ex; e is not null; e = e.InnerException)
        {
            if (e is PlatformNotSupportedException or TypeInitializationException
                || (e is FileNotFoundException f && f.FileName?.Contains("System.Drawing", StringComparison.Ordinal) == true))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// iText asks .NET for an encoding named <c>StandardEncoding</c> when a font uses the PDF standard encoding
/// (as many generators' Helvetica does). For the printable ASCII letters it matches Latin-1, which is close
/// enough for glyph widths; the text itself is located from the content stream's codes either way.
/// </summary>
internal sealed class StandardEncodingProvider : EncodingProvider
{
    public static readonly StandardEncodingProvider Instance = new();

    public override Encoding? GetEncoding(int codepage) => null;

    public override Encoding? GetEncoding(string name) =>
        string.Equals(name, "StandardEncoding", StringComparison.OrdinalIgnoreCase) ? Encoding.Latin1 : null;
}
