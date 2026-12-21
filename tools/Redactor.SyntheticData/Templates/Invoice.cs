using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// A city invoice to a resident for weed or debris abatement, with a line-item table and the resident's bank
/// details for automatic payment.
/// </summary>
internal sealed class Invoice : IDocumentTemplate
{
    public string Name => "invoice";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var finance = ctx.Department("Finance Department, Accounts Receivable", 17, "accounts.receivable");
        var manager = ctx.NewOfficial("Finance Manager");
        var customer = ctx.NewPerson();
        var lines = new List<(string Item, int Qty, decimal Rate)>
        {
            ("Site inspection", 1, 145.00m),
            (ctx.Pick("Weed abatement, per hour", "Debris removal, per hour", "Board-up service, per hour"), ctx.Random.Number(2, 8), 92.50m),
            ("Disposal fee, per load", ctx.Random.Number(1, 3), 68.00m),
            ("Administrative fee", 1, 55.00m),
        };
        var total = lines.Sum(l => l.Qty * l.Rate);

        Layout.Page(document, finance.Name, "Invoice", col =>
        {
            col.FormColumns(
                [
                    ("Bill to", ctx.Name(customer, LabelTags.FormField)),
                    ("Billing address", ctx.AddressTwoLines(customer, LabelTags.FormField)),
                ],
                [
                    ("Invoice number", $"INV-{ctx.DocumentDate.Year}-{ctx.Random.Number(1000, 9999)}"),
                    ("Invoice date", ctx.FormatDate(ctx.DocumentDate)),
                    ("Customer account", $"AR-{ctx.Random.Number(100000, 999999)}"),
                ]);

            col.Heading("Charges");
            col.Table(
                [("Description", 3.5f), ("Quantity", 1f), ("Rate", 1.2f), ("Amount", 1.2f)],
                lines.Select(l => (IReadOnlyList<string>)[l.Item, l.Qty.ToString(System.Globalization.CultureInfo.InvariantCulture), Money(l.Rate), Money(l.Qty * l.Rate)])
                    .Append(["Total due", string.Empty, string.Empty, Money(total)]));

            col.Heading("Automatic payment");
            col.Paragraph(
                $"The customer enrolled in automatic payment on {ctx.FormatDate(ctx.DateNear(30, 200))}. The amount due will be withdrawn " +
                $"from the account below on the due date unless the customer cancels at least five days before.");
            col.Table(
                [("Account holder", 2f), ("Routing number", 1.5f), ("Account number", 1.8f), ("Type", 1f)],
                [[ctx.Name(customer, LabelTags.Table), ctx.Label(ctx.NewRoutingNumber(), Categories.FinancialAccount, LabelTags.Table), ctx.Label(ctx.NewAccountNumber(), Categories.FinancialAccount, LabelTags.Table), ctx.Pick("Checking", "Savings")]]);

            col.Heading("Remit to");
            col.Paragraph(
                $"{FakeLists.CityName}, Finance Department, {ctx.Public(FakeLists.CityHall, Categories.HomeAddress, LabelTags.PublicInfo)}. " +
                $"Questions: {ctx.DeptPhone(finance)} or {ctx.DeptEmail(finance)}. Approved by {ctx.OfficialName(manager)}, {manager.Title}.");
        });
    }

    private static string Money(decimal amount) => amount.ToString("$#,##0.00", System.Globalization.CultureInfo.InvariantCulture);
}
