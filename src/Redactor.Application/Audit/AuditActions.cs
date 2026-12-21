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
}

public static class AuditEntityTypes
{
    public const string User = "User";
    public const string RecordsRequest = "RecordsRequest";
    public const string Holiday = "Holiday";
}
