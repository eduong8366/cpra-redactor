using System.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Redactor.Tests.Shared;

/// <summary>Small synthetic PDFs built in memory for tests. All text is made up.</summary>
internal static class TestPdfs
{
    public const double PageWidth = 612;
    public const double PageHeight = 792;
    private const double Left = 72;
    private const double Top = 720;
    private const double LineSpacing = 18;

    // A 1x1 opaque white PNG, standing in for a scanned page image.
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8/5+hHgAHggJ/PchI7wAAAABJRU5ErkJggg==");

    /// <summary>One page per entry; each page is a list of lines written top to bottom in Helvetica 12.</summary>
    public static byte[] Text(params string[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageWidth, PageHeight);
            for (var i = 0; i < lines.Length; i++)
            {
                page.AddText(lines[i], 12, new PdfPoint(Left, Top - (i * LineSpacing)), font);
            }
        }

        return builder.Build();
    }

    /// <summary>A single page with one line of text.</summary>
    public static byte[] OneLine(string text) => Text([text]);

    /// <summary>Pages that are only an image, like a scan without OCR.</summary>
    public static byte[] Scanned(int pages = 1)
    {
        var builder = new PdfDocumentBuilder();
        for (var i = 0; i < pages; i++)
        {
            builder.AddPage(PageWidth, PageHeight).AddPng(Png, new PdfRectangle(0, 0, PageWidth, PageHeight));
        }

        return builder.Build();
    }

    /// <summary>Text pages with image-only pages at the given (1-based) positions.</summary>
    public static byte[] WithScannedPages(int pageCount, params int[] scannedPages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        for (var number = 1; number <= pageCount; number++)
        {
            var page = builder.AddPage(PageWidth, PageHeight);
            if (scannedPages.Contains(number))
            {
                page.AddPng(Png, new PdfRectangle(0, 0, PageWidth, PageHeight));
            }
            else
            {
                page.AddText($"Page {number} text", 12, new PdfPoint(Left, Top), font);
            }
        }

        return builder.Build();
    }

    /// <summary>A text page followed by a page with nothing on it.</summary>
    public static byte[] WithBlankPage()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(PageWidth, PageHeight).AddText("Before the blank page", 12, new PdfPoint(Left, Top), font);
        builder.AddPage(PageWidth, PageHeight);
        return builder.Build();
    }

    public static byte[] Pages(int count) =>
        Text(Enumerable.Range(1, count).Select(n => new[] { $"Page {n}" }).ToArray());

    /// <summary>
    /// A text PDF whose trailer names a Standard security handler with values no password opens.
    /// Enough for a reader to treat it as encrypted.
    /// </summary>
    public static byte[] Encrypted()
    {
        var pdf = Encoding.Latin1.GetString(OneLine("Confidential"));
        var trailer = pdf.LastIndexOf("trailer", StringComparison.Ordinal);
        var dictStart = pdf.IndexOf("<<", trailer, StringComparison.Ordinal);
        var key = new string('A', 64);
        var encrypt = $"/Encrypt << /Filter /Standard /V 1 /R 2 /O <{key}> /U <{key}> /P -4 >> /ID [<{key[..32]}> <{key[..32]}>] ";
        return Encoding.Latin1.GetBytes(pdf.Insert(dictStart + 2, encrypt));
    }
}
