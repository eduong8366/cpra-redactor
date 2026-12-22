using iText.IO.Source;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser.Util;

namespace Redactor.Infrastructure.Exports;

/// <summary>
/// Rebuilds a PDF from its pages' content and resources only. Everything else that can hide text is left
/// behind: the Info dictionary and XMP metadata, annotations, form fields, outlines, named destinations,
/// embedded files, JavaScript and other actions, optional-content layers, the structure tree with its
/// ActualText and Alt entries, page-piece dictionaries, thumbnails and article threads. Marked-content
/// operators are dropped from every content stream, because their property lists can carry ActualText too.
/// The result is written in full, as one revision.
/// </summary>
internal static class PdfSanitizer
{
    /// <summary>Page keys copied to the rebuilt page. Resources and Contents are rebuilt, not copied.</summary>
    private static readonly PdfName[] KeptPageKeys = [PdfName.MediaBox, PdfName.CropBox, PdfName.Rotate, PdfName.UserUnit];

    /// <summary>Keys removed from every dictionary and stream reachable from a page's resources.</summary>
    private static readonly PdfName[] RemovedKeys =
    [
        PdfName.Metadata, PdfName.PieceInfo, PdfName.OC, PdfName.OPI, PdfName.StructParent, PdfName.StructParents,
        PdfName.ActualText, PdfName.Alt, PdfName.E, PdfName.AF, PdfName.LastModified, PdfName.Thumb, PdfName.Ref,
        PdfName.Name, PdfName.AA, PdfName.A, PdfName.JS, PdfName.Lang,
    ];

    /// <summary>Marked-content operators: their properties can hold ActualText, Alt or a layer reference.</summary>
    private static readonly HashSet<string> MarkedContentOperators = new(StringComparer.Ordinal) { "BDC", "BMC", "EMC", "MP", "DP" };

    public static byte[] Sanitize(byte[] pdf)
    {
        using var output = new MemoryStream();
        using (var source = new PdfDocument(new PdfReader(new MemoryStream(pdf))))
        using (var target = new PdfDocument(new PdfWriter(output, new WriterProperties().SetFullCompressionMode(true))))
        {
            var cleaned = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
            for (var number = 1; number <= source.GetNumberOfPages(); number++)
            {
                var page = source.GetPage(number);
                var resources = page.GetResources().GetPdfObject();
                Clean(resources, cleaned);

                var rebuilt = target.AddNewPage(new iText.Kernel.Geom.PageSize(page.GetMediaBox()));
                var dictionary = rebuilt.GetPdfObject();
                foreach (var key in KeptPageKeys)
                {
                    // Inherited values (Rotate, MediaBox, CropBox from the page tree) come through PdfPage's getters.
                    var value = key.Equals(PdfName.Rotate) ? new PdfNumber(page.GetRotation())
                        : key.Equals(PdfName.MediaBox) ? new PdfArray(page.GetMediaBox())
                        : key.Equals(PdfName.CropBox) ? new PdfArray(page.GetCropBox())
                        : page.GetPdfObject().Get(key);
                    if (value is not null)
                    {
                        dictionary.Put(key, value.IsIndirect() ? value.CopyTo(target) : value.Clone());
                    }
                }

                dictionary.Put(PdfName.Resources, resources.CopyTo(target));
                var content = new PdfStream(StripMarkedContent(page.GetContentBytes(), page.GetResources().GetPdfObject()));
                content.SetCompressionLevel(CompressionConstants.DEFAULT_COMPRESSION);
                dictionary.Put(PdfName.Contents, content.MakeIndirect(target));
            }
        }

        return output.ToArray();
    }

    /// <summary>
    /// Removes hiding places from a resource tree in place (in the source, which is never written), so the
    /// copy into the new file carries only what draws the page.
    /// </summary>
    private static void Clean(PdfObject? obj, HashSet<PdfObject> cleaned)
    {
        if (obj is null)
        {
            return;
        }

        if (obj.IsIndirectReference())
        {
            obj = ((PdfIndirectReference)obj).GetRefersTo();
            if (obj is null)
            {
                return;
            }
        }

        if (!cleaned.Add(obj))
        {
            return;
        }

        switch (obj)
        {
            case PdfStream stream:
                CleanDictionary(stream, cleaned);
                if (IsContentStream(stream))
                {
                    var resources = stream.GetAsDictionary(PdfName.Resources) ?? new PdfDictionary();
                    stream.SetData(StripMarkedContent(stream.GetBytes(), resources));
                }

                break;
            case PdfDictionary dictionary:
                CleanDictionary(dictionary, cleaned);
                break;
            case PdfArray array:
                for (var i = 0; i < array.Size(); i++)
                {
                    Clean(array.Get(i, false), cleaned);
                }

                break;
        }
    }

    private static void CleanDictionary(PdfDictionary dictionary, HashSet<PdfObject> cleaned)
    {
        foreach (var key in RemovedKeys)
        {
            dictionary.Remove(key);
        }

        // Property lists exist only for marked content, which is removed from every content stream.
        dictionary.Remove(PdfName.Properties);

        foreach (var key in dictionary.KeySet().ToList())
        {
            Clean(dictionary.Get(key, false), cleaned);
        }
    }

    /// <summary>Form XObjects and tiling patterns are drawn from content streams of their own.</summary>
    private static bool IsContentStream(PdfStream stream) =>
        PdfName.Form.Equals(stream.GetAsName(PdfName.Subtype)) || stream.GetAsNumber(PdfName.PatternType)?.IntValue() == 1;

    /// <summary>Rewrites a content stream without its marked-content operators. Everything else is kept as parsed.</summary>
    internal static byte[] StripMarkedContent(byte[] content, PdfDictionary resources)
    {
        var tokenizer = new PdfTokenizer(new RandomAccessFileOrArray(new RandomAccessSourceFactory().CreateSource(content)));
        var parser = new PdfCanvasParser(tokenizer, new PdfResources(resources));
        using var buffer = new MemoryStream(content.Length);
        using (var writer = new PdfOutputStream(buffer))
        {
            var operands = new List<PdfObject>();
            while (parser.Parse(operands).Count > 0)
            {
                var op = operands[^1].ToString() ?? string.Empty;
                if (MarkedContentOperators.Contains(op))
                {
                    continue;
                }

                ContentStreamWriter.Write(writer, operands);
            }

            writer.Flush();
        }

        return buffer.ToArray();
    }
}
