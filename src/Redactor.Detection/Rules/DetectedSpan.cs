using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// A value a detector flagged. Holds offsets, never the text: the text stays in the document.
/// </summary>
/// <param name="Category">A code from <see cref="Categories"/>.</param>
/// <param name="Segments">
/// The canonical ranges that hold the value, in order: one, or more when running headers and footers
/// interrupt a value that continues on the next page.
/// </param>
/// <param name="Confidence">0 to 1: how sure the detector is, for ordering and filtering in review.</param>
/// <param name="DetectorId">The detector, such as <c>rule:ssn</c>; merged spans list each one, joined by '+'.</param>
/// <param name="Reason">Why it was flagged, in words a reviewer can check. Never quotes the document.</param>
public sealed record DetectedSpan(string Category, IReadOnlyList<CharRange> Segments, double Confidence, string DetectorId, string Reason)
{
    public int Start => Segments[0].Start;

    public int End => Segments[^1].End;

    public bool Overlaps(DetectedSpan other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Segments.Any(a => other.Segments.Any(a.Overlaps));
    }

    public bool Overlaps(IEnumerable<CharRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        return ranges.Any(r => Segments.Any(r.Overlaps));
    }
}
