using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>A short 311 service request: caller details, a public location and agent notes.</summary>
internal sealed class ServiceRequest311 : IDocumentTemplate
{
    public string Name => "311-service-request";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var center = ctx.Department("311 Service Center", 15, "service311");
        var agent = ctx.NewOfficial("Customer Service Supervisor");
        var caller = ctx.NewPerson();
        var (placeName, placeAddress) = ctx.Random.ArrayElement(FakeLists.PublicPlaces);
        var (type, detail) = ctx.Random.ArrayElement(
        [
            ("Graffiti", "Graffiti on the east wall of the building, about six feet wide."),
            ("Illegal dumping", "A mattress and several bags of yard waste left next to the entrance."),
            ("Streetlight out", "Two streetlights in the parking lot have been out for a week."),
            ("Pothole", "A deep pothole at the driveway entrance that cars are swerving to avoid."),
            ("Abandoned shopping cart", "Three shopping carts left on the landscaping."),
        ]);

        Layout.Page(document, center.Name, "311 Service Request", col =>
        {
            col.Field("Request number", $"SR-{ctx.Random.Number(1_000_000, 9_999_999)}");
            col.Field("Opened", ctx.FormatDate(ctx.DocumentDate));
            col.Field("Request type", type);
            col.Field("Location", $"{placeName}, {ctx.Public(placeAddress, Categories.HomeAddress, LabelTags.PublicInfo)}");
            col.Field("Channel", ctx.Pick("Phone", "Mobile app", "Web form"));

            col.Heading("Caller");
            col.Field("Name", ctx.Name(caller));
            col.Field("Callback number", ctx.Phone(caller));
            if (ctx.Random.Bool(0.6f))
            {
                col.Field("Email", ctx.Email(caller));
            }

            col.Heading("Description");
            col.Paragraph(detail);

            col.Heading("Agent notes");
            col.Paragraph(
                $"Caller {ctx.Surname(caller)} asked for an update when the work is finished and said they can be reached in the evening at " +
                $"{ctx.Phone(caller)}. The caller lives nearby at {ctx.AddressOneLine(caller)} and has reported the same problem before. " +
                $"Routed to the responsible crew by {ctx.OfficialName(agent)}.");
            col.Paragraph($"For status updates, residents may call {ctx.DeptPhone(center)} or write to {ctx.DeptEmail(center)}.");
        });
    }
}
