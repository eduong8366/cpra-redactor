using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// Planning commission minutes. Commissioners and staff act in their official roles, and speakers who give
/// their names during public comment are part of the public record (labeling guide). A speaker's home address
/// and phone number are still sensitive.
/// </summary>
internal sealed class MeetingMinutes : IDocumentTemplate
{
    public string Name => "meeting-minutes";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var clerk = ctx.Department("Office of the City Clerk", 16, "city.clerk");
        var commissioners = Enumerable.Range(0, 5).Select(_ => ctx.NewOfficial("Planning Commissioner")).ToList();
        var planner = ctx.NewOfficial("Senior Planner");
        var speakers = Enumerable.Range(0, 2).Select(_ => ctx.NewPerson()).ToList();
        var item = ctx.Pick("a 40-unit apartment project on Mission Avenue", "a drive-through coffee shop on Arden Way", "a change to the downtown parking requirements", "a new public plaza next to the library");
        var absent = ctx.Random.Number(0, 4);

        Layout.Page(document, clerk.Name, "Planning Commission Minutes", col =>
        {
            col.Field("Meeting date", ctx.FormatDate(ctx.DocumentDate));
            col.Field("Location", $"Council Chambers, {ctx.Public(FakeLists.CityHall, Categories.HomeAddress, LabelTags.PublicInfo)}");

            col.Heading("Roll call");
            col.Table(
                [("Commissioner", 3f), ("Attendance", 1.2f)],
                commissioners.Select((c, i) => (IReadOnlyList<string>)[ctx.OfficialName(c, LabelTags.Table), i == absent ? "Absent" : "Present"]));

            col.Heading("Public hearing");
            col.Paragraph(
                $"{ctx.OfficialName(planner)}, {planner.Title}, presented the staff report on {item}. Staff recommended approval with conditions. " +
                ctx.Filler(1));

            col.Heading("Public comment");
            col.Paragraph(
                $"{ctx.Public(speakers[0].Full, Categories.PersonName, LabelTags.PublicInfo)} spoke in support of the project. " +
                $"{ctx.Public(speakers[1].Full, Categories.PersonName, LabelTags.PublicInfo)} spoke in opposition, citing traffic near their home at " +
                $"{ctx.AddressOneLine(speakers[1])}, and asked staff to call them at {ctx.Phone(speakers[1])} about a traffic study.");

            col.Heading("Action");
            var mover = commissioners[(absent + 1) % 5];
            var seconder = commissioners[(absent + 2) % 5];
            col.Paragraph(
                $"Commissioner {ctx.OfficialName(mover)} moved to approve the item as recommended; Commissioner {ctx.OfficialName(seconder)} seconded. " +
                $"The motion passed 4–0 with one commissioner absent.");

            col.Heading("Adjournment");
            col.Paragraph(
                $"The meeting adjourned at {ctx.Random.Number(7, 9)}:{ctx.Random.Number(0, 59):D2} p.m. Minutes prepared by the City Clerk. " +
                $"Copies are available from the Clerk's office at {ctx.DeptPhone(clerk)}.");
        });
    }
}
