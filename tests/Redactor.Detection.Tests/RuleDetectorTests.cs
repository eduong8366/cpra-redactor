using Redactor.Detection.Rules;
using Redactor.Detection.Text;
using static Redactor.Detection.Tests.Doc;

namespace Redactor.Detection.Tests;

public sealed class RuleDetectorTests
{
    private static List<(string Category, string Text, double Confidence)> Detect(CanonicalText text) =>
        RuleEngine.Detect(text).Select(d => (d.Category, Slice(text, d.Segments), d.Confidence)).ToList();

    private static List<string> Found(CanonicalText text, string category) =>
        Detect(text).Where(d => d.Category == category).Select(d => d.Text).ToList();

    [Theory]
    [InlineData("4111 1111 1111 1111", true)]
    [InlineData("4111-1111-1111-1111", true)]
    [InlineData("4111111111111111", true)]
    [InlineData("4111 1111 1111 1112", false)]
    [InlineData("79927398713", true)]
    public void Luhn_accepts_valid_numbers_only(string number, bool valid) =>
        Checksums.Luhn(number).ShouldBe(valid);

    [Theory]
    [InlineData("011000015", true)]
    [InlineData("021000021", true)]
    [InlineData("011000016", false)]
    [InlineData("991000015", false)]
    [InlineData("000000000", false)]
    [InlineData("12345678", false)]
    public void Aba_check_needs_checksum_and_federal_reserve_prefix(string number, bool valid) =>
        Checksums.AbaRouting(number).ShouldBe(valid);

    [Theory]
    [InlineData(123, 45, 6789, true)]
    [InlineData(0, 45, 6789, false)]
    [InlineData(666, 45, 6789, false)]
    [InlineData(900, 45, 6789, false)]
    [InlineData(123, 0, 6789, false)]
    [InlineData(123, 45, 0, false)]
    public void Ssn_parts_must_be_issuable(int area, int group, int serial, bool valid) =>
        Checksums.SsnParts(area, group, serial).ShouldBe(valid);

    [Fact]
    public void Ssn_with_a_label_is_flagged_with_high_confidence()
    {
        var found = Detect(Lines("The Social Security number on file is 123-45-6789."));

        found.ShouldHaveSingleItem().ShouldBe((Categories.Ssn, "123-45-6789", 0.95));
    }

    [Fact]
    public void Ssn_without_a_label_is_flagged_with_lower_confidence()
    {
        Detect(Lines("Corrected to 123-45-6789 today.")).ShouldHaveSingleItem().Confidence.ShouldBe(0.7);
    }

    [Theory]
    [InlineData("Report number: 911-52-8131")]
    [InlineData("Case number: 544-18-4782")]
    [InlineData("Reference: 299-54-2667")]
    [InlineData("Number 666-12-3456")]
    public void Ssn_look_alikes_are_released(string line) =>
        Found(Lines(line), Categories.Ssn).ShouldBeEmpty();

