namespace Redactor.SyntheticData.Generation;

/// <summary>A fictional home or mailing address.</summary>
internal sealed record Address(string Street, string? Unit, string City, string Zip)
{
    public const string State = "CA";

    public string StreetLine => Unit is null ? Street : $"{Street}, {Unit}";

    public string CityLine => $"{City}, {State} {Zip}";

    /// <summary>"4521 Sycamore Lane, Unit 12, Riverbend, CA 95899".</summary>
    public string OneLine => $"{StreetLine}, {CityLine}";

    /// <summary>Street and city on separate lines, as in a letter or a form.</summary>
    public string TwoLines => $"{StreetLine}\n{CityLine}";
}

/// <summary>A private person. Every value is generated, and the phone numbers are in the fictional 555-01xx range.</summary>
internal sealed record Person(
    string First,
    string Last,
    DateOnly DateOfBirth,
    string Phone,
    string Email,
    Address Home,
    string DriversLicense,
    string Ssn)
{
    public string Full => $"{First} {Last}";
}

/// <summary>A city employee or elected official, named in their official role.</summary>
internal sealed record Official(string First, string Last, string Title, string Email)
{
    public string Full => $"{First} {Last}";
}

/// <summary>A city department and its public contact details.</summary>
internal sealed record Department(string Name, string Phone, string Email);

/// <summary>Curated word lists. Every place name is fictional.</summary>
internal static class FakeLists
{
    public const string CityName = "City of Riverbend";
    public const string StaffEmailDomain = "cityofriverbend.example";
    public const string CityHall = "500 Civic Center Plaza, Riverbend, CA 95899";

    /// <summary>First names that are also everyday words.</summary>
    public static readonly string[] CommonWordFirstNames =
        ["Rose", "Mark", "Will", "Hope", "Faith", "Joy", "Summer", "Grace", "Bill", "Dawn", "Sandy", "Rusty"];

    /// <summary>Surnames that are also everyday words.</summary>
    public static readonly string[] CommonWordLastNames =
        ["Price", "Hill", "Bell", "Young", "Rich", "Long", "Black", "Wood", "Fox", "Waters", "Banks", "Brown", "Green", "Small", "Cook", "Baker", "Swift"];

    public static readonly string[] FirstNames =
    [
        "Maria", "Jose", "Linh", "Tuan", "Aaliyah", "DeShawn", "Priya", "Arjun", "Mei", "Wei", "Fatima", "Omar",
        "Guadalupe", "Luis", "Keanu", "Leilani", "Svetlana", "Dmitri", "Ngozi", "Chinedu", "Hana", "Kenji",
        "Esperanza", "Mateo", "Ayesha", "Bilal", "Siobhan", "Declan", "Thi", "Bao", "Yesenia", "Joaquin",
        "Harpreet", "Gurpreet", "Tamika", "Marcus", "Elena", "Andrei", "Lucia", "Diego",
    ];

    public static readonly string[] LastNames =
    [
        "Nguyen", "Tran", "Hernandez", "Garcia", "Okafor", "Adeyemi", "Patel", "Sharma", "Chen", "Wong",
        "Khan", "Haddad", "Kealoha", "Petrov", "Ivanova", "O'Brien", "Gallagher", "Tanaka", "Yamamoto",
        "Delgado", "Ramirez", "Washington", "Jefferson", "Singh", "Sandhu", "Morales", "Castillo", "Pham",
        "Vo", "Abdullah", "Novak", "Kowalski", "Fitzgerald", "MacLeod", "Espinoza", "Villanueva",
    ];

    /// <summary>Second halves for hyphenated surnames.</summary>
    public static readonly string[] HyphenParts = ["Delgado", "Tran", "Okafor", "Lee", "Ruiz", "Smith", "Nakamura", "Ortiz", "Jones", "Reyes"];

    public static readonly string[] HyphenatedFirstNames = ["Mary-Kate", "Jean-Luc", "Anne-Marie", "Jo-Ellen", "Mei-Ling", "Jae-Won"];

