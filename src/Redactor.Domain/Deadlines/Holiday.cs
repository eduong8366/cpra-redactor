namespace Redactor.Domain.Deadlines;

/// <summary>A date on which agency offices are closed, so it is not a business day.</summary>
public sealed class Holiday
{
    public const int NameMaxLength = 100;

    private Holiday()
    {
    }

    public Holiday(DateOnly date, string name)
    {
        var errors = ValidateFields(name);
        if (errors.Count > 0)
        {
            throw new DomainValidationException(errors);
        }

        Date = date;
        Name = name.Trim();
    }

    public DateOnly Date { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public static IReadOnlyDictionary<string, string[]> ValidateFields(string? name)
    {
        var clean = name?.Trim() ?? string.Empty;
        if (clean.Length == 0)
        {
            return new Dictionary<string, string[]> { [nameof(Name)] = ["Enter a name for the holiday."] };
        }

        if (clean.Length > NameMaxLength)
        {
            return new Dictionary<string, string[]> { [nameof(Name)] = [$"The name must be {NameMaxLength} characters or fewer."] };
        }

        return new Dictionary<string, string[]>();
    }
}
