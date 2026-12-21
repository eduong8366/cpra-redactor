using System.Reflection;
using Redactor.Domain.Audit;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class AuditHashChainTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc);

    private static AuditEventContent Content(int n, string action = "request.create") => new(
        T0.AddTicks(n * 12_345_677L),
        "user-1",
        "Staff",
        action,
        "RecordsRequest",
        n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        n,
        null,
        """{"fields":["Description"]}""",
        "corr-" + n);

    private static List<AuditEvent> Chain(int length)
    {
        var events = new List<AuditEvent>();
        var prev = AuditHashChain.GenesisHash;
        for (var i = 1; i <= length; i++)
        {
            var e = AuditEvent.Create(Content(i), prev);
            SetProperty(e, nameof(AuditEvent.Id), (long)i);
            events.Add(e);
            prev = e.Hash;
        }

        return events;
    }

    private static void SetProperty(AuditEvent e, string name, object? value) =>
        typeof(AuditEvent).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!.SetValue(e, value);

    private static AuditChainVerifier Verify(IEnumerable<AuditEvent> events)
    {
        var verifier = new AuditChainVerifier();
        foreach (var e in events)
        {
            verifier.Check(e);
        }

        return verifier;
    }

    [Fact]
    public void Hash_is_64_lowercase_hex_characters()
    {
        var hash = AuditHashChain.ComputeHash(AuditHashChain.GenesisHash, Content(1));

        hash.Length.ShouldBe(64);
        hash.ShouldMatch("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Hash_is_deterministic()
    {
        AuditHashChain.ComputeHash("abc", Content(1)).ShouldBe(AuditHashChain.ComputeHash("abc", Content(1)));
    }

    [Fact]
    public void Hash_depends_on_the_previous_hash()
    {
        AuditHashChain.ComputeHash("a", Content(1)).ShouldNotBe(AuditHashChain.ComputeHash("b", Content(1)));
    }

    [Fact]
    public void Hash_ignores_DateTime_kind_so_values_read_back_from_SQL_verify()
    {
        var utc = Content(1);
        var unspecified = utc with { OccurredAtUtc = DateTime.SpecifyKind(utc.OccurredAtUtc, DateTimeKind.Unspecified) };

        AuditHashChain.ComputeHash("x", unspecified).ShouldBe(AuditHashChain.ComputeHash("x", utc));
    }

    [Fact]
    public void Moving_text_between_fields_changes_the_hash()
    {
        var a = Content(1) with { EntityType = "AB", EntityId = "C" };
        var b = Content(1) with { EntityType = "A", EntityId = "BC" };

        AuditHashChain.ComputeHash("x", a).ShouldNotBe(AuditHashChain.ComputeHash("x", b));
    }

    [Fact]
    public void Null_and_empty_string_hash_differently()
    {
        var a = Content(1) with { ActorUserId = null };
        var b = Content(1) with { ActorUserId = "" };

        AuditHashChain.ComputeHash("x", a).ShouldNotBe(AuditHashChain.ComputeHash("x", b));
    }

    [Fact]
    public void Create_links_to_the_previous_hash()
    {
        var events = Chain(3);

        events[0].PrevHash.ShouldBe(AuditHashChain.GenesisHash);
        events[1].PrevHash.ShouldBe(events[0].Hash);
        events[2].PrevHash.ShouldBe(events[1].Hash);
    }

    [Fact]
    public void An_untouched_chain_verifies()
    {
        var verifier = Verify(Chain(5));

        verifier.IsValid.ShouldBeTrue();
        verifier.CheckedCount.ShouldBe(5);
        verifier.FirstInvalidId.ShouldBeNull();
    }

    [Fact]
    public void An_empty_chain_verifies()
    {
        var verifier = Verify([]);

        verifier.IsValid.ShouldBeTrue();
        verifier.CheckedCount.ShouldBe(0);
    }

    [Fact]
    public void A_modified_field_is_detected_at_that_event()
    {
        var events = Chain(5);
        SetProperty(events[2], nameof(AuditEvent.Action), "request.delete");

        var verifier = Verify(events);

        verifier.IsValid.ShouldBeFalse();
        verifier.FirstInvalidId.ShouldBe(3);
        verifier.FailureReason!.ShouldContain("modified");
    }

    [Fact]
    public void A_modified_field_with_a_recomputed_hash_breaks_the_next_link()
    {
        var events = Chain(5);
        SetProperty(events[2], nameof(AuditEvent.Action), "request.delete");
        SetProperty(events[2], nameof(AuditEvent.Hash), AuditHashChain.ComputeHash(events[2].PrevHash, events[2].ToContent()));

        var verifier = Verify(events);

        verifier.FirstInvalidId.ShouldBe(4);
        verifier.FailureReason!.ShouldContain("deleted or reordered");
    }

    [Fact]
    public void A_deleted_event_is_detected_at_the_next_event()
    {
        var events = Chain(5);
        events.RemoveAt(1);

        Verify(events).FirstInvalidId.ShouldBe(3);
    }

    [Fact]
    public void Reordered_events_are_detected()
    {
        var events = Chain(4);
        (events[1], events[2]) = (events[2], events[1]);

        Verify(events).FirstInvalidId.ShouldBe(3);
    }

    [Fact]
    public void Verifier_stops_at_the_first_failure()
    {
        var events = Chain(5);
        SetProperty(events[1], nameof(AuditEvent.DetailsJson), "{}");
        SetProperty(events[3], nameof(AuditEvent.DetailsJson), "{}");

        var verifier = Verify(events);

        verifier.FirstInvalidId.ShouldBe(2);
        verifier.CheckedCount.ShouldBe(2);
    }
}
