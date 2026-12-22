using System.Globalization;
using System.Text;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using Redactor.Application.Exports;
using Redactor.Infrastructure.Documents;
using PigDocument = UglyToad.PdfPig.PdfDocument;
using PigParsingOptions = UglyToad.PdfPig.ParsingOptions;

namespace Redactor.Infrastructure.Exports;

/// <summary>
/// The checks that gate an export's download (test strategy in the design plan, section 6). Each one looks at
/// the redacted file independently of how it was made, with two extractors (PdfPig and iText), the raw bytes,
/// the object tree and the drawing operations. Reports carry counts, pages and suggestion ids, never values.
/// </summary>
public sealed class ExportVerifier : IExportVerifier
{
    /// <summary>A glyph whose centre is this far inside a box counts as under it.</summary>
    private const double UnderBoxInset = 1.0;

    /// <summary>A glyph whose box is this far from every box must survive redaction.</summary>
    private const double KeptMargin = 1.0;

    /// <summary>How far a drawn black box may fall short of a region, in points (float rounding).</summary>
    private const double CoverTolerance = 0.5;

    private static readonly HashSet<string> AllowedInfoKeys = new(StringComparer.Ordinal) { "Producer", "CreationDate", "ModDate" };
    private static readonly HashSet<string> AllowedCatalogKeys = new(StringComparer.Ordinal) { "Type", "Pages", "Version" };
    private static readonly HashSet<string> AllowedPageKeys = new(StringComparer.Ordinal)
    {
        "Type", "Parent", "MediaBox", "CropBox", "TrimBox", "BleedBox", "ArtBox", "Rotate", "UserUnit", "Resources", "Contents",
    };

    /// <summary>Keys that must not appear anywhere in the file: each can hold text or run code.</summary>
    private static readonly string[] ForbiddenKeys =
    [
        "ActualText", "Alt", "E", "JS", "JavaScript", "Annots", "AcroForm", "Outlines", "Names", "Dests", "OpenAction",
        "AA", "StructTreeRoot", "OCProperties", "Metadata", "PieceInfo", "EmbeddedFiles", "EmbeddedFile", "Thumb",
        "Threads", "B", "AF", "Collection", "Perms",
    ];

    static ExportVerifier() => Encoding.RegisterProvider(StandardEncodingProvider.Instance);

    public VerificationReport Verify(byte[] original, byte[] redacted, VerificationInput input)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(redacted);
        ArgumentNullException.ThrowIfNull(input);

        var counter = new LeakCounter(input);
        var checks = new List<VerificationCheck>();

