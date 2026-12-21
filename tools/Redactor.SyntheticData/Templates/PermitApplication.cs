using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// A building permit application laid out as a two-column form. The project site is public (labeling guide);
/// the applicant's contact details and card number are not.
/// </summary>
internal sealed class PermitApplication : IDocumentTemplate
{
    public string Name => "permit-application";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var dept = ctx.Department("Community Development, Building Division", 14, "building.permits");
        var inspector = ctx.NewOfficial("Building Inspector");
        var applicant = ctx.NewPerson();
        var site = ctx.NewAddress();
        var work = ctx.Pick("Replace the roof on a single-family home", "Install rooftop solar panels", "Build a detached accessory dwelling unit", "Remodel a kitchen and add a window", "Replace a water heater");
        var valuation = ctx.Random.Number(4, 180) * 500;

        Layout.Page(document, dept.Name, "Building Permit Application", col =>
        {
            col.Field("Permit number", $"BP-{ctx.DocumentDate.Year}-{ctx.Random.Number(10000, 99999)}");
            col.Field("Application date", ctx.FormatDate(ctx.DocumentDate));

            col.Heading("Project");
            col.FormColumns(
                [
                    ("Project address", ctx.Public(site.OneLine, Categories.HomeAddress, LabelTags.PublicInfo, LabelTags.FormField)),
                    ("Description of work", work),
                ],
                [
                    ("Valuation", $"${valuation:N0}"),
                    ("Assessor's parcel number", $"{ctx.Random.Number(100, 999)}-{ctx.Random.Number(1000, 9999)}-{ctx.Random.Number(100, 999)}"),
                ]);

            col.Heading("Applicant");
            col.FormColumns(
                [
                    ("Applicant name", ctx.Name(applicant, LabelTags.FormField)),
                    ("Mailing address", ctx.AddressTwoLines(applicant, LabelTags.FormField)),
                    ("Driver's license", ctx.License(applicant, LabelTags.FormField)),
                ],
                [
                    ("Daytime phone", ctx.Phone(applicant, LabelTags.FormField)),
                    ("Email", ctx.Email(applicant, LabelTags.FormField)),
                    ("Relationship to property", ctx.Pick("Owner", "Owner-builder", "Authorized agent")),
                ]);

            col.Heading("Payment");
            col.FormColumns(
                [
                    ("Card number", ctx.Label(ctx.NewCardNumber(), Categories.FinancialAccount, LabelTags.FormField)),
                    ("Name on card", ctx.Name(applicant, LabelTags.FormField)),
                ],
                [
                    ("Expiration", $"{ctx.Random.Number(1, 12):D2}/{ctx.Random.Number(27, 31)}"),
                    ("Plan check fee", $"${valuation / 100:N0}.00"),
                ]);

            col.Heading("Declaration");
            col.Paragraph(
                $"I certify that I have read this application and that the information above is correct. I agree to comply with " +
                $"all city ordinances and state laws relating to building construction. Signed: {ctx.Name(applicant)}.");

            col.Heading("For office use");
            col.Paragraph($"Plan review assigned to {ctx.OfficialName(inspector)}, {inspector.Title}. Building Division: {ctx.DeptPhone(dept)}.");
        });
    }
}
