namespace Redactor.Domain.Deadlines;

/// <summary>
/// The statutory response periods in force from <see cref="EffectiveFrom"/> until the next rule starts.
/// Rules are added by migration, with an ADR, when the statute changes (see ADR 0005).
/// </summary>
public sealed class DeadlineRule
{
    public const int CodeMaxLength = 32;
    public const int CitationMaxLength = 200;
    public const int NotesMaxLength = 1000;

    public const string CalendarDaysCode = "CPRA-CALENDAR";
    public const string BusinessDaysCode = "CPRA-AB1821";

    private DeadlineRule()
    {
    }

    public DeadlineRule(
        int id,
        string code,
        DateOnly effectiveFrom,
        int initialDays,
        int extensionDays,
        DayType dayType,
        bool rollForwardToBusinessDay,
        string citation,
        string? notes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(citation);
        ArgumentOutOfRangeException.ThrowIfLessThan(initialDays, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(extensionDays);
        if (!Enum.IsDefined(dayType))
        {
            throw new ArgumentOutOfRangeException(nameof(dayType));
        }

        Id = id;
        Code = code;
        EffectiveFrom = effectiveFrom;
        InitialDays = initialDays;
        ExtensionDays = extensionDays;
        DayType = dayType;
        RollForwardToBusinessDay = rollForwardToBusinessDay;
        Citation = citation;
        Notes = notes;
    }

    /// <summary>The rules in force since the application's earliest received date (see ADR 0005).</summary>
    public static IReadOnlyList<DeadlineRule> Statutory { get; } =
    [
        new(
            1,
            CalendarDaysCode,
            new DateOnly(2000, 1, 1),
            initialDays: 10,
            extensionDays: 14,
            DayType.Calendar,
            rollForwardToBusinessDay: true,
            "Gov. Code §7922.535 (former §6253(c) before 2023)",
            "10 calendar days to determine, extendable by written notice by up to 14 days for unusual circumstances. " +
            "A deadline on a weekend or holiday moves to the next business day (Gov. Code §6800; CCP §§12, 12a)."),
        new(
            2,
            BusinessDaysCode,
            new DateOnly(2027, 1, 1),
            initialDays: 10,
            extensionDays: 14,
            DayType.Business,
            rollForwardToBusinessDay: true,
            "Gov. Code §7922.535, as amended by AB 1821 (2026)",
            "10 business days to determine, extendable by written notice by up to 14 business days. " +
            "Based on law-firm summaries; confirm against the chaptered text (ADR 0005)."),
    ];

    public int Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public DateOnly EffectiveFrom { get; private set; }

    public int InitialDays { get; private set; }

    public int ExtensionDays { get; private set; }

    public DayType DayType { get; private set; }

    /// <summary>Calendar rules only: whether a deadline on a non-business day moves to the next business day.</summary>
    public bool RollForwardToBusinessDay { get; private set; }

    public string Citation { get; private set; } = string.Empty;

    public string? Notes { get; private set; }
}
