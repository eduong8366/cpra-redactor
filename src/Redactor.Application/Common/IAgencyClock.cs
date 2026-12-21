namespace Redactor.Application.Common;

/// <summary>Current time, plus "today" in the agency's time zone (dates on requests are local dates).</summary>
public interface IAgencyClock
{
    DateTime UtcNow { get; }

    DateOnly Today { get; }
}
