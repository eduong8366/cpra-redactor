using System.Buffers.Binary;
using System.IO.Compression;
using Redactor.Detection.Text;

namespace Redactor.Infrastructure.Documents;

/// <summary>
/// Packs a page's letters into <c>DocumentPages.LetterBoxes</c>: a version byte, then Brotli-compressed
/// records of (char start, char length, x0, y0, x1, y1). Coordinates are stored as 32-bit floats, which keeps
/// them to well under 0.01 pt on any real page size.
/// </summary>
public static class LetterBoxCodec
{
    private const byte Version = 1;
    private const int RecordSize = 4 + 2 + (4 * 4);

    public static byte[] Encode(IReadOnlyList<TextLetter> letters)
    {
        ArgumentNullException.ThrowIfNull(letters);

        var raw = new byte[4 + (letters.Count * RecordSize)];
        var span = raw.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(span, letters.Count);
        var offset = 4;
        foreach (var letter in letters)
        {
            var length = letter.CharEnd - letter.CharStart;
            if (length is <= 0 or > ushort.MaxValue)
            {
                throw new ArgumentException($"Letter at {letter.CharStart} has an invalid length {length}.", nameof(letters));
            }

            BinaryPrimitives.WriteInt32LittleEndian(span[offset..], letter.CharStart);
            BinaryPrimitives.WriteUInt16LittleEndian(span[(offset + 4)..], (ushort)length);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 6)..], (float)letter.Box.X0);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 10)..], (float)letter.Box.Y0);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 14)..], (float)letter.Box.X1);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 18)..], (float)letter.Box.Y1);
            offset += RecordSize;
        }

        using var output = new MemoryStream();
        output.WriteByte(Version);
        using (var brotli = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            brotli.Write(raw);
        }

        return output.ToArray();
    }

    public static IReadOnlyList<TextLetter> Decode(int pageNumber, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0 || data[0] != Version)
        {
            throw new InvalidDataException("Unknown letter box format.");
        }

        using var input = new MemoryStream(data, 1, data.Length - 1);
        using var brotli = new BrotliStream(input, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        brotli.CopyTo(raw);
        var span = raw.GetBuffer().AsSpan(0, (int)raw.Length);

        var count = BinaryPrimitives.ReadInt32LittleEndian(span);
        if (count < 0 || span.Length != 4 + (count * RecordSize))
        {
            throw new InvalidDataException("Letter box data is truncated.");
        }

        var letters = new List<TextLetter>(count);
        var offset = 4;
        for (var i = 0; i < count; i++)
        {
            var start = BinaryPrimitives.ReadInt32LittleEndian(span[offset..]);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 4)..]);
            var box = new BoundingBox(
                BinaryPrimitives.ReadSingleLittleEndian(span[(offset + 6)..]),
                BinaryPrimitives.ReadSingleLittleEndian(span[(offset + 10)..]),
                BinaryPrimitives.ReadSingleLittleEndian(span[(offset + 14)..]),
                BinaryPrimitives.ReadSingleLittleEndian(span[(offset + 18)..]));
            letters.Add(new TextLetter(pageNumber, start, start + length, box));
            offset += RecordSize;
        }

        return letters;
    }
}
