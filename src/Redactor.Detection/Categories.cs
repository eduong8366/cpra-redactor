namespace Redactor.Detection;

/// <summary>
/// The categories of personal information the tool looks for. The codes are stable: they are stored on
/// suggestions and used in the synthetic dataset's labels. See <c>docs/labeling-guide.md</c>.
/// </summary>
public static class Categories
{
    public const string Ssn = "SSN";
    public const string Phone = "PHONE";
    public const string Email = "EMAIL";
    public const string PersonName = "PERSON_NAME";
    public const string HomeAddress = "HOME_ADDRESS";
    public const string DateOfBirth = "DOB";
    public const string DriversLicense = "DL_NUMBER";
    public const string FinancialAccount = "FINANCIAL_ACCT";
    public const string Medical = "MEDICAL";

    public static IReadOnlyList<Category> All { get; } =
    [
        new(Ssn, "Social Security number"),
        new(Phone, "Personal phone number"),
        new(Email, "Personal email address"),
        new(PersonName, "Name of a private person"),
        new(HomeAddress, "Home or mailing address"),
        new(DateOfBirth, "Date of birth"),
        new(DriversLicense, "Driver's license number"),
        new(FinancialAccount, "Bank, routing or card number"),
        new(Medical, "Medical information"),
    ];

    public static bool IsKnown(string code) => All.Any(c => c.Code == code);
}

public sealed record Category(string Code, string DisplayName);
