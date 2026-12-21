using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>A police incident report: a parties table, a narrative and a report number shaped like an SSN.</summary>
internal sealed class IncidentReport : IDocumentTemplate
{
    public string Name => "incident-report";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var records = ctx.Department("Police Department, Records Unit", 10, "police.records");
        var officer = ctx.NewOfficial("Police Officer");
        var victim = ctx.NewPerson();
        var witness = ctx.NewPerson();
        var secondWitness = ctx.Random.Bool(0.4f) ? ctx.NewPerson() : null;
        var (placeName, placeAddress) = ctx.Random.ArrayElement(FakeLists.PublicPlaces);
        var incident = ctx.Pick("a vehicle break-in", "a stolen bicycle", "damage to a parked car", "a lost wallet", "a dispute over a parking space");
        var occurred = ctx.DateNear(1, 6);

        Layout.Page(document, records.Name, "Incident Report", col =>
        {
            col.Field("Report number", ctx.Public(ctx.SsnShapedCaseNumber(), Categories.Ssn, LabelTags.LookAlike));
            col.Field("Date of incident", $"{ctx.FormatDate(occurred)} at {ctx.Random.Number(1, 12)}:{ctx.Random.Number(0, 59):D2} {ctx.Pick("a.m.", "p.m.")}");
            col.Field("Location", $"{placeName}, {ctx.Public(placeAddress, Categories.HomeAddress, LabelTags.PublicInfo)}");
            col.Field("Reporting officer", $"{ctx.OfficialName(officer)}, badge {ctx.Random.Number(1000, 9999)}");

            col.Heading("Involved parties");
            col.Table(
                [("Role", 1.1f), ("Name", 1.6f), ("Date of birth", 1.3f), ("Phone", 1.5f), ("Address", 2.4f)],
                [
                    ["Victim", ctx.Name(victim, LabelTags.Table), ctx.Dob(victim, LabelTags.Table), ctx.Phone(victim, LabelTags.Table), ctx.AddressOneLine(victim, LabelTags.Table)],
                    ["Witness", ctx.Name(witness, LabelTags.Table), ctx.Dob(witness, LabelTags.Table), ctx.Phone(witness, LabelTags.Table), ctx.AddressOneLine(witness, LabelTags.Table)],
                    .. secondWitness is null
                        ? Array.Empty<IReadOnlyList<string>>()
                        : [["Witness", ctx.Name(secondWitness, LabelTags.Table), ctx.Dob(secondWitness, LabelTags.Table), ctx.Phone(secondWitness, LabelTags.Table), ctx.AddressOneLine(secondWitness, LabelTags.Table)]],
                ]);

            col.Heading("Narrative");
            col.Paragraph(
                $"On {ctx.FormatDate(occurred)}, {ctx.OfficialName(officer)} responded to {placeName} regarding {incident}. " +
                $"The victim, {ctx.Name(victim)}, reported the incident in person and identified themself with California driver's license {ctx.License(victim)}. " +
                $"{ctx.Surname(victim)} said the property had been left unattended for about twenty minutes. " +
                $"The witness, {ctx.Name(witness)}, saw an unknown person leave the area on foot and agreed to be contacted at {ctx.Phone(witness)} or {ctx.Email(witness)}.");
            col.Paragraph(
                $"{ctx.Surname(witness)} could not describe the person in detail. No suspect was identified. " +
                $"{ctx.Surname(victim)} was given the report number and information on how to request a copy. " +
                (secondWitness is null ? string.Empty : $"A second witness, {ctx.Name(secondWitness)}, declined to give a statement. ") +
                ctx.Filler(2));

            col.Heading("Disposition");
            col.Paragraph(
                $"Suspended pending further information. Copies of this report may be requested from the Records Unit at " +
                $"{ctx.DeptPhone(records)} or {ctx.DeptEmail(records)}.");
        });
    }
}
