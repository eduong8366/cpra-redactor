using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Redactor.Detection;
using Redactor.Detection.Evaluation;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// A health care provider's letter supporting an employee's accommodation request. The provider's name and
/// clinic phone are sensitive here: they reveal that the employee is under that provider's care.
/// </summary>
internal sealed class MedicalAccommodationLetter : IDocumentTemplate
{
    public string Name => "medical-accommodation-letter";

    public void Compose(IDocumentContainer document, DocContext ctx)
    {
        var hr = ctx.Department("Human Resources Department", 13, "human.resources");
        var hrManager = ctx.NewOfficial("Human Resources Manager");
        var employee = ctx.NewPerson();
        var physician = ctx.NewPerson(hard: false);
        var condition = ctx.Random.ArrayElement(FakeLists.Conditions);
        var medication = ctx.Random.ArrayElement(FakeLists.Medications);
        var accommodation = ctx.Pick(
            "a sit-stand workstation and a short break every two hours",
            "a modified schedule that starts at 10 a.m.",
            "permission to work from home two days per week",
            "no lifting of more than 20 pounds for twelve weeks");

        Layout.Page(document, hr.Name, "Accommodation Request: Provider Letter", col =>
        {
            col.Item().Text(t =>
            {
                t.Line($"Dr. {ctx.Name(physician)}");
                t.Line(ctx.Pick("Valley Family Medicine", "Riverside Internal Medicine", "Cedar Grove Neurology Associates", "Oak Valley Health Clinic"));
                t.Span($"Office phone {ctx.Label(physician.Phone, Categories.Phone)}");
            });
            col.Field("Date", ctx.FormatDate(ctx.DocumentDate));
            col.Field("To", $"{ctx.OfficialName(hrManager)}, {hrManager.Title}, {FakeLists.CityName}");
            col.Field("Re", $"{ctx.Name(employee)}, date of birth {ctx.Dob(employee)}");

            col.Paragraph($"Dear {ctx.OfficialName(hrManager)}:");
            col.Paragraph(
                $"I am writing at the request of my patient, {ctx.Name(employee)}, who has been under my care since " +
                $"{ctx.FormatDate(ctx.DateNear(200, 900))}. {ctx.Surname(employee)} has been diagnosed with {ctx.Label(condition, Categories.Medical)} " +
                $"and currently takes {ctx.Label(medication, Categories.Medical)}.");
            col.Paragraph(
                $"In my opinion the following accommodation would allow {ctx.Surname(employee)} to perform the essential functions of the job: " +
                $"{accommodation}. I expect the need to last at least six months, after which I will reassess.");
            col.Paragraph(
                $"Please contact my office if you need more information. The patient has signed an authorization allowing me to share " +
                $"the information in this letter with the employer.");
            col.Paragraph($"Sincerely,\nDr. {ctx.Name(physician)}");

            col.Heading("Received by Human Resources");
            col.Paragraph($"Logged and filed in the confidential medical file. Human Resources: {ctx.DeptPhone(hr)}.");
        });
    }
}
