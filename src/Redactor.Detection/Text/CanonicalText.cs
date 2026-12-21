namespace Redactor.Detection.Text;

/// <summary>
/// An axis-aligned rectangle in PDF user space: points, origin at the bottom left of the page, before
/// any page rotation is applied. PdfPig and iText both use this space, so regions can be passed between them.
/// </summary>
public readonly record struct BoundingBox(double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;

    public double Height => Y1 - Y0;

    public static BoundingBox Union(BoundingBox a, BoundingBox b) =>
        new(Math.Min(a.X0, b.X0), Math.Min(a.Y0, b.Y0), Math.Max(a.X1, b.X1), Math.Max(a.Y1, b.Y1));
}

/// <summary>
/// The document's text as one string, with every page, word and letter mapped back to the page.
/// <list type="bullet">
/// <item>Words appear in reading order, separated by <c>' '</c>.</item>
/// <item>Lines end with <c>'\n'</c> (not after the last line of a page).</item>
/// <item>Pages are separated by <c>'\f'</c> (not after the last page).</item>
/// <item>Words never contain whitespace or control characters, so these separators are unambiguous.</item>
/// </list>
/// Offsets are UTF-16 code units, <c>[CharStart, CharEnd)</c>, as in <see cref="string.Substring(int, int)"/>.
/// Detectors return offsets into <see cref="Text"/>; the boxes turn them into page regions.
/// </summary>
public sealed class CanonicalText
{
    public const char WordSeparator = ' ';
    public const char LineSeparator = '\n';
    public const char PageSeparator = '\f';

    public CanonicalText(string text, IReadOnlyList<TextPage> pages, IReadOnlyList<TextWord> words, IReadOnlyList<TextLetter> letters)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(words);
        ArgumentNullException.ThrowIfNull(letters);
        Text = text;
        Pages = pages;
        Words = words;
        Letters = letters;
    }

    public string Text { get; }

    public IReadOnlyList<TextPage> Pages { get; }

    /// <summary>All words in reading order (ascending <see cref="TextWord.CharStart"/>).</summary>
    public IReadOnlyList<TextWord> Words { get; }

    /// <summary>All letters in reading order (ascending <see cref="TextLetter.CharStart"/>).</summary>
    public IReadOnlyList<TextLetter> Letters { get; }

    public string Slice(int charStart, int charEnd) => Text[charStart..charEnd];
}

/// <param name="PageNumber">1-based.</param>
/// <param name="Width">Page width in points, before rotation.</param>
/// <param name="Height">Page height in points, before rotation.</param>
/// <param name="Rotation">Clockwise display rotation in degrees: 0, 90, 180 or 270.</param>
/// <param name="CharStart">Start of the page's text; equal to <paramref name="CharEnd"/> for a page without text.</param>
/// <param name="CharEnd">End of the page's text, excluding the page separator.</param>
public sealed record TextPage(int PageNumber, double Width, double Height, int Rotation, int CharStart, int CharEnd);

/// <param name="LineIndex">0-based line number within the page, in reading order.</param>
public sealed record TextWord(int PageNumber, int LineIndex, int CharStart, int CharEnd, BoundingBox Box);

/// <summary>One glyph. A ligature such as "ﬁ" is one letter covering one or more characters.</summary>
public sealed record TextLetter(int PageNumber, int CharStart, int CharEnd, BoundingBox Box);
