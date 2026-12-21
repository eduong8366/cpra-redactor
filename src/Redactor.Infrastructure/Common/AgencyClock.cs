using Redactor.Application.Common;

namespace Redactor.Infrastructure.Common;

public sealed class AgencyClock(TimeProvider timeProvider, TimeZoneInfo agencyTimeZone) : IAgencyClock
{
    public DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, agencyTimeZone));
}
