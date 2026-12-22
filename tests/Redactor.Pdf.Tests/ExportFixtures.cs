using System.Text;
using iText.Forms;
using iText.Forms.Fields;
using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Action;
using iText.Kernel.Pdf.Annot;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Filespec;
using iText.Kernel.Pdf.Layer;

namespace Redactor.Pdf.Tests;

/// <summary>
/// PDFs built with iText for the export tests: the hiding places a redaction must not miss. All text is
/// made up; <see cref="Secret"/> is the value every fixture redacts.
/// </summary>
internal static class ExportFixtures
{
    public const string Secret = "Pat Jones";

    /// <summary>
    /// One page: the secret drawn in one TJ array with kept words on either side, a word in marked content
    /// whose ActualText is the secret, and a word on an optional-content layer named after it. Around the
    /// page, the secret is also in the Info dictionary and XMP, a text annotation, a form field, an outline,
    /// an embedded file, a JavaScript open action, a page-piece dictionary and the structure tree's Alt text.
    /// </summary>
    public static byte[] HiddenPlaces()
    {
        using var output = new MemoryStream();
        using (var document = new PdfDocument(new PdfWriter(output, new WriterProperties().AddXmpMetadata())))
        {
            document.GetDocumentInfo().SetTitle(Secret).SetAuthor(Secret).SetSubject("Notes about " + Secret);
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var page = document.AddNewPage(PageSize.LETTER);
            var canvas = new PdfCanvas(page);

            var line = new PdfArray();
            line.Add(new PdfString(font.ConvertToBytes("Visitor: ")));
            line.Add(new PdfString(font.ConvertToBytes(Secret)));
            line.Add(new PdfNumber(-250));
            line.Add(new PdfString(font.ConvertToBytes("signed in at noon.")));
            canvas.BeginText().SetFontAndSize(font, 12).MoveText(72, 700).ShowText(line).EndText();

            var actualText = new PdfDictionary();
            actualText.Put(PdfName.ActualText, new PdfString(Secret));
            canvas.BeginMarkedContent(PdfName.Span, actualText)
                .BeginText().SetFontAndSize(font, 12).MoveText(72, 660).ShowText("Escort").EndText()
                .EndMarkedContent();

            var layer = new PdfLayer(Secret, document);
            canvas.BeginLayer(layer).BeginText().SetFontAndSize(font, 12).MoveText(72, 620).ShowText("Layered note").EndText().EndLayer();

            page.AddAnnotation(new PdfTextAnnotation(new Rectangle(400, 700, 20, 20)).SetContents(Secret));

            var form = PdfFormCreator.GetAcroForm(document, true);
            form.AddField(new TextFormFieldBuilder(document, "visitor").SetWidgetRectangle(new Rectangle(72, 500, 200, 20)).SetFont(font).CreateText().SetValue(Secret));

            document.GetOutlines(false).AddOutline(Secret);
            document.AddFileAttachment("notes", PdfFileSpec.CreateEmbeddedFileSpec(document, Encoding.ASCII.GetBytes("Visitor " + Secret), "notes", "notes.txt", null, null));
            document.GetCatalog().SetOpenAction(PdfAction.CreateJavaScript($"app.alert('{Secret}');"));

            var piece = new PdfDictionary();
            piece.Put(new PdfName("Editor"), new PdfDictionary(new Dictionary<PdfName, PdfObject> { [PdfName.Private] = new PdfString(Secret) }));
            page.GetPdfObject().Put(PdfName.PieceInfo, piece);

            var figure = new PdfDictionary();
            figure.Put(PdfName.S, PdfName.Figure);
            figure.Put(PdfName.Alt, new PdfString(Secret));
            var tree = new PdfDictionary();
            tree.Put(PdfName.Type, PdfName.StructTreeRoot);
            tree.Put(PdfName.K, figure);
            document.GetCatalog().Put(PdfName.StructTreeRoot, tree.MakeIndirect(document));
        }

        return output.ToArray();
    }

    /// <summary>One line of Helvetica text on a page rotated by <paramref name="rotation"/> degrees.</summary>
    public static byte[] Rotated(int rotation, string text)
    {
        using var output = new MemoryStream();
        using (var document = new PdfDocument(new PdfWriter(output)))
        {
            var page = document.AddNewPage(PageSize.LETTER);
            page.SetRotation(rotation);
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            new PdfCanvas(page).BeginText().SetFontAndSize(font, 12).MoveText(72, 700).ShowText(text).EndText();
        }

        return output.ToArray();
    }

    /// <summary>A line of text above a 40 × 40 grey image at (72, 500)–(272, 700) in points.</summary>
    public static byte[] TextAndImage(string text)
    {
        using var output = new MemoryStream();
        using (var document = new PdfDocument(new PdfWriter(output)))
        {
            var page = document.AddNewPage(PageSize.LETTER);
            var font = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            var canvas = new PdfCanvas(page);
            canvas.BeginText().SetFontAndSize(font, 12).MoveText(72, 720).ShowText(text).EndText();

            var pixels = Enumerable.Repeat((byte)0x80, 40 * 40 * 3).ToArray();
            var image = ImageDataFactory.Create(40, 40, 3, 8, pixels, null);
            canvas.AddImageFittedIntoRectangle(image, new Rectangle(72, 500, 200, 200), false);
        }

        return output.ToArray();
    }
}
