using System.Text;

namespace Redactor.Detection;

/// <summary>
/// Decides when two suggestions hold the same value, so a reviewer can accept every occurrence at once.
/// The key is compared in memory and never stored or sent: it is the value itself, normalized.
/// </summary>
public static class Occurrences
{
    /// <summary>
    /// The category plus the value, normalized. Email addresses ignore case and whitespace (a rejoined line
    /// break). Everything else keeps letters and digits only, so <c>(916) 555-0123</c> and
    /// <c>916.555.0123</c> are the same phone number.
    /// </summary>
    public static string Key(string categoryCode, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(categoryCode);
        ArgumentNullException.ThrowIfNull(value);

        var builder = new StringBuilder(categoryCode.Length + 1 + value.Length);
        builder.Append(categoryCode).Append('|');
        var isEmail = categoryCode == Categories.Email;
        foreach (var c in value)
        {
            if (isEmail ? !char.IsWhiteSpace(c) : char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToUpperInvariant(c));
            }
        }

        return builder.ToString();
    }

    /// <summary>The value of a suggestion whose segments may be interrupted by page furniture.</summary>
    public static string ValueOf(string text, IEnumerable<(int Start, int End)> segments)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(segments);
        return string.Join(' ', segments.Select(s => text[Math.Clamp(s.Start, 0, text.Length)..Math.Clamp(s.End, 0, text.Length)]));
    }
}
