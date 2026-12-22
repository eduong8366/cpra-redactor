using Redactor.Domain;
using Redactor.Domain.Documents;
using Shouldly;

namespace Redactor.Domain.Tests;

public sealed class DocumentTests
{
    private static readonly DateTime Now = new(2027, 1, 20, 18, 0, 0, DateTimeKind.Utc);

    private static Document NewDocument(string fileName = "memo.pdf") =>
        Document.Create(7, fileName, "documents/abc.pdf", new string('a', 64), 1234, 3, "user-1", Now, TimeSpan.FromDays(7));

    [Fact]
    public void A_new_document_is_uploaded_and_purged_after_the_retention_period()
    {
        var document = NewDocument();

        document.Status.ShouldBe(DocumentStatus.Uploaded);
        document.UploadedAtUtc.ShouldBe(Now);
        document.PurgeAfterUtc.ShouldBe(Now.AddDays(7));
        document.PageCount.ShouldBe(3);
    }

    [Theory]
    [InlineData("memo.pdf", "memo.pdf")]
    [InlineData(@"C:\Users\clerk\Desktop\memo.pdf", "memo.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("  spaced name.pdf  ", "spaced name.pdf")]
    [InlineData("bad\u0000\u001fname.pdf", "badname.pdf")]
    [InlineData("", "document.pdf")]
    [InlineData(null, "document.pdf")]
    [InlineData("folder/", "document.pdf")]
    public void File_names_are_reduced_to_a_safe_display_name(string? input, string expected)
    {
        Document.CleanFileName(input).ShouldBe(expected);
    }

    [Fact]
    public void Long_file_names_are_cut_to_the_column_length()
    {
        Document.CleanFileName(new string('x', 400) + ".pdf").Length.ShouldBe(Document.FileNameMaxLength);
    }

    [Fact]
    public void Extraction_moves_the_document_to_ready_for_review()
    {
        var document = NewDocument();

        document.StartProcessing();
        document.CompleteExtraction(4, Now.AddMinutes(1));

        document.Status.ShouldBe(DocumentStatus.ReadyForReview);
        document.PageCount.ShouldBe(4);
        document.ProcessedAtUtc.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void A_failed_document_can_be_requeued_and_processed_again()
    {
        var document = NewDocument();
        document.StartProcessing();
        document.Fail("Text extraction failed.", Now);
        document.CanReprocess.ShouldBeTrue();

        document.Requeue();
        document.StartProcessing();
        document.CompleteExtraction(3, Now);

        document.Status.ShouldBe(DocumentStatus.ReadyForReview);
        document.FailureReason.ShouldBeNull();
    }

    [Fact]
    public void A_document_still_waiting_for_processing_cannot_be_requeued()
    {
        var document = NewDocument();

        var ex = Should.Throw<DomainValidationException>(document.Requeue);

        ex.Errors.ShouldContainKey(nameof(Document.Status));
    }

    [Fact]
    public void A_document_whose_review_has_not_started_can_be_processed_again()
    {
        var document = NewDocument();
        document.StartProcessing();
        document.CompleteExtraction(3, Now);

        document.Requeue();

        document.Status.ShouldBe(DocumentStatus.Uploaded);
        document.ProcessedAtUtc.ShouldBeNull();
    }

    [Theory]
    [InlineData(DocumentStatus.Uploaded, false, false)]
    [InlineData(DocumentStatus.Processing, false, false)]
    [InlineData(DocumentStatus.ReadyForReview, true, true)]
    [InlineData(DocumentStatus.InReview, true, false)]
    [InlineData(DocumentStatus.Submitted, false, false)]
    [InlineData(DocumentStatus.Approved, false, false)]
    [InlineData(DocumentStatus.Returned, true, false)]
    [InlineData(DocumentStatus.Exported, false, false)]
    [InlineData(DocumentStatus.Failed, false, true)]
    public void Review_and_reprocessing_depend_on_the_status(DocumentStatus status, bool canReview, bool canReprocess)
    {
        var document = NewDocument();
        typeof(Document).GetProperty(nameof(Document.Status))!.SetValue(document, status);

        document.CanReview.ShouldBe(canReview);
        document.CanReprocess.ShouldBe(canReprocess);
    }

    [Theory]
    [InlineData(DocumentStatus.ReadyForReview, DocumentStatus.InReview)]
    [InlineData(DocumentStatus.InReview, DocumentStatus.InReview)]
    [InlineData(DocumentStatus.Returned, DocumentStatus.Returned)]
    public void The_first_decision_starts_the_review(DocumentStatus before, DocumentStatus after)
    {
        Document.StatusAfterDecision(before).ShouldBe(after);
    }

    [Fact]
    public void A_document_that_is_ready_cannot_be_processed_again_by_a_stray_job()
    {
        var document = NewDocument();
        document.StartProcessing();
        document.CompleteExtraction(3, Now);

        Should.Throw<InvalidOperationException>(document.StartProcessing);
    }
}

public sealed class ProcessingJobTests
{
    private static readonly DateTime Now = new(2027, 1, 20, 18, 0, 0, DateTimeKind.Utc);

    /// <summary>Claiming happens in SQL; this sets the attempt count the claim would have left.</summary>
    private static ProcessingJob JobAfterAttempts(int attempts)
    {
        var job = ProcessingJob.Create(1, ProcessingJobType.ExtractText, Now);
        typeof(ProcessingJob).GetProperty(nameof(ProcessingJob.Attempts))!.SetValue(job, attempts);
        return job;
    }

    [Fact]
    public void A_new_job_is_due_now()
    {
        var job = ProcessingJob.Create(1, ProcessingJobType.ExtractText, Now);

        job.Status.ShouldBe(ProcessingJobStatus.Pending);
        job.NextAttemptAtUtc.ShouldBe(Now);
        job.Attempts.ShouldBe(0);
    }

    [Fact]
    public void A_failed_attempt_is_retried_with_a_growing_delay()
    {
        var job = JobAfterAttempts(2);

        job.FailAttempt("IOException", maxAttempts: 3, Now).ShouldBeTrue();

        job.Status.ShouldBe(ProcessingJobStatus.Pending);
        job.NextAttemptAtUtc.ShouldBe(Now.AddSeconds(40));
        job.LastError.ShouldBe("IOException");
    }

    [Fact]
    public void The_last_allowed_attempt_fails_the_job()
    {
        var job = JobAfterAttempts(3);

        job.FailAttempt("IOException", maxAttempts: 3, Now).ShouldBeFalse();

        job.Status.ShouldBe(ProcessingJobStatus.Failed);
        job.CompletedAtUtc.ShouldBe(Now);
    }

    [Fact]
    public void A_permanent_failure_is_not_retried()
    {
        var job = JobAfterAttempts(1);

        job.FailPermanently("Unreadable", Now);

        job.Status.ShouldBe(ProcessingJobStatus.Failed);
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 40)]
    [InlineData(3, 90)]
    public void Retry_delays_grow_quadratically(int attempts, int seconds)
    {
        ProcessingJob.RetryDelay(attempts).ShouldBe(TimeSpan.FromSeconds(seconds));
    }
}
