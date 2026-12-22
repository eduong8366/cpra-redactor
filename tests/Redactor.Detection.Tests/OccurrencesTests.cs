using Redactor.Detection;
using Shouldly;

namespace Redactor.Detection.Tests;

public sealed class OccurrencesTests
{
    [Theory]
    [InlineData("(916) 555-0123", "916.555.0123")]
    [InlineData("916-555-0123", "916 555 0123")]
    public void Punctuation_does_not_make_a_different_phone_number(string a, string b)
    {
        Occurrences.Key(Categories.Phone, a).ShouldBe(Occurrences.Key(Categories.Phone, b));
    }

    [Fact]
    public void Different_digits_are_different_values()
    {
        Occurrences.Key(Categories.Ssn, "123-45-6789").ShouldNotBe(Occurrences.Key(Categories.Ssn, "123-45-6788"));
    }

    [Fact]
    public void The_same_digits_in_another_category_are_a_different_value()
    {
        Occurrences.Key(Categories.Phone, "5550123").ShouldNotBe(Occurrences.Key(Categories.FinancialAccount, "5550123"));
    }

    [Fact]
    public void Email_addresses_ignore_case_and_a_rejoined_line_break_but_keep_dots()
    {
        Occurrences.Key(Categories.Email, "Pat.Lee@Example.org").ShouldBe(Occurrences.Key(Categories.Email, "pat.lee@example.\norg"));
        Occurrences.Key(Categories.Email, "pat.lee@example.org").ShouldNotBe(Occurrences.Key(Categories.Email, "patlee@example.org"));
    }

    [Fact]
    public void A_value_split_by_page_furniture_is_read_from_its_segments()
    {
        const string text = "Phone 916-555-\fPage 2\n0123 end";

        Occurrences.ValueOf(text, [(6, 14), (22, 26)]).ShouldBe("916-555- 0123");
    }
}
