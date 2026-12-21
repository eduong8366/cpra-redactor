using System.Text;

namespace Redactor.Detection.Text;

/// <summary>A glyph as an extractor reports it.</summary>
public sealed record SourceLetter(string Value, BoundingBox Box);

/// <summary>A word: its letters in reading order.</summary>
public sealed record SourceWord(IReadOnlyList<SourceLetter> Letters);

/// <summary>A line: its words in reading order.</summary>
public sealed record SourceLine(IReadOnlyList<SourceWord> Words);

/// <summary>A page: its lines in reading order.</summary>
public sealed record SourcePage(int PageNumber, double Width, double Height, int Rotation, IReadOnlyList<SourceLine> Lines);

/// <summary>
/// Builds <see cref="CanonicalText"/> from extractor output that is already in reading order. Pure, so the
/// evaluation harness produces exactly the offsets the application stores.
/// </summary>
public static class CanonicalTextBuilder
{
    public static CanonicalText Build(IEnumerable<SourcePage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        var text = new StringBuilder();
        var textPages = new List<TextPage>();
        var words = new List<TextWord>();
        var letters = new List<TextLetter>();
        var expectedPage = 1;

        foreach (var page in pages)
        {
            if (page.PageNumber != expectedPage)
            {
                throw new ArgumentException($"Pages must be numbered 1, 2, 3…; expected {expectedPage}, got {page.PageNumber}.", nameof(pages));
            }

            if (expectedPage > 1)
            {
                text.Append(CanonicalText.PageSeparator);
            }

            var pageStart = text.Length;
            var lineIndex = 0;

            foreach (var line in page.Lines)
            {
                var lineWords = line.Words.Select(Clean).Where(w => w.Count > 0).ToList();
                if (lineWords.Count == 0)
                {
                    continue;
                }

                if (lineIndex > 0)
                {
                    text.Append(CanonicalText.LineSeparator);
                }

                for (var w = 0; w < lineWords.Count; w++)
                {
                    if (w > 0)
                    {
                        text.Append(CanonicalText.WordSeparator);
                    }

                    var wordStart = text.Length;
                    var box = lineWords[w][0].Box;
                    foreach (var letter in lineWords[w])
                    {
                        var letterStart = text.Length;
                        text.Append(letter.Value);
                        letters.Add(new TextLetter(page.PageNumber, letterStart, text.Length, letter.Box));
                        box = BoundingBox.Union(box, letter.Box);
                    }

                    words.Add(new TextWord(page.PageNumber, lineIndex, wordStart, text.Length, box));
                }

                lineIndex++;
            }

            textPages.Add(new TextPage(page.PageNumber, page.Width, page.Height, page.Rotation, pageStart, text.Length));
            expectedPage++;
        }

        return new CanonicalText(text.ToString(), textPages, words, letters);
    }

    /// <summary>
    /// Drops whitespace and control characters from letter values (they would collide with the separators)
    /// and then drops letters left empty.
    /// </summary>
    private static List<SourceLetter> Clean(SourceWord word) =>
        word.Letters
            .Select(l => l with { Value = Printable(l.Value) })
            .Where(l => l.Value.Length > 0)
            .ToList();

    private static string Printable(string value)
    {
        if (!value.Any(IsDropped))
        {
            return value;
        }

        return string.Concat(value.Where(c => !IsDropped(c)));
    }

    private static bool IsDropped(char c) => char.IsWhiteSpace(c) || char.IsControl(c);
}
