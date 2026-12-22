using Redactor.Application.Exports;

namespace Redactor.Pdf.Tests;

public sealed class LeakCounterTests
{
    private const string Text = "Pat Jones called.\nLater Pat Jones wrote to Pat Jonesworth.";

    [Fact]
    public void Values_are_squashed_and_counted_once_per_redacted_occurrence()
    {
        var first = Text.IndexOf("Pat Jones", StringComparison.Ordinal);
        var counter = new LeakCounter(Input((1, first, first + 9)));

        var value = counter.Values.ShouldHaveSingleItem();
        value.Text.ShouldBe("patjones");
        value.SuggestionIds.ShouldBe([1]);
        counter.RedactedCount(value).ShouldBe(1);
    }

    [Fact]
    public void A_kept_occurrence_may_remain_but_one_more_leaks()
    {
        var first = Text.IndexOf("Pat Jones", StringComparison.Ordinal);
        var counter = new LeakCounter(Input((1, first, first + 9)));
        var value = counter.Values.Single();

        // The original holds the value three times (once inside "Pat Jonesworth"); one was redacted.
        LeakCounter.Count(LeakCounter.Squash(Text), value.Text).ShouldBe(3);
        LeakCounter.Leaks(foundInExport: 2, foundInOriginal: 3, counter.RedactedCount(value)).ShouldBeFalse();
        LeakCounter.Leaks(foundInExport: 3, foundInOriginal: 3, counter.RedactedCount(value)).ShouldBeTrue();
    }

    [Fact]
    public void Raw_tokens_are_the_value_and_its_longer_words()
    {
        var start = Text.IndexOf("Later Pat Jones", StringComparison.Ordinal);
        var counter = new LeakCounter(Input((4, start, start + 15)));

        counter.RawTokens.Select(t => t.Text).Order(StringComparer.Ordinal).ShouldBe(["Jones", "Later", "Later Pat Jones"]);
        counter.RawTokens.ShouldAllBe(t => t.SuggestionIds.SequenceEqual(new long[] { 4 }));
        counter.RedactedRawCount(counter.RawTokens.Single(t => t.Text == "Jones")).ShouldBe(1);
    }

    [Fact]
    public void Redacted_ranges_do_not_join_the_text_around_them()
    {
        // Redacting "Jones" must not let "Pat" and "called" meet and form a value that was never there.
        var jones = Text.IndexOf("Jones", StringComparison.Ordinal);
        var counter = new LeakCounter(new VerificationInput([], [new RedactedValue(1, "Pat called")], Text, [(jones, jones + 5)]));

        counter.RedactedCount(counter.Values.Single()).ShouldBe(0);
    }

    private static VerificationInput Input(params (long Id, int Start, int End)[] redactions) =>
        new([], redactions.Select(r => new RedactedValue(r.Id, Text[r.Start..r.End])).ToList(), Text, redactions.Select(r => (r.Start, r.End)).ToList());
}
