using Redactor.Detection.Text;

namespace Redactor.Application.Documents;

/// <summary>Reads PDFs. Implemented with PdfPig.</summary>
public interface IPdfExtractor
{
    /// <summary>A quick look at the file for upload validation. Never throws for bad input.</summary>
    PdfInspection Inspect(ReadOnlyMemory<byte> pdf);

    /// <summary>Extracts the canonical text, words and letters in reading order.</summary>
    /// <exception cref="PdfUnreadableException">The file cannot be parsed.</exception>
    CanonicalText Extract(ReadOnlyMemory<byte> pdf);
}

/// <param name="Readable">False when the file cannot be parsed as a PDF.</param>
/// <param name="Encrypted">True for password-protected or encrypted files.</param>
/// <param name="PagesWithText">Pages with at least one letter of extractable text.</param>
/// <param name="ImageOnlyPages">
/// Pages with images but no text: most likely scanned. Their content could not be found or redacted.
/// </param>
public sealed record PdfInspection(
    bool Readable,
    bool Encrypted,
    int PageCount,
    int PagesWithText,
    IReadOnlyList<int> ImageOnlyPages)
{
    public static PdfInspection Unreadable { get; } = new(false, false, 0, 0, []);

    public static PdfInspection EncryptedFile { get; } = new(true, true, 0, 0, []);
}

/// <summary>The extractor could not parse the file. The message never quotes document content.</summary>
public sealed class PdfUnreadableException : Exception
{
    public PdfUnreadableException()
    {
    }

    public PdfUnreadableException(string message)
        : base(message)
    {
    }

    public PdfUnreadableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
