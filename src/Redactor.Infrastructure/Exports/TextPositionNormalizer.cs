using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;

namespace Redactor.Infrastructure.Exports;

/// <summary>
/// Rewrites content streams so every text-showing operation starts with an absolute text matrix
/// (<c>Tm</c>), before pdfSweep runs. Many writers draw a line as several <c>Tj</c> operations that each
/// start where the previous one ended. When pdfSweep removes such an operation whole, it drops its advance
/// too, and the text after it slides left under the black box (the export's verification catches this).
/// With an explicit position before each operation, nothing depends on the advance of removed text.
/// Relative positioning (<c>Td</c>, <c>TD</c>, <c>T*</c>) and <c>Tm</c> become redundant and are dropped;
/// <c>'</c> and <c>"</c> become <c>Tj</c> with their spacing set explicitly. iText's own parser computes the
/// positions, so they match how iText (and pdfSweep) read the page.
/// </summary>
internal static class TextPositionNormalizer
{
    public static void NormalizeDocument(PdfDocument document)
    {
        var visited = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
        for (var number = 1; number <= document.GetNumberOfPages(); number++)
        {
            var page = document.GetPage(number);
            var resources = page.GetResources();
            var normalized = Normalize(page.GetContentBytes(), resources);
            page.GetPdfObject().Put(PdfName.Contents, new PdfStream(normalized).MakeIndirect(document));
            NormalizeForms(resources.GetPdfObject(), resources, visited);
        }
    }

    /// <summary>Form XObjects are drawn from their own content streams, which get the same treatment.</summary>
    private static void NormalizeForms(PdfDictionary resources, PdfResources inherited, HashSet<PdfObject> visited)
    {
        if (resources.GetAsDictionary(PdfName.XObject) is not { } xobjects)
        {
            return;
        }

        foreach (var name in xobjects.KeySet().ToList())
        {
            if (xobjects.GetAsStream(name) is not { } form || !PdfName.Form.Equals(form.GetAsName(PdfName.Subtype)) || !visited.Add(form))
            {
                continue;
            }

            var formResources = form.GetAsDictionary(PdfName.Resources) is { } own ? new PdfResources(own) : inherited;
            form.SetData(Normalize(form.GetBytes(), formResources));
            NormalizeForms(formResources.GetPdfObject(), formResources, visited);
        }
    }

    internal static byte[] Normalize(byte[] content, PdfResources resources)
    {
        using var buffer = new MemoryStream(content.Length + 256);
        using (var writer = new PdfOutputStream(buffer))
        {
            var processor = new RewritingProcessor(writer);
            processor.ProcessContent(content, resources);
            writer.Flush();
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Writes each operation as it is processed. A text-showing operation is processed first, so that iText's
    /// text-render event gives the matrix where its first string starts; the operation is then written after
    /// a <c>Tm</c> with that matrix. Numbers before a TJ array's first string are already part of the matrix
    /// and are dropped from the array.
    /// </summary>
    private sealed class RewritingProcessor : PdfCanvasProcessor
    {
        private static readonly HashSet<string> Positioning = new(StringComparer.Ordinal) { "Td", "TD", "T*", "Tm" };

        private readonly PdfOutputStream _writer;
        private readonly TextEvents _events;
        private bool _inText;

        public RewritingProcessor(PdfOutputStream writer)
            : this(writer, new TextEvents())
        {
        }

        private RewritingProcessor(PdfOutputStream writer, TextEvents events)
            : base(events)
        {
            _writer = writer;
            _events = events;

            // Forms are rewritten on their own; drawing one must not pull its operations into this stream.
            RegisterXObjectDoHandler(PdfName.Form, new SkipForm());
        }

        protected override void InvokeOperator(PdfLiteral @operator, IList<PdfObject> operands)
        {
            var op = @operator.ToString();
            if (op is "BT" or "ET")
            {
                _inText = op == "BT";
            }

            if (_inText && Positioning.Contains(op))
            {
                base.InvokeOperator(@operator, operands);
                return;
            }

            if (!_inText || op is not ("Tj" or "TJ" or "'" or "\""))
            {
                ContentStreamWriter.Write(_writer, operands);
                base.InvokeOperator(@operator, operands);
                return;
            }

            _events.Starts.Clear();
            base.InvokeOperator(@operator, operands);
            if (_events.Starts.Count == 0)
            {
                // Nothing was drawn (an empty string): keep the operation as it was.
                ContentStreamWriter.Write(_writer, operands);
                return;
            }

            if (op == "\"")
            {
                ContentStreamWriter.Write(_writer, "Tw", operands[0]);
                ContentStreamWriter.Write(_writer, "Tc", operands[1]);
            }

            WriteTm(_events.Starts[0]);
            if (op == "TJ" && operands[0] is PdfArray array)
            {
                var trimmed = new PdfArray();
                var started = false;
                for (var i = 0; i < array.Size(); i++)
                {
                    var item = array.Get(i);
                    started |= item is PdfString;
                    if (started)
                    {
                        trimmed.Add(item);
                    }
                }

                ContentStreamWriter.Write(_writer, "TJ", trimmed);
            }
            else
            {
                ContentStreamWriter.Write(_writer, "Tj", operands[op == "\"" ? 2 : 0]);
            }
        }

        private void WriteTm(Matrix m) =>
            ContentStreamWriter.Write(
                _writer,
                "Tm",
                new PdfNumber(m.Get(Matrix.I11)),
                new PdfNumber(m.Get(Matrix.I12)),
                new PdfNumber(m.Get(Matrix.I21)),
                new PdfNumber(m.Get(Matrix.I22)),
                new PdfNumber(m.Get(Matrix.I31)),
                new PdfNumber(m.Get(Matrix.I32)));
    }

    /// <summary>The text matrix at the start of each string drawn since the list was cleared.</summary>
    private sealed class TextEvents : IEventListener
    {
        public List<Matrix> Starts { get; } = [];

        public void EventOccurred(IEventData data, EventType type)
        {
            if (data is TextRenderInfo info)
            {
                Starts.Add(info.GetTextMatrix());
            }
        }

        public ICollection<EventType> GetSupportedEvents() => [EventType.RENDER_TEXT];
    }

    private sealed class SkipForm : IXObjectDoHandler
    {
        public void HandleXObject(PdfCanvasProcessor processor, Stack<CanvasTag> canvasTagHierarchy, PdfStream xObjectStream, PdfName xObjectName)
        {
        }
    }
}
