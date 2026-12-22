using Redactor.Detection.Text;

namespace Redactor.Detection.Evaluation;

/// <summary>
/// One hand-made (synthetic) answer: a value in a dataset document and whether it should be redacted.
/// Written one per line to <c>labels.jsonl</c> by the generator and read by the evaluation harness.
/// </summary>
/// <param name="DocumentId">File name without extension, such as <c>dev-001</c>.</param>
/// <param name="LabelId">Unique in the dataset, such as <c>dev-001-07</c>.</param>
/// <param name="Category">A code from <see cref="Categories"/>.</param>
/// <param name="Sensitive">
/// False for hard negatives: values that look like the category but should be released under the labeling
/// guide, such as a city department's phone number or a case number shaped like an SSN.
/// </param>
/// <param name="Text">The value as written, with line and page breaks shown as single spaces.</param>
/// <param name="Occurrence">1-based: which occurrence of <paramref name="Text"/> in the document this is.</param>
/// <param name="CharStart">Start offset in the document's canonical text (the start of the first segment).</param>
/// <param name="CharEnd">End offset (exclusive) in the document's canonical text (the end of the last segment).</param>
/// <param name="Segments">
/// The ranges that hold the value. One range, except when the value continues on the next page: then the
/// running footer and header between its two parts are left out, and there are two or more ranges.
/// </param>
/// <param name="Page">Page where the value starts.</param>
/// <param name="EndPage">Page where the value ends; differs from <paramref name="Page"/> for page-spanning values.</param>
/// <param name="Tags">Hard-case markers, such as <c>line-wrapped</c>, <c>page-spanning</c> or <c>look-alike</c>.</param>
public sealed record GoldLabel(
    string DocumentId,
    string LabelId,
    string Category,
    bool Sensitive,
    string Text,
    int Occurrence,
    int CharStart,
    int CharEnd,
    IReadOnlyList<CharRange> Segments,
    int Page,
    int EndPage,
    IReadOnlyList<string> Tags);

/// <summary>Tags used on <see cref="GoldLabel.Tags"/>.</summary>
public static class LabelTags
{
    /// <summary>The value continues on the next line.</summary>
    public const string LineWrapped = "line-wrapped";

    /// <summary>The value continues on the next page.</summary>
    public const string PageSpanning = "page-spanning";

    /// <summary>A line break falls after a hyphen inside the value.</summary>
    public const string HyphenBreak = "hyphen-break";

    /// <summary>A word in the value was too long for its line or table cell and was broken without a hyphen.</summary>
    public const string WordBreak = "word-break";

    /// <summary>A hyphenated name.</summary>
    public const string HyphenatedName = "hyphenated-name";

    /// <summary>A name that is also a common English word, such as Rose or Price.</summary>
    public const string CommonWordName = "common-word-name";

    /// <summary>A value shaped like a sensitive one, such as a case number formatted like an SSN.</summary>
    public const string LookAlike = "look-alike";

    /// <summary>A public official or employee named while acting in their official role.</summary>
    public const string OfficialCapacity = "official-capacity";

    /// <summary>
    /// Information the labeling guide treats as public: a government office's contact details, a public place,
    /// the site of a reported code violation or a permit, or a speaker's name in public meeting minutes.
    /// </summary>
    public const string PublicInfo = "public-info";

    /// <summary>A surname used on its own after the full name was given.</summary>
    public const string SurnameOnly = "surname-only";

    /// <summary>The value is in a table cell.</summary>
    public const string Table = "table";

    /// <summary>The value is in a two-column form layout.</summary>
    public const string FormField = "form-field";
}
