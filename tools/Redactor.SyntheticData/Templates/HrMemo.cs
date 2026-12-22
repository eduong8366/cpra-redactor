using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>An internal HR memo about an employee's leave, address change and payroll correction.</summary>
internal sealed class HrMemo : IDocumentTemplate
{
    public string Name => "hr-memo";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var hr = ctx.Department("Human Resources Department", 13, "human.resources");
        var manager = ctx.NewOfficial("Human Resources Manager");
        var supervisor = ctx.NewOfficial(ctx.Pick("Public Works Director", "Finance Manager", "City Clerk"));
        var employee = ctx.NewPerson();
        var condition = ctx.Random.ArrayElement(FakeLists.Conditions);
        var leaveStart = ctx.DocumentDate.AddDays(ctx.Random.Number(5, 20));

        Layout.Page(document, hr.Name, "Interoffice Memorandum", col =>
        {
            col.Field("To", "Personnel File");
            col.Field("From", $"{ctx.OfficialName(manager)}, {manager.Title}");
            col.Field("Copy", $"{ctx.OfficialName(supervisor)}, {supervisor.Title}");
            col.Field("Date", ctx.FormatDate(ctx.DocumentDate));
            col.Field("Subject", $"Leave and payroll update for {ctx.Name(employee)}");

            col.Heading("Leave of absence");
            col.Paragraph(
                $"{ctx.Name(employee)} (employee ID {ctx.Random.Number(10000, 99999)}) has requested protected leave beginning " +
                $"{ctx.FormatDate(leaveStart)}. The supporting certification states that the employee is being treated for " +
                $"{ctx.Label(condition, Categories.Medical)}. The certification itself is kept in the confidential medical file, " +
                $"separate from this personnel file.");

            col.Table(
                [("Leave type", 2f), ("Start", 1.4f), ("Expected return", 1.4f), ("Hours per week", 1.2f)],
                [
                    ["Family and medical leave", ctx.FormatDate(leaveStart), ctx.FormatDate(leaveStart.AddDays(42)), "0"],
                    ["Reduced schedule", ctx.FormatDate(leaveStart.AddDays(43)), ctx.FormatDate(leaveStart.AddDays(84)), "24"],
                ]);

            col.Heading("Change of address");
            col.Paragraph(
                $"{ctx.Surname(employee)} submitted a new home address, {ctx.AddressOneLine(employee)}, and a new personal phone number, " +
                $"{ctx.Phone(employee)}. Payroll and benefits records were updated on the same day.");

            col.Heading("Payroll correction");
            col.Paragraph(
                $"The Social Security number in the payroll system had two digits transposed. It was corrected to {ctx.Ssn(employee)} " +
                $"after the employee presented the original card. The date of birth on file, {ctx.Dob(employee)}, was confirmed at the same time. " +
                ctx.Filler(1));

            col.Paragraph($"Questions about this memo may be directed to Human Resources at {ctx.DeptPhone(hr)}.");
        });
    }
}