    public static readonly string[] Streets =
    [
        "Sycamore Lane", "Magnolia Avenue", "Cottonwood Court", "Juniper Way", "Laurel Drive", "Alder Creek Road",
        "Mission Avenue", "Sierra Vista Lane", "Poplar Street", "Willowbrook Drive", "Canal Street", "Orchard Lane",
        "Fulton Avenue", "Riverside Boulevard", "Quail Run Court", "Larkspur Lane", "Manzanita Way", "Tamarack Drive",
        "Buckeye Court", "Valley Oak Drive", "Primrose Circle", "Driftwood Lane", "Sutterville Road", "Arden Way",
    ];

    public static readonly (string City, string Zip)[] Cities =
    [
        ("Riverbend", "95899"), ("Riverbend", "95898"), ("North Riverbend", "95897"), ("Cedar Grove", "95896"),
        ("Oak Valley", "95895"), ("Willow Creek", "95894"),
    ];

    public static readonly string[] Units = ["Apt 4B", "Unit 12", "Apt 210", "Unit C", "Apt 3", "Unit 105"];

    /// <summary>Public places: their addresses are not personal information.</summary>
    public static readonly (string Name, string Address)[] PublicPlaces =
    [
        ("Riverbend Transit Center", "300 Front Street, Riverbend, CA 95899"),
        ("Riverbend Central Library", "828 Main Street, Riverbend, CA 95899"),
        ("Cedar Grove Community Center", "1150 Commons Drive, Cedar Grove, CA 95896"),
        ("Oak Valley Sports Complex", "4400 Stadium Way, Oak Valley, CA 95895"),
        ("Riverbend Senior Center", "915 Elder Avenue, Riverbend, CA 95899"),
    ];

    public static readonly string[] OfficialTitles =
    [
        "Code Enforcement Officer", "Senior Planner", "Human Resources Manager", "City Clerk", "Police Sergeant",
        "Public Works Director", "Building Inspector", "Customer Service Supervisor", "Finance Manager",
    ];

    public static readonly string[] Conditions =
    [
        "type 2 diabetes", "generalized anxiety disorder", "multiple sclerosis", "a herniated lumbar disc",
        "post-traumatic stress disorder", "migraine with aura", "chronic kidney disease", "epilepsy",
        "major depressive disorder", "rheumatoid arthritis", "carpal tunnel syndrome", "asthma",
        "a torn rotator cuff", "Crohn's disease", "early-stage breast cancer", "obstructive sleep apnea",
    ];

    public static readonly string[] Medications =
    [
        "metformin 500 mg twice daily", "sertraline 50 mg", "levetiracetam", "insulin glargine", "methotrexate",
        "prednisone 20 mg", "an albuterol inhaler", "gabapentin 300 mg", "a CPAP device at night",
    ];

    /// <summary>Neutral sentences that pad narratives. None of them contains personal information.</summary>
    public static readonly string[] Filler =
    [
        "Staff reviewed the file and confirmed that all required notices were sent within the standard time frame.",
        "The department follows its written procedures for intake, assignment and follow-up on every matter of this kind.",
        "No additional documents were located after a search of the shared drive and the case management system.",
        "A follow-up visit was scheduled for the following week to confirm that the corrective work had been completed.",
        "The supervisor noted that the matter should remain open until the final inspection is recorded.",
        "Photographs taken during the visit were uploaded to the case management system and are not reproduced here.",
        "The weather at the time of the visit was clear, and the site was accessible from the public sidewalk.",
        "All correspondence related to this matter has been filed in chronological order in the department record.",
        "The assigned staff member confirmed that no fees were outstanding at the time this summary was prepared.",
        "Applicable sections of the municipal code were cited in the notice, along with the deadline for compliance.",
        "The department may close the matter administratively if no further contact is received within thirty days.",
        "A copy of this summary was provided to the division manager for review before the file was closed.",
    ];
}
