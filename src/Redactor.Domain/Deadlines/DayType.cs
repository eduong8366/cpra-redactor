namespace Redactor.Domain.Deadlines;

/// <summary>How a deadline rule counts its periods.</summary>
public enum DayType
{
    /// <summary>Every day counts; a deadline on a weekend or holiday moves to the next business day.</summary>
    Calendar = 0,

    /// <summary>Only weekdays that are not holidays count.</summary>
    Business = 1,
}
