using Redactor.Domain.Suggestions;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class SuggestionTests
{
    private static readonly DateTime Now = new(2027, 1, 20, 18, 0, 0, DateTimeKind.Utc);

    private static Suggestion NewSuggestion() => Suggestion.FromDetector(
        documentId: 1,
        detectionRunId: 2,
        SuggestionSource.Rule,
        "PHONE",
        [new TextSpan(10, 22)],
        "rule:phone",
        "Phone number pattern.",
        0.9,
        [new SuggestionRegion { PageNumber = 1, X0 = 1, Y0 = 2, X1 = 3, Y1 = 4 }]);

    [Fact]
    public void A_new_suggestion_is_pending_and_undecided()
    {
        var suggestion = NewSuggestion();

        suggestion.Status.ShouldBe(SuggestionStatus.Pending);
        suggestion.DecidedByUserId.ShouldBeNull();
        suggestion.DecidedAtUtc.ShouldBeNull();
    }

    [Theory]
    [InlineData(SuggestionStatus.Accepted)]
    [InlineData(SuggestionStatus.Rejected)]
    public void A_decision_records_who_made_it_and_when(SuggestionStatus status)
    {
        var suggestion = NewSuggestion();

        suggestion.Decide(status, "user-1", Now).ShouldBeTrue();

        suggestion.Status.ShouldBe(status);
        suggestion.DecidedByUserId.ShouldBe("user-1");
        suggestion.DecidedAtUtc.ShouldBe(Now);
    }

    [Fact]
    public void Changing_a_decision_records_the_new_reviewer()
    {
        var suggestion = NewSuggestion();
        suggestion.Decide(SuggestionStatus.Accepted, "user-1", Now);

        suggestion.Decide(SuggestionStatus.Rejected, "user-2", Now.AddMinutes(5)).ShouldBeTrue();

        suggestion.Status.ShouldBe(SuggestionStatus.Rejected);
        suggestion.DecidedByUserId.ShouldBe("user-2");
        suggestion.DecidedAtUtc.ShouldBe(Now.AddMinutes(5));
    }

    [Fact]
    public void Undoing_a_decision_makes_the_suggestion_pending_again()
    {
        var suggestion = NewSuggestion();
        suggestion.Decide(SuggestionStatus.Accepted, "user-1", Now);

        suggestion.Decide(SuggestionStatus.Pending, "user-1", Now.AddMinutes(1)).ShouldBeTrue();

        suggestion.Status.ShouldBe(SuggestionStatus.Pending);
        suggestion.DecidedByUserId.ShouldBeNull();
        suggestion.DecidedAtUtc.ShouldBeNull();
    }

    [Fact]
    public void Repeating_the_current_status_changes_nothing()
    {
        var suggestion = NewSuggestion();
        suggestion.Decide(SuggestionStatus.Accepted, "user-1", Now);

        suggestion.Decide(SuggestionStatus.Accepted, "user-2", Now.AddMinutes(1)).ShouldBeFalse();

        suggestion.DecidedByUserId.ShouldBe("user-1");
        suggestion.DecidedAtUtc.ShouldBe(Now);
    }

    [Fact]
    public void An_unknown_status_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => NewSuggestion().Decide((SuggestionStatus)9, "user-1", Now));
    }
}
