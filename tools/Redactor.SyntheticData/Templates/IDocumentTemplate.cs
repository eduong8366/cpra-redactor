using QuestPDF.Infrastructure;
using Redactor.SyntheticData.Generation;

namespace Redactor.SyntheticData.Templates;

/// <summary>
/// One kind of synthetic record. <see cref="Compose"/> lays the document out and labels each value as it is
/// written, through <see cref="DocContext.Label"/> and <see cref="DocContext.Public"/>.
/// </summary>
internal interface IDocumentTemplate
{
    /// <summary>Stable kebab-case name, recorded in the manifest.</summary>
    string Name { get; }

    void Compose(IDocumentContainer document, DocContext ctx);
}

internal static class TemplateCatalog
{
    public static IReadOnlyList<IDocumentTemplate> All { get; } =
    [
        new IncidentReport(),
        new CodeEnforcementComplaint(),
        new EmailThread(),
        new HrMemo(),
        new PermitApplication(),
        new ServiceRequest311(),
        new MeetingMinutes(),
        new MedicalAccommodationLetter(),
        new Invoice(),
        new CaseFile(),
    ];
}
