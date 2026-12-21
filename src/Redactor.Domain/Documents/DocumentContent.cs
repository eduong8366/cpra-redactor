namespace Redactor.Domain.Documents;

/// <summary>
/// The canonical text of a document (see Redactor.Detection's CanonicalText). Stored once, in its own
/// table, so loading a document's status never loads its text. Words and suggestions refer to it by offset.
/// </summary>
public sealed class DocumentText
{
    public DocumentText(int documentId, string text)
    {
        DocumentId = documentId;
        Text = text;
    }

    public int DocumentId { get; private set; }

    public string Text { get; private set; }
}

/// <summary>Page geometry, the page's text range and its letter boxes.</summary>
public sealed class DocumentPage
{
    public int DocumentId { get; init; }

    /// <summary>1-based.</summary>
    public int PageNumber { get; init; }

    /// <summary>Points, before rotation.</summary>
    public double Width { get; init; }

    public double Height { get; init; }

    /// <summary>Clockwise display rotation: 0, 90, 180 or 270.</summary>
    public int Rotation { get; init; }

    public int CharStart { get; init; }

    public int CharEnd { get; init; }

    /// <summary>
    /// Every letter's offsets and box, compressed. Letters are read only to build redaction regions, so one
    /// blob per page keeps the row count down (a page can have thousands of letters).
    /// </summary>
#pragma warning disable CA1819 // Mapped to varbinary(max).
    public byte[] LetterBoxes { get; init; } = [];
#pragma warning restore CA1819
}

/// <summary>
/// One word's position. The word's text is not stored here: it is <c>Text[CharStart..CharEnd]</c> of the
/// document's <see cref="DocumentText"/>, so the sensitive text exists in one place only.
/// </summary>
public sealed class DocumentWord
{
    public long Id { get; init; }

    public int DocumentId { get; init; }

    public int PageNumber { get; init; }

    public int LineIndex { get; init; }

    public int CharStart { get; init; }

    public int CharEnd { get; init; }

    public double X0 { get; init; }

    public double Y0 { get; init; }

    public double X1 { get; init; }

    public double Y1 { get; init; }
}
