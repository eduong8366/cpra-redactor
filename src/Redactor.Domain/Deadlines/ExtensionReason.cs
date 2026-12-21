namespace Redactor.Domain.Deadlines;

/// <summary>The "unusual circumstances" of Gov. Code §7922.535(c) that allow an extension.</summary>
public enum ExtensionReason
{
    /// <summary>Records must be searched for and collected at field facilities or other separate establishments.</summary>
    FieldFacilities = 0,

    /// <summary>A voluminous amount of separate and distinct records must be searched for, collected and examined.</summary>
    VoluminousRecords = 1,

    /// <summary>Consultation with another agency, or among components of this agency, with a substantial interest.</summary>
    Consultation = 2,

    /// <summary>Data must be compiled, or a program or report written, to extract the records.</summary>
    DataCompilation = 3,

    /// <summary>A state of emergency affects the agency's ability to respond (added by SB 1034).</summary>
    StateOfEmergency = 4,
}
