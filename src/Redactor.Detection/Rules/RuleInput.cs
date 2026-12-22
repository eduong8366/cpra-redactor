using System.Text.RegularExpressions;
using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// What a rule detector reads: the body view of the document (running headers and footers left out) and
/// the layout, for the label next to a value or the table header above it.
/// </summary>
public sealed class RuleInput
{
    public RuleInput(CanonicalText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Layout = new TextLayout(text);
        View = PageFurniture.BodyView(Layout);
    }

    public TextLayout Layout { get; }

    public TextView View { get; }

    /// <summary>
    /// Up to <paramref name="maxWords"/> words of the view before <paramref name="viewIndex"/>, lower case,
    /// with typographic apostrophes made plain.
    /// </summary>
    public string WordsBefore(int viewIndex, int maxWords)
    {
        var text = View.Text;
        var i = viewIndex;
        var words = 0;
        while (i > 0 && words < maxWords)
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1]))
            {
                i--;
            }

            while (i > 0 && !char.IsWhiteSpace(text[i - 1]))
            {
                i--;
            }

            words++;
        }

        return Plain(text[i..viewIndex]);
    }

    /// <summary>
    /// True when <paramref name="keywords"/> matches the words just before the value, the label to its left on
    /// the same row, or the header of its table column (when
    /// <paramref name="columnHeader"/> is set). Returns where the keyword was found, for the reason.
    /// </summary>
    public string? FindLabel(Regex keywords, int viewIndex, IReadOnlyList<CharRange> segments, int maxWordsBefore, bool columnHeader = false)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(segments);
        if (keywords.IsMatch(WordsBefore(viewIndex, maxWordsBefore)))
        {
            return "a label just before it";
        }

        if (segments.Count == 0)
        {
            return null;
        }

        if (keywords.IsMatch(Plain(Layout.RowLabel(segments[0]))))
        {
            return "a label to its left";
        }

        if (columnHeader && keywords.IsMatch(Plain(Layout.ColumnHeader(segments[0]))))
        {
            return "its column header";
        }

        return null;
    }

    private static string Plain(string text) => text.ToLowerInvariant().Replace('\u2019', '\'').Replace('\u2018', '\'');
}
