using Redactor.Detection.Text;

namespace Redactor.Detection.Rules;

/// <summary>
/// Combines detections so a reviewer sees each value once.
/// <list type="bullet">
/// <item>Overlapping detections of the same category become one: the union of their ranges, the highest confidence and that detection's reason, and every detector id.</item>
/// <item>A detection inside one of another category with at least its confidence is dropped (a phone-shaped run inside a card number).</item>
/// <item>Other overlaps of different categories are kept: the reviewer decides.</item>
/// </list>
/// </summary>
public static class SpanMerger
{
    public static IReadOnlyList<DetectedSpan> Merge(IEnumerable<DetectedSpan> detections)
    {
        ArgumentNullException.ThrowIfNull(detections);
        var merged = new List<DetectedSpan>();
        foreach (var group in detections.GroupBy(d => d.Category, StringComparer.Ordinal))
        {
            var pending = group.OrderBy(d => d.Start).ThenByDescending(d => d.End).ToList();
            var current = pending.Count > 0 ? pending[0] : null;
            foreach (var next in pending.Skip(1))
            {
                if (current!.Overlaps(next))
                {
                    current = Combine(current, next);
                }
                else
                {
                    merged.Add(current);
                    current = next;
                }
            }

            if (current is not null)
            {
                merged.Add(current);
            }
        }

        var kept = merged
            .Where(d => !merged.Any(o => !ReferenceEquals(o, d) && o.Category != d.Category && o.Confidence >= d.Confidence && Contains(o, d)))
            .OrderBy(d => d.Start)
            .ThenBy(d => d.Category, StringComparer.Ordinal)
            .ToList();
        return kept;
    }

    /// <summary>Sorted, non-overlapping ranges covering every input range; touching ranges are joined.</summary>
    public static IReadOnlyList<CharRange> Union(IEnumerable<CharRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(ranges);
        var result = new List<CharRange>();
        foreach (var r in ranges.Where(r => r.Length > 0).OrderBy(r => r.Start))
        {
            if (result.Count > 0 && r.Start <= result[^1].End)
            {
                result[^1] = new CharRange(result[^1].Start, Math.Max(result[^1].End, r.End));
            }
            else
            {
                result.Add(r);
            }
        }

        return result;
    }

    private static DetectedSpan Combine(DetectedSpan a, DetectedSpan b)
    {
        var best = b.Confidence > a.Confidence ? b : a;
        var ids = a.DetectorId.Split('+').Concat(b.DetectorId.Split('+')).Distinct(StringComparer.Ordinal);
        return new DetectedSpan(a.Category, Union(a.Segments.Concat(b.Segments)), best.Confidence, string.Join('+', ids), best.Reason);
    }

    private static bool Contains(DetectedSpan outer, DetectedSpan inner) =>
        inner.Segments.All(s => outer.Segments.Any(o => o.Start <= s.Start && s.End <= o.End));
}
