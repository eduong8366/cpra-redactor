using System.Globalization;
using Bogus;
using Redactor.Detection;
using Redactor.Detection.Evaluation;

namespace Redactor.SyntheticData.Generation;

/// <summary>A value a template wrote into the document, before it is located in the extracted text.</summary>
internal sealed record PendingLabel(string Text, string Category, bool Sensitive, IReadOnlyList<string> Tags);

/// <summary>
/// Everything one document needs: a seeded random source, fake values that are unique within the document,
/// and the list of labels. Templates call <see cref="Label"/> or <see cref="Public"/> on each value as they
/// write it, so the labels always match the layout.
/// </summary>
internal sealed class DocContext
{
    private static readonly DateOnly Earliest = new(2026, 1, 5);
    private static readonly DateOnly Latest = new(2026, 12, 18);

    private readonly List<PendingLabel> _labels = [];
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingLabel> _byText = new(StringComparer.Ordinal);
    private readonly string _phoneFormat;
    private readonly string _dateFormat;

    public DocContext(string documentId, int seed)
    {
        DocumentId = documentId;
        Random = new Randomizer(seed);
        Faker = new Faker("en") { Random = Random };
        _phoneFormat = Random.ArrayElement(["({0}) {1}-{2}", "{0}-{1}-{2}", "{0}.{1}.{2}"]);
        _dateFormat = Random.ArrayElement(["MM/dd/yyyy", "MMMM d, yyyy", "yyyy-MM-dd"]);
        DocumentDate = Date(Earliest, Latest);
    }

    public string DocumentId { get; }

    public Randomizer Random { get; }

    public Faker Faker { get; }

    /// <summary>The date the document was written. Never the current date, so output is reproducible.</summary>
    public DateOnly DocumentDate { get; }

    public IReadOnlyList<PendingLabel> Labels => _labels;

    /// <summary>Records a value that should be redacted, and returns it for the layout.</summary>
    public string Label(string text, string category, params string[] tags) => Record(text, category, true, tags);

    /// <summary>Records a hard negative: a value that looks sensitive but should be released.</summary>
    public string Public(string text, string category, params string[] tags) => Record(text, category, false, tags);

    public string Name(Person person, params string[] tags) =>
        Label(person.Full, Categories.PersonName, [.. NameTags(person.First, person.Last), .. tags]);

    public string Surname(Person person, params string[] tags) =>
        Label(person.Last, Categories.PersonName, [.. NameTags(null, person.Last), LabelTags.SurnameOnly, .. tags]);

    public string OfficialName(Official official, params string[] tags) =>
        Public(official.Full, Categories.PersonName, [LabelTags.OfficialCapacity, .. tags]);

    public string OfficialEmail(Official official, params string[] tags) =>
        Public(official.Email, Categories.Email, [LabelTags.OfficialCapacity, .. tags]);

    public string Phone(Person person, params string[] tags) => Label(person.Phone, Categories.Phone, tags);

    public string Email(Person person, params string[] tags) => Label(person.Email, Categories.Email, tags);

    public string Dob(Person person, params string[] tags) => Label(FormatDate(person.DateOfBirth), Categories.DateOfBirth, tags);

    public string AddressOneLine(Person person, params string[] tags) => Label(person.Home.OneLine, Categories.HomeAddress, tags);

    public string AddressTwoLines(Person person, params string[] tags) => Label(person.Home.TwoLines, Categories.HomeAddress, tags);

    public string License(Person person, params string[] tags) => Label(person.DriversLicense, Categories.DriversLicense, tags);

    public string Ssn(Person person, params string[] tags) => Label(person.Ssn, Categories.Ssn, tags);

    public string DeptPhone(Department department, params string[] tags) =>
        Public(department.Phone, Categories.Phone, [LabelTags.PublicInfo, .. tags]);

    public string DeptEmail(Department department, params string[] tags) =>
        Public(department.Email, Categories.Email, [LabelTags.PublicInfo, .. tags]);

    public string FormatDate(DateOnly date) => date.ToString(_dateFormat, CultureInfo.InvariantCulture);

    public DateOnly Date(DateOnly from, DateOnly to) => from.AddDays(Random.Number(0, to.DayNumber - from.DayNumber));

