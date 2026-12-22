using Redactor.Domain;
using Redactor.Domain.Documents;
using Shouldly;

namespace Redactor.Domain.Tests;

/// <summary>Submit, approve, return and export: the transitions and what each refuses.</summary>
public sealed class WorkflowTests
{
    private static readonly DateTime Now = new(2027, 1, 20, 18, 0, 0, DateTimeKind.Utc);

    private static Document Ready()
    {
        var document = Document.Create(7, "memo.pdf", "documents/abc.pdf", new string('a', 64), 1234, 3, "user-1", Now, TimeSpan.FromDays(7));
        document.StartProcessing();
        document.CompleteExtraction(3, Now);
        return document;
    }

    private static Document Submitted(string by = "staff")
    {
        var document = Ready();
        document.Submit(0, by, Now);
        return document;
    }

    [Fact]
    public void A_fully_decided_review_is_submitted_by_its_reviewer()
    {
        var document = Ready();

        document.Submit(0, "staff", Now);

        document.Status.ShouldBe(DocumentStatus.Submitted);
        document.SubmittedByUserId.ShouldBe("staff");
        document.SubmittedAtUtc.ShouldBe(Now);
    }

    [Theory]
    [InlineData(1, "1 suggestion is still pending")]
    [InlineData(4, "4 suggestions are still pending")]
    public void Submitting_with_pending_suggestions_is_refused(int pending, string message)
    {
        var document = Ready();

        Should.Throw<WorkflowException>(() => document.Submit(pending, "staff", Now)).Message.ShouldContain(message);
        document.Status.ShouldBe(DocumentStatus.ReadyForReview);
    }

    [Fact]
    public void A_submitted_review_is_approved_by_another_supervisor()
    {
        var document = Submitted();

        document.Approve(0, "supervisor", requireSeparateApprover: true);

        document.Status.ShouldBe(DocumentStatus.Approved);
    }

    [Fact]
    public void The_submitter_cannot_approve_their_own_review_when_duties_are_separated()
    {
        var document = Submitted(by: "supervisor");

        Should.Throw<WorkflowException>(() => document.Approve(0, "supervisor", requireSeparateApprover: true))
            .Message.ShouldContain("another supervisor");

        document.Approve(0, "supervisor", requireSeparateApprover: false);
        document.Status.ShouldBe(DocumentStatus.Approved);
    }

    [Fact]
    public void Approval_is_refused_if_a_suggestion_became_pending()
    {
        Should.Throw<WorkflowException>(() => Submitted().Approve(1, "supervisor", true));
    }

    [Theory]
    [InlineData(DocumentStatus.Submitted)]
    [InlineData(DocumentStatus.Approved)]
    [InlineData(DocumentStatus.Exported)]
    public void Returning_reopens_review_and_withdraws_the_approval(DocumentStatus from)
    {
        var document = Submitted();
        if (from != DocumentStatus.Submitted)
        {
            document.Approve(0, "supervisor", true);
        }

        if (from == DocumentStatus.Exported)
        {
            document.MarkExported();
        }

        document.Return();

        document.Status.ShouldBe(DocumentStatus.Returned);
        document.CanReview.ShouldBeTrue();
        Document.CanExport(document.Status).ShouldBeFalse();
    }

    [Fact]
    public void A_returned_review_can_be_submitted_again()
    {
        var document = Submitted();
        document.Return();

        document.Submit(0, "staff", Now.AddHours(1));

        document.Status.ShouldBe(DocumentStatus.Submitted);
        document.SubmittedAtUtc.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void Only_an_approved_document_is_exported_and_it_can_be_exported_again()
    {
        var document = Submitted();
        Should.Throw<WorkflowException>(document.MarkExported);

        document.Approve(0, "supervisor", true);
        document.MarkExported();
        document.MarkExported();

        document.Status.ShouldBe(DocumentStatus.Exported);
    }

    [Fact]
    public void Illegal_transitions_are_refused()
    {
        var ready = Ready();
        Should.Throw<WorkflowException>(() => ready.Approve(0, "supervisor", true));
        Should.Throw<WorkflowException>(ready.Return);

        var approved = Submitted();
        approved.Approve(0, "supervisor", true);
        Should.Throw<WorkflowException>(() => approved.Submit(0, "staff", Now));
        Should.Throw<WorkflowException>(() => approved.Approve(0, "other", true));
    }

    [Fact]
    public void A_return_needs_a_comment_and_comments_are_trimmed_and_capped()
    {
        Should.Throw<DomainValidationException>(() => Approval.Create(1, ApprovalDecision.Returned, "  ", "supervisor", Now))
            .Errors.ShouldContainKey(nameof(Approval.Comment));
        Should.Throw<DomainValidationException>(() => Approval.Create(1, ApprovalDecision.Approved, new string('x', Approval.CommentMaxLength + 1), "supervisor", Now));

        Approval.Create(1, ApprovalDecision.Approved, "  ", "supervisor", Now).Comment.ShouldBeNull();
        Approval.Create(1, ApprovalDecision.Returned, " Check page 2. ", "supervisor", Now).Comment.ShouldBe("Check page 2.");
    }
}
