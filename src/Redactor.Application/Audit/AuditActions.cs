namespace Redactor.Application.Audit;

/// <summary>Action names written to the audit log. Names are stable: reports and filters depend on them.</summary>
public static class AuditActions
{
    public const string LoginSucceeded = "auth.login";
    public const string LoginFailed = "auth.login_failed";
    public const string Logout = "auth.logout";
    public const string RequestCreated = "request.create";
    public const string RequestUpdated = "request.update";
    public const string RequestExtended = "request.extend";
    public const string HolidayAdded = "holiday.add";
    public const string HolidayRemoved = "holiday.remove";
    public const string DocumentUploaded = "document.upload";
    public const string DocumentExtracted = "document.extract";
    public const string DocumentDetected = "document.detect";
    public const string DocumentProcessingFailed = "document.process_failed";
    public const string DocumentReprocessed = "document.reprocess";
    public const string DocumentDeleted = "document.delete";
    public const string DocumentPurged = "document.purge";
    public const string SuggestionDecided = "suggestion.decide";
    public const string SuggestionAcceptedAll = "suggestion.accept_all";
    public const string SuggestionAddedManually = "suggestion.add_manual";
    public const string SuggestionRemovedManually = "suggestion.remove_manual";
    public const string DocumentSubmitted = "document.submit";
    public const string DocumentApproved = "document.approve";
    public const string DocumentReturned = "document.return";
    public const string ExportCreated = "export.create";
    public const string ExportDownloaded = "export.download";
}

/// <summary>The actor role recorded for work done by the background worker rather than a signed-in user.</summary>
public static class AuditActors
{
    public const string System = "System";
}

public static class AuditEntityTypes
{
    public const string User = "User";
    public const string RecordsRequest = "RecordsRequest";
    public const string Holiday = "Holiday";
    public const string Document = "Document";
    public const string Suggestion = "Suggestion";
    public const string Export = "Export";
}