    public DateOnly DateNear(int minDaysBefore, int maxDaysBefore) => DocumentDate.AddDays(-Random.Number(minDaysBefore, maxDaysBefore));

    public string Pick(params string[] options) => Random.ArrayElement(options);

    /// <summary>A few neutral sentences, as one paragraph.</summary>
    public string Filler(int sentences) => string.Join(' ', Random.ArrayElements(FakeLists.Filler, sentences));

    public Person NewPerson(bool hard = true)
    {
        var (first, last) = NewName(hard);
        var dob = Date(new DateOnly(1941, 1, 1), new DateOnly(2006, 12, 31));
        var emailUser = Random.Number(0, 2) switch
        {
            0 => $"{Clean(first)}.{Clean(last)}",
            1 => $"{Clean(first)[0]}{Clean(last)}{Random.Number(1, 99)}",
            _ => $"{Clean(last)}.{Clean(first)}{Random.Number(60, 99)}",
        };
        var email = Unique(() => $"{emailUser}@{Pick("example.com", "example.net", "example.org", "mail.example")}");
        return new Person(first, last, dob, NewPersonalPhone(), email, NewAddress(), NewLicense(), NewSsn());
    }

    public Official NewOfficial(string? title = null)
    {
        var (first, last) = NewName(hard: false);
        title ??= Random.ArrayElement(FakeLists.OfficialTitles);
        return new Official(first, last, title, Unique(() => $"{Clean(first)}.{Clean(last)}@{FakeLists.StaffEmailDomain}"));
    }

    public Department Department(string name, int phoneSuffix, string mailbox)
    {
        var phone = FormatPhone("916", "555", $"01{phoneSuffix:D2}");
        Claim(phone);
        return new Department(name, phone, $"{mailbox}@{FakeLists.StaffEmailDomain}");
    }

    public Address NewAddress()
    {
        var (city, zip) = Random.ArrayElement(FakeLists.Cities);
        var unit = Random.Bool(0.35f) ? Random.ArrayElement(FakeLists.Units) : null;
        return Unique(() => new Address($"{Random.Number(100, 9899)} {Random.ArrayElement(FakeLists.Streets)}", unit, city, zip), a => a.Street);
    }

    /// <summary>A number shaped like an SSN with an invalid area (9xx), used as a case or reference number.</summary>
    public string SsnShapedCaseNumber() =>
        Unique(() => $"{Random.Number(900, 999)}-{Random.Number(10, 99):D2}-{Random.Number(1000, 9999):D4}");

    /// <summary>A case number in valid SSN form: only its context shows it is not an SSN.</summary>
    public string ValidSsnShapedCaseNumber() => NewSsn();

    public string NewCardNumber()
    {
        return Unique(() =>
        {
            var digits = new int[16];
            digits[0] = 4;
            for (var i = 1; i < 15; i++)
            {
                digits[i] = Random.Number(0, 9);
            }

            digits[15] = LuhnCheckDigit(digits.AsSpan(0, 15));
            var text = string.Concat(digits);
            return $"{text[..4]} {text[4..8]} {text[8..12]} {text[12..]}";
        });
    }

    public string NewRoutingNumber()
    {
        return Unique(() =>
        {
            // First two digits 01–12 (Federal Reserve districts); the ninth is the ABA checksum digit.
            var d = new int[9];
            var district = Random.Number(1, 12);
            d[0] = district / 10;
            d[1] = district % 10;
            for (var i = 2; i < 8; i++)
            {
                d[i] = Random.Number(0, 9);
            }

            var partial = (3 * (d[0] + d[3] + d[6])) + (7 * (d[1] + d[4] + d[7])) + d[2] + d[5];
            d[8] = (10 - (partial % 10)) % 10;
            return string.Concat(d);
        });
    }

    /// <summary>10 to 12 digits, so an account number is never mistaken for a 9-digit routing number.</summary>
    public string NewAccountNumber() => Unique(() => $"{Random.Number(1, 9)}{Random.ReplaceNumbers(new string('#', Random.Number(9, 11)))}");