        Pages originalPages;
        Pages redactedPages;
        try
        {
            originalPages = ReadWithPdfPig(original);
            redactedPages = ReadWithPdfPig(redacted);
        }
#pragma warning disable CA1031 // An unreadable export fails verification rather than the request.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            checks.Add(new VerificationCheck("file.readable", "The export opens as a PDF", false, $"PdfPig could not read it ({ex.GetType().Name})."));
            return new VerificationReport(false, checks);
        }

        checks.Add(PageCount(originalPages, redactedPages));
        checks.Add(TextCheck("text.pdfpig", "No redacted value in the text PdfPig extracts", counter, originalPages.Text, redactedPages.Text));

        try
        {
            using var originalDoc = new PdfDocument(new PdfReader(new MemoryStream(original)));
            using var redactedDoc = new PdfDocument(new PdfReader(new MemoryStream(redacted)));

            checks.Add(TextCheck("text.itext", "No redacted value in the text iText extracts", counter, ExtractWithIText(originalDoc), ExtractWithIText(redactedDoc)));
            checks.Add(GlyphsUnderBoxes(input.Boxes, redactedPages));
            checks.Add(RawBytes(counter, originalDoc, redactedDoc));
            checks.Add(HiddenContent(redactedDoc));
            checks.Add(SingleRevision(redacted, redactedDoc));
            checks.Add(BoxesDrawn(input.Boxes, redactedDoc));
            checks.Add(TextKept(input.Boxes, originalPages, redactedPages));
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            checks.Add(new VerificationCheck("file.readable", "The export opens as a PDF", false, $"iText could not read it ({ex.GetType().Name})."));
        }

        return new VerificationReport(checks.All(c => c.Passed), checks);
    }

    private static VerificationCheck PageCount(Pages original, Pages redacted) =>
        new(
            "pages.count",
            "Every page is in the export",
            original.Letters.Count == redacted.Letters.Count,
            string.Create(CultureInfo.InvariantCulture, $"{redacted.Letters.Count} of {original.Letters.Count} pages."));

    private static VerificationCheck TextCheck(string id, string name, LeakCounter counter, string originalText, string redactedText)
    {
        var original = LeakCounter.Squash(originalText);
        var redacted = LeakCounter.Squash(redactedText);
        var leaked = counter.Values
            .Where(v => LeakCounter.Leaks(LeakCounter.Count(redacted, v.Text), LeakCounter.Count(original, v.Text), counter.RedactedCount(v)))
            .ToList();

        return leaked.Count == 0
            ? new VerificationCheck(id, name, true, string.Create(CultureInfo.InvariantCulture, $"Checked {counter.Values.Count} distinct values; none found."))
            : new VerificationCheck(
                id,
                name,
                false,
                string.Create(CultureInfo.InvariantCulture, $"{leaked.Count} of {counter.Values.Count} distinct values can still be extracted."),
                leaked.SelectMany(v => v.SuggestionIds).Distinct().Order().ToList());
    }

    private static VerificationCheck GlyphsUnderBoxes(IReadOnlyList<RedactionBox> boxes, Pages redacted)
    {
        var pages = new SortedSet<int>();
        var count = 0;
        foreach (var box in boxes)
        {
            if (box.PageNumber > redacted.Letters.Count || box.Width <= 2 * UnderBoxInset || box.Height <= 2 * UnderBoxInset)
            {
                continue;
            }

            var under = redacted.Letters[box.PageNumber - 1].Count(l =>
                l.CenterX > box.X0 + UnderBoxInset && l.CenterX < box.X1 - UnderBoxInset
                && l.CenterY > box.Y0 + UnderBoxInset && l.CenterY < box.Y1 - UnderBoxInset);
            if (under > 0)
            {
                count += under;
                pages.Add(box.PageNumber);
            }
        }

        return count == 0
            ? new VerificationCheck("glyphs.under-boxes", "No text left under a black box", true, string.Create(CultureInfo.InvariantCulture, $"Checked {boxes.Count} boxes."))
            : new VerificationCheck("glyphs.under-boxes", "No text left under a black box", false, string.Create(CultureInfo.InvariantCulture, $"{count} characters remain under boxes on pages {string.Join(", ", pages)}."));
    }

    private static VerificationCheck TextKept(IReadOnlyList<RedactionBox> boxes, Pages original, Pages redacted)
    {
        var missingPages = new SortedSet<int>();
        var expectedTotal = 0;
        for (var page = 1; page <= Math.Min(original.Letters.Count, redacted.Letters.Count); page++)
        {
            var pageBoxes = boxes.Where(b => b.PageNumber == page).ToList();
            var expected = original.Letters[page - 1].Count(l => !pageBoxes.Any(b => Near(l, b)));
            expectedTotal += expected;
            if (redacted.Letters[page - 1].Count < expected)
            {
                missingPages.Add(page);
            }
        }

        return missingPages.Count == 0
            ? new VerificationCheck("text.kept", "Text away from the boxes is kept", true, string.Create(CultureInfo.InvariantCulture, $"{expectedTotal} characters away from the boxes are still in the export."))
            : new VerificationCheck("text.kept", "Text away from the boxes is kept", false, $"Characters away from any box are missing on pages {string.Join(", ", missingPages)}.");
    }

    private static bool Near(Letter letter, RedactionBox box) =>
        letter.X1 > box.X0 - KeptMargin && letter.X0 < box.X1 + KeptMargin
        && letter.Y1 > box.Y0 - KeptMargin && letter.Y0 < box.Y1 + KeptMargin;

    /// <summary>
    /// Searches every decoded stream (except fonts and images) and every string and name in the file for each
    /// value: as Latin-1, UTF-16BE, PDF hex, and the codes of each font that can draw it.
    /// </summary>
    private static VerificationCheck RawBytes(LeakCounter counter, PdfDocument original, PdfDocument redacted)
    {
        var originalChunks = CollectChunks(original);
        var redactedChunks = CollectChunks(redacted);
        var originalFonts = CollectFonts(original);
        var redactedFonts = CollectFonts(redacted);

        var leaked = new List<CountedValue>();
        foreach (var token in counter.RawTokens)
        {
            var redactedForms = Encodings(token.Text, redactedFonts);
            var originalForms = Encodings(token.Text, originalFonts);
            foreach (var form in redactedForms)
            {
                var found = CountIn(redactedChunks, form.Value);
                if (found == 0)
                {
                    continue;
                }

                var before = originalForms.TryGetValue(form.Key, out var originalForm) ? CountIn(originalChunks, originalForm) : 0;
                if (LeakCounter.Leaks(found, before, counter.RedactedRawCount(token)))
                {
                    leaked.Add(token);
                    break;
                }
            }
        }

        return leaked.Count == 0
            ? new VerificationCheck("raw.bytes", "No redacted value in the file's bytes", true, string.Create(CultureInfo.InvariantCulture, $"Searched {redactedChunks.Count} decoded streams and strings for {counter.RawTokens.Count} values and words."))
            : new VerificationCheck(
                "raw.bytes",
                "No redacted value in the file's bytes",
                false,
                string.Create(CultureInfo.InvariantCulture, $"{leaked.Count} values or words were found in the raw bytes."),
                leaked.SelectMany(v => v.SuggestionIds).Distinct().Order().ToList());
    }

    private static Dictionary<string, byte[]> Encodings(string text, IReadOnlyList<(string Key, PdfFont Font)> fonts)
    {
        var latin = Encoding.Latin1.GetBytes(text);
        var forms = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["latin1"] = latin,
            ["utf16"] = Encoding.BigEndianUnicode.GetBytes(text),
            ["hex"] = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(latin)),
            ["HEX"] = Encoding.ASCII.GetBytes(Convert.ToHexString(latin)),
        };

        foreach (var (key, font) in fonts)
        {
            try
            {
                if (!text.All(c => c == ' ' ? font.ContainsGlyph(' ') : font.ContainsGlyph(c)))
                {
                    continue;
                }

                var codes = font.ConvertToBytes(text);
                if (codes.Length == 0 || codes.AsSpan().SequenceEqual(latin))
                {
                    continue;
                }

                forms["font:" + key] = codes;
                forms["fonthex:" + key] = Encoding.ASCII.GetBytes(Convert.ToHexString(codes));
                forms["fonthexlower:" + key] = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(codes));
            }
