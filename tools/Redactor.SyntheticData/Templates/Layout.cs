using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// The page frame shared by every template: US Letter, a city header, and a footer that marks every page as a
/// synthetic test document. Heights are fixed so the space left on a page can be computed.
/// </summary>
internal static class Layout
{
    public const string Notice = "SYNTHETIC TEST DOCUMENT. Every name, number and address in it is made up.";

    public const float Margin = 54;
    public const float HeaderHeight = 40;
    public const float FooterHeight = 18;
    public const float ContentPadding = 10;
    public const float Spacing = 8;
    public const float FontSize = 10;
    public const float LineHeight = 1.4f;

    /// <summary>Height available to the content column on each page.</summary>
    public const float ContentHeight = 792 - (2 * Margin) - HeaderHeight - FooterHeight - (2 * ContentPadding);

    public static void Page(IDocumentContainer document, string department, string title, Action<ColumnDescriptor> body)
    {
        document.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(Margin);
            page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(FontSize).LineHeight(LineHeight));

            page.Header().Height(HeaderHeight).BorderBottom(1).Row(row =>
            {
                row.RelativeItem().Column(col =>
                {
                    col.Item().Text(FakeLists.CityName).Bold().FontSize(13);
                    col.Item().Text(department).FontSize(9);
                });
                row.AutoItem().AlignBottom().PaddingBottom(4).Text(title).FontSize(9);
            });

            page.Content().PaddingVertical(ContentPadding).Column(col =>
            {
                col.Spacing(Spacing);
                col.Item().Text(title).Bold().FontSize(15);
                body(col);
            });

            page.Footer().Height(FooterHeight).AlignBottom().Row(row =>
            {
                row.RelativeItem().Text(Notice).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                row.AutoItem().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7.5f));
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" of ");
                    t.TotalPages();
                });
            });
        });
    }

    public static void Heading(this ColumnDescriptor col, string text) =>
        col.Item().PaddingTop(4).Text(text).Bold().FontSize(11.5f);

    public static void Paragraph(this ColumnDescriptor col, string text) => col.Item().Text(text);

    /// <summary>"Label: value" on one line, or wrapping under the label for long values.</summary>
    public static void Field(this ColumnDescriptor col, string label, string value) =>
        col.Item().Text(t =>
        {
            t.Span(label + ": ").Bold();
            t.Span(value);
        });

    /// <summary>A form with two columns of label/value pairs, as on a permit or intake form.</summary>
    public static void FormColumns(this ColumnDescriptor col, IReadOnlyList<(string Label, string Value)> left, IReadOnlyList<(string Label, string Value)> right) =>
        col.Item().Row(row =>
        {
            row.Spacing(24);
            row.RelativeItem().Element(c => FormColumn(c, left));
            row.RelativeItem().Element(c => FormColumn(c, right));
        });

    public static void Table(this ColumnDescriptor col, IReadOnlyList<(string Header, float Width)> columns, IEnumerable<IReadOnlyList<string>> rows) =>
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                foreach (var (_, width) in columns)
                {
                    c.RelativeColumn(width);
                }
            });

            table.Header(h =>
            {
                foreach (var (header, _) in columns)
                {
                    h.Cell().Background(Colors.Grey.Lighten3).Border(0.5f).Padding(4).Text(header).Bold().FontSize(9);
                }
            });

            foreach (var row in rows)
            {
                foreach (var cell in row)
                {
                    table.Cell().Border(0.5f).Padding(4).Text(cell).FontSize(9);
                }
            }
        });

    /// <summary>
    /// Starts a new page with a fixed-height exhibit box that leaves room for about one line of text, so the
    /// next paragraph breaks across the page boundary.
    /// </summary>
    public static void ExhibitLeavingOneLine(this ColumnDescriptor col, string caption)
    {
        col.Item().PageBreak();
        col.Item()
            .Height(ContentHeight - Spacing - (1.5f * FontSize * LineHeight))
            .Border(1)
            .Background(Colors.Grey.Lighten4)
            .AlignCenter()
            .AlignMiddle()
            .Text(caption)
            ;
    }

    private static void FormColumn(IContainer container, IReadOnlyList<(string Label, string Value)> fields) =>
        container.Column(c =>
        {
            c.Spacing(6);
            foreach (var (label, value) in fields)
            {
                c.Item().Column(field =>
                {
                    field.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken2);
                    field.Item().BorderBottom(0.5f).PaddingBottom(2).Text(value);
                });
            }
        });
}