    private string Record(string text, string category, bool sensitive, string[] tags)
    {
        if (!Categories.IsKnown(category))
        {
            throw new ArgumentException($"Unknown category {category}.", nameof(category));
        }

        var label = new PendingLabel(text, category, sensitive, tags.Distinct().ToList());
        if (_byText.GetValueOrDefault(text) is { } earlier && (earlier.Category != category || earlier.Sensitive != sensitive))
        {
            throw new InvalidOperationException($"{DocumentId}: one value was labeled two ways ({earlier.Category}, {category}).");
        }

        _byText[text] = label;
        _labels.Add(label);
        return text;
    }

    private (string First, string Last) NewName(bool hard)
    {
        // Every first name and surname is unique within the document, so a surname used on its own is unambiguous.
        while (true)
        {
            var roll = hard ? Random.Number(0, 99) : 99;
            var first = roll switch
            {
                < 12 => Random.ArrayElement(FakeLists.CommonWordFirstNames),
                < 18 => Random.ArrayElement(FakeLists.HyphenatedFirstNames),
                < 60 => Random.ArrayElement(FakeLists.FirstNames),
                _ => Faker.Name.FirstName(),
            };
            var roll2 = hard ? Random.Number(0, 99) : 99;
            var last = roll2 switch
            {
                < 12 => Random.ArrayElement(FakeLists.CommonWordLastNames),
                < 22 => $"{Random.ArrayElement(FakeLists.LastNames)}-{Random.ArrayElement(FakeLists.HyphenParts)}",
                < 60 => Random.ArrayElement(FakeLists.LastNames),
                _ => Faker.Name.LastName(),
            };

            if (last.Split('-').Distinct().Count() != last.Split('-').Length || _used.Contains("first:" + first) || _used.Contains("last:" + last))
            {
                continue;
            }

            // A surname must not repeat inside another surname, or a surname-only mention would be ambiguous.
            if (_used.Any(u => u.StartsWith("last:", StringComparison.Ordinal) && SharesPart(u[5..], last)))
            {
                continue;
            }

            _used.Add("first:" + first);
            _used.Add("last:" + last);
            return (first, last);
        }
    }

    private static bool SharesPart(string a, string b) => a.Split('-').Intersect(b.Split('-')).Any();

    private string NewPersonalPhone() =>
        Unique(() => FormatPhone(Random.ArrayElement(["916", "279", "530", "209", "707"]), "555", $"01{Random.Number(20, 99):D2}"));

    private string FormatPhone(string area, string exchange, string line) =>
        string.Format(CultureInfo.InvariantCulture, _phoneFormat, area, exchange, line);

    private string NewLicense() =>
        Unique(() => $"{(char)('A' + Random.Number(0, 25))}{Random.Number(0, 9_999_999):D7}");

    private string NewSsn() =>
        Unique(() =>
        {
            int area;
            do
            {
                area = Random.Number(1, 899);
            }
            while (area == 666);

            return $"{area:D3}-{Random.Number(1, 99):D2}-{Random.Number(1, 9999):D4}";
        });

    private T Unique<T>(Func<T> make, Func<T, string> key)
    {
        while (true)
        {
            var value = make();
            if (_used.Add("value:" + key(value)))
            {
                return value;
            }
        }
    }

    private string Unique(Func<string> make) => Unique(make, s => s);

    private void Claim(string value) => _used.Add("value:" + value);

    private static int LuhnCheckDigit(ReadOnlySpan<int> payload)
    {
        var sum = 0;
        for (var i = 0; i < payload.Length; i++)
        {
            // Double every second digit counting from the right of the full number (the check digit is position 0).
            var d = payload[payload.Length - 1 - i];
            if (i % 2 == 0)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            sum += d;
        }

        return (10 - (sum % 10)) % 10;
    }

    private static string Clean(string name) =>
        new string(name.Where(char.IsLetter).ToArray()).ToLowerInvariant();

    /// <summary>Tags for the name parts actually written; pass null for a part that is left out.</summary>
    private static string[] NameTags(string? first, string last)
    {
        var tags = new List<string>();
        if (first?.Contains('-', StringComparison.Ordinal) == true || last.Contains('-', StringComparison.Ordinal))
        {
            tags.Add(LabelTags.HyphenatedName);
        }

        if ((first is not null && FakeLists.CommonWordFirstNames.Contains(first)) || FakeLists.CommonWordLastNames.Contains(last))
        {
            tags.Add(LabelTags.CommonWordName);
        }

        return [.. tags];
    }
}