    [Fact]
    public void Nine_bare_digits_are_an_ssn_only_next_to_an_ssn_label()
    {
        Found(Lines("SSN 123456789"), Categories.Ssn).ShouldBe(["123456789"]);
        Found(Lines("Order 123456789"), Categories.Ssn).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Call (916) 555-0123 today.", "(916) 555-0123")]
    [InlineData("Call 916-555-0123 today.", "916-555-0123")]
    [InlineData("Call 916.555.0123 today.", "916.555.0123")]
    [InlineData("Call 916 555 0123 today.", "916 555 0123")]
    [InlineData("Call +1 916-555-0123 today.", "+1 916-555-0123")]
    public void Phone_numbers_in_common_formats_are_flagged(string line, string expected) =>
        Found(Lines(line), Categories.Phone).ShouldBe([expected]);

    [Theory]
    [InlineData("Account 9165550123")]
    [InlineData("Dial 911-555-0123")]
    [InlineData("Dial 916-155-0123")]
    [InlineData("Parcel 125-8903-221")]
    [InlineData("Mixed 916-555.0123")]
    public void Phone_shaped_numbers_that_are_not_valid_are_released(string line) =>
        Found(Lines(line), Categories.Phone).ShouldBeEmpty();

    [Fact]
    public void A_phone_number_wrapped_after_the_area_code_is_one_detection()
    {
        Found(Lines("Contact at (279)", "555-0186 after noon."), Categories.Phone).ShouldBe(["(279)\n555-0186"]);
    }

    [Fact]
    public void Email_addresses_are_flagged_without_trailing_punctuation()
    {
        Found(Lines("Write to maria.adeyemi@example.org."), Categories.Email).ShouldBe(["maria.adeyemi@example.org"]);
    }

    [Theory]
    [InlineData("annemarie.jefferson@exam", "ple.net", "annemarie.jefferson@exam\nple.net")]
    [InlineData("maria.adeyemi@example.or", "g", "maria.adeyemi@example.or\ng")]
    [InlineData("wong.sandy85@example.co", "m", "wong.sandy85@example.co\nm")]
    [InlineData("kurt.kautzer@cityofriverbe", "nd.example", "kurt.kautzer@cityofriverbe\nnd.example")]
    [InlineData("satterfield.lea91@example.", "com", "satterfield.lea91@example.\ncom")]
    public void An_email_broken_inside_a_table_cell_is_rejoined(string first, string second, string expected)
    {
        // Two cells side by side; the email cell wraps onto a second line at the same left edge.
        var text = CanonicalTextBuilder.Build([Page(
            1,
            Line("209-555-0133", x: 72, y: 700),
            Line(first, x: 200, y: 700),
            Line(second, x: 200, y: 688),
            Line("Email contact only", x: 400, y: 700))]);

        Found(text, Categories.Email).ShouldBe([expected]);
    }

    [Fact]
    public void An_email_at_the_end_of_a_running_line_is_not_joined_to_the_next_line()
    {
        Found(Lines("Questions go to the records desk at help@example.com", "for a reply within a week."), Categories.Email)
            .ShouldBe(["help@example.com"]);
    }

    [Fact]
    public void A_complete_email_in_a_cell_is_not_joined_to_the_cell_below()
    {
        var text = CanonicalTextBuilder.Build([Page(
            1,
            Line("help@example.org", x: 200, y: 700),
            Line("Notes", x: 200, y: 688))]);

        Found(text, Categories.Email).ShouldBe(["help@example.org"]);
    }

    [Theory]
    [InlineData("Her date of birth is 05/21/1954.", "05/21/1954")]
    [InlineData("DOB: 1954-05-21", "1954-05-21")]
    [InlineData("He was born March 28, 1987 in Fresno.", "March 28, 1987")]
    public void Dates_with_a_birth_label_are_flagged(string line, string expected) =>
        Found(Lines(line), Categories.DateOfBirth).ShouldBe([expected]);

    [Theory]
    [InlineData("Opened: April 3, 2026")]
    [InlineData("Date of incident: 03/28/2026")]
    [InlineData("Date of birth: 02/30/1990")]
    public void Other_dates_and_impossible_dates_are_released(string line) =>
        Found(Lines(line), Categories.DateOfBirth).ShouldBeEmpty();

    [Fact]
    public void A_date_under_a_date_of_birth_column_header_is_flagged_even_when_the_cell_above_wraps()
    {
        var text = CanonicalTextBuilder.Build([Page(
            1,
            Line("Name", x: 72, y: 700),
            Line("Date of birth", x: 200, y: 700),
            Line("Dmitri Beier", x: 72, y: 680),
            Line("November 21,", x: 200, y: 680),
            Line("2004", x: 200, y: 668),
            Line("Leilani Washington", x: 72, y: 650),
            Line("May 31, 1957", x: 200, y: 650))]);

        Found(text, Categories.DateOfBirth).ShouldBe(["November 21,\n2004", "May 31, 1957"]);
    }

    [Fact]
    public void A_driver_license_number_needs_a_license_label()
    {
        Found(Lines("Identified with California driver's license", "P6385818."), Categories.DriversLicense).ShouldBe(["P6385818"]);
        Found(Lines("Driver's license", "X1841752"), Categories.DriversLicense).ShouldBe(["X1841752"]);
        Found(Lines("Order X1841752 shipped."), Categories.DriversLicense).ShouldBeEmpty();
    }

    [Fact]
    public void Card_numbers_must_pass_the_luhn_check()
    {
        Found(Lines("Card number", "4111 1111 1111 1111"), Categories.FinancialAccount).ShouldBe(["4111 1111 1111 1111"]);
        Found(Lines("Card number", "4111 1111 1111 1112"), Categories.FinancialAccount).ShouldBeEmpty();
    }

    [Fact]
    public void Routing_and_account_numbers_need_their_labels()
    {
        var text = Lines("Account holder", "Linh Sandhu", "Routing number", "011000015", "Account number", "6916808833");

        Found(text, Categories.FinancialAccount).ShouldBe(["011000015", "6916808833"]);
        Found(Lines("Invoice 011000015 and 6916808833"), Categories.FinancialAccount).ShouldBeEmpty();
    }

    [Fact]
    public void A_label_to_the_left_on_the_same_row_counts()
    {
        // In reading order the label is far from the value, but on the page it is right beside it.
        var text = CanonicalTextBuilder.Build([Page(
            1,
            Line("Routing number", x: 72, y: 700),
            Line("one two three four five six seven eight nine", x: 72, y: 600),
            Line("011000015", x: 200, y: 700))]);

        Found(text, Categories.FinancialAccount).ShouldBe(["011000015"]);
    }

    [Fact]
    public void A_value_split_by_page_furniture_is_found_and_returned_as_two_segments()
    {
        var text = Pages(
            ["City of Testville", "First body line here", "Second body line", "Third body line", "Please call (916)", "Page 1 of 2"],
            ["City of Testville", "555-0123 before noon.", "Fourth body line", "Fifth line", "Sixth line", "Page 2 of 2"]);

        var phone = RuleEngine.Detect(text).ShouldHaveSingleItem();

        phone.Category.ShouldBe(Categories.Phone);
        Slice(text, phone.Segments).ShouldBe("(916)|555-0123");
    }
}
