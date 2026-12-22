using iText.Kernel.Pdf;

namespace Redactor.Infrastructure.Exports;

/// <summary>Writes parsed content-stream operations (operands, then the operator) back out as bytes.</summary>
internal static class ContentStreamWriter
{
    private static readonly byte[] Space = [(byte)' '];
    private static readonly byte[] NewLine = [(byte)'\n'];

    /// <summary><paramref name="operation"/> holds the operands followed by the operator, as PdfCanvasParser gives them.</summary>
    public static void Write(PdfOutputStream writer, IList<PdfObject> operation)
    {
        if (operation.Count == 2 && operation[1].ToString() == "EI" && operation[0] is PdfStream inlineImage)
        {
            WriteInlineImage(writer, inlineImage);
            return;
        }

        for (var i = 0; i < operation.Count - 1; i++)
        {
            writer.Write(operation[i]);
            writer.Write(Space);
        }

        writer.Write(operation[^1]);
        writer.Write(NewLine);
    }

    public static void Write(PdfOutputStream writer, string op, params PdfObject[] operands)
    {
        var operation = new List<PdfObject>(operands) { new PdfLiteral(op) };
        Write(writer, operation);
    }

    private static void WriteInlineImage(PdfOutputStream writer, PdfStream image)
    {
        writer.WriteString("BI\n");
        foreach (var key in image.KeySet())
        {
            writer.Write(key);
            writer.Write(Space);
            writer.Write(image.Get(key, false));
            writer.Write(NewLine);
        }

        writer.WriteString("ID\n");
        writer.Write(image.GetBytes(false));
        writer.WriteString("\nEI\n");
    }
}
