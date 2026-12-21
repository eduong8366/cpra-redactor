using System.Text.Json.Serialization;

namespace Redactor.Detection.Text;

/// <summary>A range of the canonical text, <c>[Start, End)</c> in UTF-16 code units.</summary>
public readonly record struct CharRange(int Start, int End)
{
    [JsonIgnore]
    public int Length => End - Start;

    public bool Overlaps(CharRange other) => Start < other.End && other.Start < End;
}
