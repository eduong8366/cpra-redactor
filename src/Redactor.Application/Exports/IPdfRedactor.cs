namespace Redactor.Application.Exports;

/// <summary>A rectangle to redact, in PDF user space (points, origin at the bottom left, before page rotation).</summary>
public sealed record RedactionBox(int PageNumber, double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;

    public double Height => Y1 - Y0;
}

/// <summary>
/// Produces the release copy of a PDF: everything under the boxes is removed from the content (glyphs, vector
/// paths and image pixels, not just covered), black boxes are drawn in their place, and the file is rebuilt
/// with page content and resources only. The implementation is swappable (ADR 0002): the default is iText
/// pdfSweep, under the AGPL.
/// </summary>
public interface IPdfRedactor
{
    /// <summary>Name and version of the engine, recorded in the verification report.</summary>
    string Engine { get; }

    /// <summary>
    /// Returns the redacted and sanitized file. Throws <see cref="PdfRedactionException"/> when the file cannot
    /// be redacted (for example an image under a box on a host without image support).
    /// </summary>
    byte[] Redact(byte[] pdf, IReadOnlyList<RedactionBox> boxes);
}

/// <summary>What the verifier needs to know about the redactions it checks.</summary>
/// <param name="Boxes">Every region of every accepted suggestion.</param>
/// <param name="Values">The text each accepted suggestion covers, one entry per segment, with its suggestion id.</param>
/// <param name="CanonicalText">The original's canonical text, for counting the values that are meant to stay.</param>
/// <param name="RedactedRanges">The accepted segments, as <c>[Start, End)</c> offsets into <paramref name="CanonicalText"/>.</param>
public sealed record VerificationInput(
    IReadOnlyList<RedactionBox> Boxes,
    IReadOnlyList<RedactedValue> Values,
    string CanonicalText,
    IReadOnlyList<(int Start, int End)> RedactedRanges);

public sealed record RedactedValue(long SuggestionId, string Text);

/// <summary>
/// Checks an export after redaction: that no redacted value can be extracted or found in the bytes, that no
/// hiding place (metadata, annotations, forms, attachments, alternate text) survived, that the file has one
/// revision, that the boxes are drawn and that text outside them was kept. The export is downloadable only
/// when every check passes.
/// </summary>
public interface IExportVerifier
{
    VerificationReport Verify(byte[] original, byte[] redacted, VerificationInput input);
}

/// <summary>Never contains a redacted value: only counts, page numbers and suggestion ids.</summary>
public sealed record VerificationReport(bool Passed, IReadOnlyList<VerificationCheck> Checks);

/// <param name="Id">Stable identifier, such as <c>text.pdfpig</c>.</param>
/// <param name="Name">What was checked, in words a supervisor can read.</param>
/// <param name="Detail">The outcome: counts and page numbers, never document text.</param>
/// <param name="SuggestionIds">The suggestions whose values were found, when the check is about values.</param>
public sealed record VerificationCheck(string Id, string Name, bool Passed, string Detail, IReadOnlyList<long>? SuggestionIds = null);

/// <summary>The file could not be redacted. The message is safe to show: it never quotes the document.</summary>
public sealed class PdfRedactionException : Exception
{
    public PdfRedactionException()
    {
    }

    public PdfRedactionException(string message)
        : base(message)
    {
    }

    public PdfRedactionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
