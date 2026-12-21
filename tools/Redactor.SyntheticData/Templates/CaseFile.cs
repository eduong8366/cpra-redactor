using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// A multi-page investigation file: a contacts table, interview notes and an exhibit placed so that the
/// address after it starts at the bottom of one page and ends at the top of the next.
/// </summary>
internal sealed class CaseFile : IDocumentTemplate
{
    public string Name => "case-file";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var dept = ctx.Department("Code Enforcement Division, Investigations", 18, "investigations");
        var investigator = ctx.NewOfficial("Code Enforcement Officer");
        var sergeant = ctx.NewOfficial("Police Sergeant");
        var complainant = ctx.NewPerson();
        var tenant = ctx.NewPerson();
        var owner = ctx.NewPerson();
        var property = ctx.NewAddress();
        var condition = ctx.Random.ArrayElement(FakeLists.Conditions);
        var opened = ctx.DateNear(60, 120);

        Layout.Page(document, dept.Name, "Investigation Case File", col =>
        {
            col.Field("File number", $"INV-{ctx.DocumentDate.Year}-{ctx.Random.Number(100, 999)}");
            col.Field("Reference", ctx.Public(ctx.SsnShapedCaseNumber(), Categories.Ssn, LabelTags.LookAlike));
            col.Field("Opened", ctx.FormatDate(opened));
            col.Field("Subject property", ctx.Public(property.OneLine, Categories.HomeAddress, LabelTags.PublicInfo));
            col.Field("Investigator", $"{ctx.OfficialName(investigator)}, {investigator.Title}");

            col.Heading("Summary");
            col.Paragraph(
                $"This file concerns repeated reports of unsafe living conditions at the subject property, a rental unit. The tenant, " +
                $"{ctx.Name(tenant)}, reported a lack of heat and water leaks. The property owner, {ctx.Name(owner)}, disputes the reports. " +
                ctx.Filler(3));

            col.Heading("Contacts");
            // Narrow name and email columns: long names wrap (after a hyphen when there is one) and long email
            // addresses are broken mid-word, as in many real contact tables.
            col.Table(
                [("Name", 1f), ("Role", 0.9f), ("Phone", 1.2f), ("Email", 1.4f), ("Notes", 1.5f)],
                [
                    [ctx.Name(complainant, LabelTags.Table), "Complainant", ctx.Phone(complainant, LabelTags.Table), ctx.Email(complainant, LabelTags.Table), "Email contact only"],
                    [ctx.Name(tenant, LabelTags.Table), "Tenant", ctx.Phone(tenant, LabelTags.Table), ctx.Email(tenant, LabelTags.Table), "Interviewed at the unit"],
                    [ctx.Name(owner, LabelTags.Table), "Owner", ctx.Phone(owner, LabelTags.Table), ctx.Email(owner, LabelTags.Table), "Registered as an individual"],
                    [ctx.OfficialName(sergeant, LabelTags.Table), sergeant.Title, ctx.DeptPhone(dept, LabelTags.Table), ctx.OfficialEmail(sergeant, LabelTags.Table), "Standby at one visit"],
                ]);

            col.Heading("Interview notes");
            col.Paragraph(
                $"{ctx.FormatDate(opened.AddDays(3))}: Interviewed the complainant, {ctx.Name(complainant)}, by phone. {ctx.Surname(complainant)} " +
                $"lives in a neighboring unit and has heard the tenant's complaints for months. " + ctx.Filler(2));
            col.Paragraph(
                $"{ctx.FormatDate(opened.AddDays(8))}: Met with {ctx.Surname(tenant)} at the unit. The tenant showed a California driver's license, " +
                $"{ctx.License(tenant)}, and a lease dated the previous year. {ctx.Surname(tenant)} said that a doctor had advised against living " +
                $"in a cold unit because of {ctx.Label(condition, Categories.Medical)}. " + ctx.Filler(2));
            col.Paragraph(
                $"{ctx.FormatDate(opened.AddDays(15))}: Spoke with {ctx.Surname(owner)}, who said repairs had been requested from a contractor. " +
                $"{ctx.OfficialName(sergeant)} attended as a standby because of an earlier disagreement between the parties. " + ctx.Filler(3));

            col.ExhibitLeavingOneLine("Exhibit A: photographs of the unit (not reproduced in this synthetic file)");
            col.Paragraph($"Owner's mailing address for notices: {ctx.AddressTwoLines(owner)}");
            col.Paragraph(
                $"The owner's date of birth, {ctx.Dob(owner)}, and Social Security number, {ctx.Ssn(owner)}, appear on the rental registration " +
                $"form in the file because the owner registered as an individual rather than a business. " + ctx.Filler(2));

            col.Heading("Status");
            col.Paragraph(
                $"A notice of violation was issued on {ctx.FormatDate(opened.AddDays(20))}. A reinspection is scheduled. " +
                $"The tenant can be reached at {ctx.Phone(tenant)}; the complainant asked to be contacted only by email at {ctx.Email(complainant)}. " +
                ctx.Filler(2));
            col.Paragraph($"Division contact: {ctx.DeptPhone(dept)}. Investigator email: {ctx.OfficialEmail(investigator)}.");
        });
    }
}
