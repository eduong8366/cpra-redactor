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

    private static readonly SuggestionRegion[] OneRegion = [new SuggestionRegion { PageNumber = 2, X0 = 1, Y0 = 2, X1 = 3, Y1 = 4 }];

    [Fact]
    public void A_manual_text_redaction_is_accepted_by_the_reviewer_who_added_it()
    {
        var suggestion = Suggestion.Manual(1, "PERSON_NAME", [new TextSpan(5, 9), new TextSpan(20, 24)], anchor: 0, ManualKind.Text, OneRegion, "user-1", Now);

        suggestion.Source.ShouldBe(SuggestionSource.Manual);
        suggestion.DetectionRunId.ShouldBeNull();
        suggestion.DetectorId.ShouldBe(Suggestion.ManualTextDetector);
        suggestion.Status.ShouldBe(SuggestionStatus.Accepted);
        suggestion.DecidedByUserId.ShouldBe("user-1");
        suggestion.DecidedAtUtc.ShouldBe(Now);
        suggestion.Confidence.ShouldBeNull();
        (suggestion.CharStart, suggestion.CharEnd).ShouldBe((5, 24));
        suggestion.CanRemove.ShouldBeTrue();
        NewSuggestion().CanRemove.ShouldBeFalse();
    }

    [Fact]
    public void A_box_over_no_text_sits_at_its_anchor_with_no_segments()
    {
        var suggestion = Suggestion.Manual(1, "MEDICAL", [], anchor: 140, ManualKind.Area, OneRegion, "user-1", Now);

        suggestion.Segments.ShouldBeEmpty();
        (suggestion.CharStart, suggestion.CharEnd).ShouldBe((140, 140));
        suggestion.DetectorId.ShouldBe(Suggestion.ManualAreaDetector);
        suggestion.Regions.ShouldHaveSingleItem().PageNumber.ShouldBe(2);
    }

    [Fact]
    public void A_manual_redaction_needs_a_region_and_text_needs_a_segment()
    {
        Should.Throw<ArgumentException>(() => Suggestion.Manual(1, "SSN", [new TextSpan(1, 4)], 0, ManualKind.Text, [], "user-1", Now));
        Should.Throw<ArgumentException>(() => Suggestion.Manual(1, "SSN", [], 0, ManualKind.Text, OneRegion, "user-1", Now));
        Should.Throw<ArgumentException>(() => Suggestion.Manual(1, "SSN", [new TextSpan(5, 9), new TextSpan(7, 12)], 0, ManualKind.Text, OneRegion, "user-1", Now));
    }
}
