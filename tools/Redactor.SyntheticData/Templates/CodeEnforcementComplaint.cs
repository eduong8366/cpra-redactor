using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// A code-enforcement complaint. The complainant is confidential; the property where the violation is reported
/// is not (labeling guide), so its address is a hard negative.
/// </summary>
internal sealed class CodeEnforcementComplaint : IDocumentTemplate
{
    public string Name => "code-enforcement-complaint";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var dept = ctx.Department("Community Development, Code Enforcement Division", 11, "code.enforcement");
        var inspector = ctx.NewOfficial("Code Enforcement Officer");
        var complainant = ctx.NewPerson();
        var neighbor = ctx.NewPerson();
        var property = ctx.NewAddress();
        var issue = ctx.Pick(
            "an inoperable vehicle parked on the front lawn",
            "trash and furniture piled in the side yard",
            "a fence built higher than the permitted height",
            "an unpermitted garage conversion",
            "overgrown weeds that block the sidewalk");
        var received = ctx.DateNear(3, 20);

        Layout.Page(document, dept.Name, "Code Enforcement Complaint", col =>
        {
            col.Field("Case number", ctx.Public(ctx.ValidSsnShapedCaseNumber(), Categories.Ssn, LabelTags.LookAlike));
            col.Field("Received", ctx.FormatDate(received));
            col.Field("Property of concern", ctx.Public(property.OneLine, Categories.HomeAddress, LabelTags.PublicInfo));

            col.Heading("Complainant (confidential)");
            col.FormColumns(
                [
                    ("Name", ctx.Name(complainant, LabelTags.FormField)),
                    ("Mailing address", ctx.AddressTwoLines(complainant, LabelTags.FormField)),
                ],
                [
                    ("Phone", ctx.Phone(complainant, LabelTags.FormField)),
                    ("Email", ctx.Email(complainant, LabelTags.FormField)),
                ]);

            col.Heading("Description of the problem");
            col.Paragraph(
                $"The complainant reports {issue} at the property of concern. According to {ctx.Surname(complainant)}, " +
                $"the condition has continued for several months. The complainant also mentioned that a neighbor, {ctx.Name(neighbor)}, " +
                $"has the same concern and can be reached at {ctx.Phone(neighbor)}.");
            col.Paragraph(
                $"The complainant asked that their name not be shared with the property owner. {ctx.Surname(complainant)} prefers " +
                $"to be contacted by email.");

            col.Heading("Assignment");
            col.Paragraph(
                $"Assigned to {ctx.OfficialName(inspector)}, {inspector.Title}, {ctx.OfficialEmail(inspector)}. " +
                $"An initial inspection will be scheduled within ten business days. " + ctx.Filler(2));
            col.Paragraph($"Division contact: {ctx.DeptPhone(dept)}.");
        });
    }
}
