using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// An email thread between a resident and city staff. Staff names and work addresses are official-capacity
/// hard negatives; the resident's are sensitive.
/// </summary>
internal sealed class EmailThread : IDocumentTemplate
{
    public string Name => "email-thread";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var dept = ctx.Department("Public Works Department", 12, "public.works");
        var staff = ctx.NewOfficial(ctx.Pick("Customer Service Supervisor", "Public Works Director", "Senior Planner"));
        var resident = ctx.NewPerson();
        var child = ctx.NewPerson();
        var topic = ctx.Pick("a damaged sidewalk", "a broken streetlight", "a blocked storm drain", "a missing stop sign");
        var first = ctx.DateNear(4, 15);

        Layout.Page(document, dept.Name, "Email Correspondence", col =>
        {
            Message(col,
                from: $"{ctx.Name(resident)} <{ctx.Email(resident)}>",
                to: $"{ctx.OfficialName(staff)} <{ctx.OfficialEmail(staff)}>",
                date: ctx.FormatDate(first),
                subject: $"Request about {topic}",
                body:
                [
                    $"Hello, I am writing about {topic} near my home at {ctx.AddressOneLine(resident)}. My child, {ctx.Name(child)}, " +
                    $"walks past it every day on the way to school, and I am worried that someone will get hurt.",
                    $"Please call me at {ctx.Phone(resident)} if you need more details. Thank you, {ctx.Name(resident)}",
                ]);

            Message(col,
                from: $"{ctx.OfficialName(staff)} <{ctx.OfficialEmail(staff)}>",
                to: $"{ctx.Name(resident)} <{ctx.Email(resident)}>",
                date: ctx.FormatDate(first.AddDays(2)),
                subject: $"RE: Request about {topic}",
                body:
                [
                    $"Thank you for letting us know. A crew has been scheduled to look at the location this week. " + ctx.Filler(1),
                    $"{ctx.OfficialName(staff)}, {staff.Title}, {dept.Name}, {ctx.DeptPhone(dept)}",
                ]);

            if (ctx.Random.Bool(0.7f))
            {
                Message(col,
                    from: $"{ctx.Name(resident)} <{ctx.Email(resident)}>",
                    to: $"{ctx.OfficialName(staff)} <{ctx.OfficialEmail(staff)}>",
                    date: ctx.FormatDate(first.AddDays(5)),
                    subject: $"RE: RE: Request about {topic}",
                    body:
                    [
                        $"Thanks. The crew came by this morning. {ctx.Surname(child)} noticed the work right away.",
                    ]);
            }
        });
    }

    private static void Message(ColumnDescriptor col, string from, string to, string date, string subject, string[] body)
    {
        col.Item().BorderTop(0.5f).BorderColor(Colors.Grey.Medium).PaddingTop(6).Column(m =>
        {
            m.Spacing(2);
            m.Field("From", from);
            m.Field("To", to);
            m.Field("Sent", date);
            m.Field("Subject", subject);
            m.Item().PaddingTop(4).Column(b =>
            {
                b.Spacing(6);
                foreach (var paragraph in body)
                {
                    b.Paragraph(paragraph);
                }
            });
        });
    }
}
