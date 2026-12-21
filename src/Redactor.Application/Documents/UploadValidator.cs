using System.Globalization;

namespace Redactor.Application.Documents;

/// <summary>Upload checks, in the order a user would want to hear about them. Messages say what to do next.</summary>
public static class UploadValidator
{
    public const string FileField = "file";

    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();

    /// <summary>Checks that need only the bytes: present, within the size cap, and a PDF signature.</summary>
    public static string? CheckBytes(ReadOnlySpan<byte> content, long totalLength, DocumentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (totalLength == 0)
        {
            return "The file is empty. Choose a PDF file.";
        }

        if (totalLength > options.MaxFileBytes)
        {
            return $"The file is larger than {FormatMegabytes(options.MaxFileBytes)}. Upload a smaller PDF or split it.";
        }

        // The PDF specification allows bytes before the header; readers accept it within the first 1024 bytes.
        var head = content[..Math.Min(content.Length, 1024)];
        if (head.IndexOf(PdfSignature) < 0)
        {
            return "The file is not a PDF. Choose a PDF file.";
        }

        return null;
    }

    /// <summary>Checks that need the parsed file.</summary>
    public static string? CheckInspection(PdfInspection inspection, DocumentOptions options)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        ArgumentNullException.ThrowIfNull(options);

        if (!inspection.Readable || (!inspection.Encrypted && inspection.PageCount == 0))
        {
            return "The PDF could not be read. It may be damaged. Save it again as a PDF and upload the new copy.";
        }

        if (inspection.Encrypted)
        {
            return "The PDF is password-protected or encrypted. Remove the protection, save a new copy and upload that.";
        }

        if (inspection.PageCount > options.MaxPages)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"The PDF has {inspection.PageCount} pages. The limit is {options.MaxPages}. Split it into smaller files.");
        }

        if (inspection.PagesWithText == 0)
        {
            return "This PDF has no text layer: it looks like a scanned image. Scanned documents are not supported. "
                + "Upload a PDF created from the original file, or one that has been through text recognition (OCR).";
        }

        if (inspection.ImageOnlyPages.Count > 0)
        {
            var pages = inspection.ImageOnlyPages;
            var label = pages.Count == 1 ? "Page" : "Pages";
            var verb = pages.Count == 1 ? "has" : "have";
            return $"{label} {JoinPages(pages)} {verb} no text layer: they look like scanned images, so their content could not be "
                + "checked or redacted. Upload a PDF where every page has text, or one that has been through text recognition (OCR).";
        }

        return null;
    }

    private static string JoinPages(IReadOnlyList<int> pages)
    {
        var shown = pages.Take(10).Select(p => p.ToString(CultureInfo.InvariantCulture)).ToList();
        var list = shown.Count switch
        {
            1 => shown[0],
            _ => string.Join(", ", shown[..^1]) + " and " + shown[^1],
        };
        return pages.Count > shown.Count ? $"{list} (and {pages.Count - shown.Count} more)" : list;
    }

    private static string FormatMegabytes(long bytes) =>
        string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.#} MB");
}