#pragma warning disable CA1031 // A font iText cannot encode with is skipped; the other forms still run.
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }

        return forms;
    }

    private static int CountIn(IReadOnlyList<byte[]> chunks, byte[] needle)
    {
        var count = 0;
        foreach (var chunk in chunks)
        {
            var span = chunk.AsSpan();
            int index;
            while ((index = span.IndexOf(needle)) >= 0)
            {
                count++;
                span = span[(index + needle.Length)..];
            }
        }

        return count;
    }

    /// <summary>
    /// The byte strings the raw scan searches. Content streams (pages, form XObjects, tiling patterns) give
    /// their string operands, with each TJ array's pieces joined, so kerned words are found and drawing
    /// coordinates (a "1955.2" next to a redacted year) are not. Other streams are searched decoded, except
    /// font programs, ToUnicode maps and images, which are binary or hex codes and cannot hold readable text.
    /// Object and cross-reference streams only pack other objects, which are searched one by one. Dictionary
    /// keys are standard names and are skipped too: "Subtype" would match the word "type".
    /// </summary>
    private static List<byte[]> CollectChunks(PdfDocument document)
    {
        var chunks = new List<byte[]>();
        var skipped = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
        var content = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);

        for (var number = 1; number <= document.GetNumberOfPages(); number++)
        {
            var page = document.GetPage(number);
            for (var i = 0; i < page.GetContentStreamCount(); i++)
            {
                content.Add(page.GetContentStream(i));
            }
        }

        for (var i = 1; i < document.GetNumberOfPdfObjects(); i++)
        {
            switch (document.GetPdfObject(i))
            {
                case PdfStream form when PdfName.Form.Equals(form.GetAsName(PdfName.Subtype)) || form.GetAsNumber(PdfName.PatternType)?.IntValue() == 1:
                    content.Add(form);
                    break;
                case PdfDictionary descriptor when PdfName.FontDescriptor.Equals(descriptor.GetAsName(PdfName.Type)):
                    foreach (var key in new[] { PdfName.FontFile, PdfName.FontFile2, PdfName.FontFile3 })
                    {
                        if (descriptor.GetAsStream(key) is { } file)
                        {
                            skipped.Add(file);
                        }
                    }

                    break;
                case PdfDictionary font when PdfName.Font.Equals(font.GetAsName(PdfName.Type)) && font.GetAsStream(PdfName.ToUnicode) is { } toUnicode:
                    skipped.Add(toUnicode);
                    break;
            }
        }

        for (var i = 1; i < document.GetNumberOfPdfObjects(); i++)
        {
            var obj = document.GetPdfObject(i);
            if (obj is PdfStream stream)
            {
                if (content.Contains(stream))
                {
                    chunks.AddRange(StringOperands(Decode(stream)));
                }
                else if (!skipped.Contains(stream) && !PdfName.Image.Equals(stream.GetAsName(PdfName.Subtype))
                    && !PdfName.ObjStm.Equals(stream.GetAsName(PdfName.Type)) && !PdfName.XRef.Equals(stream.GetAsName(PdfName.Type)))
                {
                    chunks.Add(Decode(stream));
                }
            }

            if (obj is not null)
            {
                CollectStrings(obj, chunks, depth: 0);
            }
        }

        return chunks;
    }

    private static byte[] Decode(PdfStream stream)
    {
        try
        {
            return stream.GetBytes(true);
        }
#pragma warning disable CA1031 // An unsupported filter: search the bytes as stored.
        catch (Exception)
#pragma warning restore CA1031
        {
            return stream.GetBytes(false);
        }
    }

    /// <summary>Every string operand of a content stream; a TJ array's strings are also joined into one.</summary>
    private static List<byte[]> StringOperands(byte[] content)
    {
        var strings = new List<byte[]>();
        try
        {
            var tokenizer = new iText.IO.Source.PdfTokenizer(new iText.IO.Source.RandomAccessFileOrArray(new iText.IO.Source.RandomAccessSourceFactory().CreateSource(content)));
            var parser = new iText.Kernel.Pdf.Canvas.Parser.Util.PdfCanvasParser(tokenizer, new PdfResources(new PdfDictionary()));
            var operands = new List<PdfObject>();
            while (parser.Parse(operands).Count > 0)
            {
                foreach (var operand in operands)
                {
                    if (operand is PdfString s)
                    {
                        strings.Add(s.GetValueBytes());
                    }
                    else if (operand is PdfArray array)
                    {
                        using var joined = new MemoryStream();
                        for (var i = 0; i < array.Size(); i++)
                        {
                            if (array.Get(i) is PdfString piece)
                            {
                                joined.Write(piece.GetValueBytes());
                            }
                        }

                        strings.Add(joined.ToArray());
                    }
                }
            }
        }
#pragma warning disable CA1031 // A stream iText cannot tokenize (an unusual inline image) is searched whole instead.
        catch (Exception)
#pragma warning restore CA1031
        {
            strings.Add(content);
        }

        return strings;
    }


    private static void CollectStrings(PdfObject obj, List<byte[]> chunks, int depth)
    {
        if (depth > 32)
        {
            return;
        }

        switch (obj)
        {
            case PdfString s:
                chunks.Add(s.GetValueBytes());
                chunks.Add(Encoding.BigEndianUnicode.GetBytes(s.ToUnicodeString()));
                break;
            case PdfName n:
                chunks.Add(Encoding.Latin1.GetBytes(n.GetValue()));
                break;
            case PdfDictionary d:
                foreach (var key in d.KeySet())
                {
                    var value = d.Get(key, false);
                    if (value is not null && !value.IsIndirectReference())
                    {
                        CollectStrings(value, chunks, depth + 1);
                    }
                }

                break;
            case PdfArray a:
                for (var i = 0; i < a.Size(); i++)
                {
                    var item = a.Get(i, false);
                    if (item is not null && !item.IsIndirectReference())
                    {
                        CollectStrings(item, chunks, depth + 1);
                    }
                }

                break;
        }
    }

    private static List<(string Key, PdfFont Font)> CollectFonts(PdfDocument document)
    {
        var fonts = new List<(string, PdfFont)>();
        for (var i = 1; i < document.GetNumberOfPdfObjects(); i++)
        {
            if (document.GetPdfObject(i) is PdfDictionary dictionary && PdfName.Font.Equals(dictionary.GetAsName(PdfName.Type))
                && dictionary.ContainsKey(PdfName.ToUnicode))
            {
                try
                {
                    var name = dictionary.GetAsName(PdfName.BaseFont)?.GetValue() ?? i.ToString(CultureInfo.InvariantCulture);
                    fonts.Add((name, PdfFontFactory.CreateFont(dictionary)));
                }
#pragma warning disable CA1031 // A font iText cannot load is skipped.
                catch (Exception)
#pragma warning restore CA1031
                {
                }
            }
        }

        return fonts;
    }

    private static VerificationCheck HiddenContent(PdfDocument document)
    {
        var problems = new SortedSet<string>(StringComparer.Ordinal);

        if (document.GetTrailer().GetAsDictionary(PdfName.Info) is { } info)
        {
            foreach (var key in info.KeySet().Select(k => k.GetValue()).Where(k => !AllowedInfoKeys.Contains(k)))
            {
                problems.Add($"Info/{key}");
            }
        }

        foreach (var key in document.GetCatalog().GetPdfObject().KeySet().Select(k => k.GetValue()).Where(k => !AllowedCatalogKeys.Contains(k)))
        {
            problems.Add($"catalog/{key}");
        }

        for (var number = 1; number <= document.GetNumberOfPages(); number++)
        {
            foreach (var key in document.GetPage(number).GetPdfObject().KeySet().Select(k => k.GetValue()).Where(k => !AllowedPageKeys.Contains(k)))
            {
                problems.Add($"page/{key}");
            }
        }

        for (var i = 1; i < document.GetNumberOfPdfObjects(); i++)
        {
            if (document.GetPdfObject(i) is PdfDictionary dictionary)
            {
                FindForbidden(dictionary, problems, depth: 0);
            }
        }

        return problems.Count == 0
            ? new VerificationCheck("structure.hidden", "No metadata, annotations, forms, attachments, scripts or alternate text", true, "Only pages, their content and their resources are in the file.")
            : new VerificationCheck("structure.hidden", "No metadata, annotations, forms, attachments, scripts or alternate text", false, "Found: " + string.Join(", ", problems.Take(20)) + ".");
    }

    private static void FindForbidden(PdfDictionary dictionary, SortedSet<string> problems, int depth)
    {
        if (depth > 32)
        {
            return;
        }

        foreach (var key in ForbiddenKeys)
        {
            // /B is a bead list only on a page; /E is an expansion only in marked content. Pages are checked above.
            if (key is "B" or "E" && !PdfName.Page.Equals(dictionary.GetAsName(PdfName.Type)))
            {
                continue;
            }

            if (dictionary.ContainsKey(new PdfName(key)))
            {
                problems.Add(key);
            }
        }

        if (PdfName.JavaScript.Equals(dictionary.GetAsName(PdfName.S)))
        {
            problems.Add("JavaScript action");
        }

        if (PdfName.EmbeddedFile.Equals(dictionary.GetAsName(PdfName.Type)) || PdfName.Filespec.Equals(dictionary.GetAsName(PdfName.Type)))
        {
            problems.Add("embedded file");
        }

        foreach (var key in dictionary.KeySet())
        {
            if (dictionary.Get(key, false) is PdfDictionary child && !child.IsIndirectReference())
            {
                FindForbidden(child, problems, depth + 1);
            }
        }
    }

    private static VerificationCheck SingleRevision(byte[] bytes, PdfDocument document)
    {
        var eofCount = LeakCounter.Count(Encoding.Latin1.GetString(bytes), "%%EOF");
        var hasPrevious = document.GetTrailer().ContainsKey(PdfName.Prev);
        return eofCount == 1 && !hasPrevious
            ? new VerificationCheck("file.single-revision", "Written in one revision, with nothing left from earlier versions", true, "One end-of-file marker and no previous cross-reference section.")
            : new VerificationCheck("file.single-revision", "Written in one revision, with nothing left from earlier versions", false, string.Create(CultureInfo.InvariantCulture, $"{eofCount} end-of-file markers; previous section: {(hasPrevious ? "yes" : "no")}."));
    }

    private static VerificationCheck BoxesDrawn(IReadOnlyList<RedactionBox> boxes, PdfDocument document)
    {
        var missing = new SortedSet<int>();
        foreach (var group in boxes.Where(b => b.Width > 0 && b.Height > 0).GroupBy(b => b.PageNumber))
        {
            if (group.Key > document.GetNumberOfPages())
            {
                missing.Add(group.Key);
                continue;
            }

            var listener = new DarkFillListener();
            new PdfCanvasProcessor(listener).ProcessPageContent(document.GetPage(group.Key));
            if (group.Any(box => !listener.Filled.Any(f =>
                    f.X0 <= box.X0 + CoverTolerance && f.Y0 <= box.Y0 + CoverTolerance
                    && f.X1 >= box.X1 - CoverTolerance && f.Y1 >= box.Y1 - CoverTolerance)))
            {
                missing.Add(group.Key);
            }
        }

        return missing.Count == 0
            ? new VerificationCheck("boxes.drawn", "A black box is drawn over every redaction", true, string.Create(CultureInfo.InvariantCulture, $"{boxes.Count} boxes found."))
            : new VerificationCheck("boxes.drawn", "A black box is drawn over every redaction", false, $"Boxes are missing on pages {string.Join(", ", missing)}.");
    }

    private static string ExtractWithIText(PdfDocument document)
    {
        var builder = new StringBuilder();
        for (var number = 1; number <= document.GetNumberOfPages(); number++)
        {
            builder.Append(PdfTextExtractor.GetTextFromPage(document.GetPage(number), new SimpleTextExtractionStrategy()));
            builder.Append('\0');
        }

        return builder.ToString();
    }

    private static Pages ReadWithPdfPig(byte[] pdf)
    {
        using var document = PigDocument.Open(pdf, new PigParsingOptions { UseLenientParsing = true });
        var letters = new List<IReadOnlyList<Letter>>();
        var text = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            var pageLetters = page.Letters
                .Where(l => !string.IsNullOrWhiteSpace(l.Value))
                .Select(l => ToLetter(PdfPigGeometry.ToUserSpace(l.BoundingBox, page)))
                .ToList();
            letters.Add(pageLetters);
            foreach (var letter in page.Letters)
            {
                text.Append(letter.Value);
            }

            text.Append('\0');
        }

        return new Pages(letters, text.ToString());
    }

    private static Letter ToLetter(Redactor.Detection.Text.BoundingBox box) => new(box.X0, box.Y0, box.X1, box.Y1);

    private sealed record Pages(IReadOnlyList<IReadOnlyList<Letter>> Letters, string Text);

    private sealed record Letter(double X0, double Y0, double X1, double Y1)
    {
        public double CenterX => (X0 + X1) / 2;

        public double CenterY => (Y0 + Y1) / 2;
    }

    /// <summary>Collects the bounds, in user space, of paths filled with a dark colour.</summary>
    private sealed class DarkFillListener : IEventListener
    {
        public List<(double X0, double Y0, double X1, double Y1)> Filled { get; } = [];

        public void EventOccurred(IEventData data, EventType type)
        {
            if (data is not PathRenderInfo info || info.IsPathModifiesClippingPath() || (info.GetOperation() & PathRenderInfo.FILL) == 0
                || !IsDark(info.GetFillColor()))
            {
                return;
            }

            var ctm = info.GetCtm();
            foreach (var subpath in info.GetPath().GetSubpaths())
            {
                var points = subpath.GetPiecewiseLinearApproximation();
                if (points.Count == 0)
                {
                    continue;
                }

                var transformed = points.Select(p => new Vector((float)p.GetX(), (float)p.GetY(), 1).Cross(ctm)).ToList();
                Filled.Add((
                    transformed.Min(v => v.Get(Vector.I1)),
                    transformed.Min(v => v.Get(Vector.I2)),
                    transformed.Max(v => v.Get(Vector.I1)),
                    transformed.Max(v => v.Get(Vector.I2))));
            }
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_PATH];

        private static bool IsDark(Color? color)
        {
            var values = color?.GetColorValue();
            return values switch
            {
                null => false,
                { Length: 1 } => values[0] <= 0.2f,
                { Length: 3 } => values.All(v => v <= 0.2f),
                { Length: 4 } => values[3] >= 0.8f,
                _ => false,
            };
        }
    }
}
