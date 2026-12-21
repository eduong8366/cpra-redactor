namespace Redactor.Domain.Deadlines;

/// <summary>
/// Deadlines for one request under one rule.
/// <see cref="DueIfExtended"/> is the deadline after a full extension, whether or not one has been granted.
/// </summary>
public sealed record DeadlineDates(int RuleId, DateOnly DeterminationDue, DateOnly DueIfExtended);

/// <summary>
/// Computes CPRA determination deadlines. Pure: the caller supplies the rules and the holidays.
/// The counting rules are explained in ADR 0005.
/// </summary>
public static class DeadlineCalculator
{
    /// <summary>The rule in force on the received date, or null when no rule had started yet.</summary>
    public static DeadlineRule? SelectRule(IEnumerable<DeadlineRule> rules, DateOnly receivedDate)
    {
        ArgumentNullException.ThrowIfNull(rules);

        DeadlineRule? selected = null;
        foreach (var rule in rules)
        {
            if (rule.EffectiveFrom <= receivedDate && (selected is null || rule.EffectiveFrom > selected.EffectiveFrom))
            {
                selected = rule;
            }
        }

        return selected;
    }

    public static DeadlineDates Calculate(DeadlineRule rule, DateOnly receivedDate, BusinessCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(calendar);

        if (receivedDate < rule.EffectiveFrom)
        {
            throw new ArgumentOutOfRangeException(
                nameof(receivedDate),
                $"Rule {rule.Code} starts on {rule.EffectiveFrom:yyyy-MM-dd}, after the received date {receivedDate:yyyy-MM-dd}.");
        }

        return new DeadlineDates(
            rule.Id,
            Count(rule, receivedDate, rule.InitialDays, calendar),
            Count(rule, receivedDate, rule.InitialDays + rule.ExtensionDays, calendar));
    }

    /// <summary>Calculates with the rule in force on the received date.</summary>
    public static DeadlineDates? Calculate(IEnumerable<DeadlineRule> rules, DateOnly receivedDate, BusinessCalendar calendar) =>
        SelectRule(rules, receivedDate) is { } rule ? Calculate(rule, receivedDate, calendar) : null;

    // Day 0 is the received date and is never counted.
    private static DateOnly Count(DeadlineRule rule, DateOnly receivedDate, int days, BusinessCalendar calendar) =>
        rule.DayType switch
        {
            DayType.Business => calendar.AddBusinessDays(receivedDate, days),
            DayType.Calendar when rule.RollForwardToBusinessDay => calendar.OnOrNextBusinessDay(receivedDate.AddDays(days)),
            DayType.Calendar => receivedDate.AddDays(days),
            _ => throw new InvalidOperationException($"Unknown day type {rule.DayType}."),
        };
}
