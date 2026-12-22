using Redactor.Detection.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// PdfPig reports a rotated page's letters where they appear on screen, with the page turned. The rest of
/// the application (pdf.js on the review screen, iText for redaction) works in PDF user space before
/// rotation, as ADR 0006 records, so boxes are turned back.
/// </summary>
internal static class PdfPigGeometry
{
    /// <summary>The page's width and height before rotation.</summary>
    public static (double Width, double Height) UnrotatedSize(Page page) =>
        page.Rotation.Value is 90 or 270 ? (page.Height, page.Width) : (page.Width, page.Height);

    /// <summary>The axis-aligned bounds, in user space before rotation, of a box PdfPig gave for the page.</summary>
    public static BoundingBox ToUserSpace(PdfRectangle r, Page page)
    {
        double[] xs = [r.BottomLeft.X, r.BottomRight.X, r.TopLeft.X, r.TopRight.X];
        double[] ys = [r.BottomLeft.Y, r.BottomRight.Y, r.TopLeft.Y, r.TopRight.Y];
        var (x0, y0, x1, y1) = (xs.Min(), ys.Min(), xs.Max(), ys.Max());
        var (width, height) = UnrotatedSize(page);
        return page.Rotation.Value switch
        {
            90 => new BoundingBox(width - y1, x0, width - y0, x1),
            180 => new BoundingBox(width - x1, height - y1, width - x0, height - y0),
            270 => new BoundingBox(y0, height - x1, y1, height - x0),
            _ => new BoundingBox(x0, y0, x1, y1),
        };
    }
}
