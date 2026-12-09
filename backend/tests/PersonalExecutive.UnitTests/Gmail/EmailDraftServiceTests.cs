using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Domain.Gmail;
using PersonalExecutive.UnitTests.Assistant;
using PersonalExecutive.UnitTests.Tasks;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The draft approval gate: only a proposed draft can be edited, approved or rejected, an approve
/// claims the draft before calling Gmail (so a double approve creates nothing), a Gmail failure is
/// reported honestly as failed, and the logs never carry the subject, the body or the address.
/// </summary>
public sealed class EmailDraftServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static EmailDraft Draft(EmailDraftStatus status = EmailDraftStatus.Proposed) => new()
    {
        Id = Guid.NewGuid(),
        ThreadId = "t1",
        InReplyToMessageId = "m1",
        InReplyToMessageIdHeader = "<original@example.com>",
        To = "jane.roe@example.com",
        Subject = "Re: Quarterly plan",
        Body = "Thanks, I will look at it.",
        Status = status,
        CreatedAtUtc = Now,
        UpdatedAtUtc = Now,
    };

    private static (EmailDraftService Service, FakeEmailDraftRepository Repository, TestGmailClient Client, FakeAuditLog Audit, TestLogger<EmailDraftService> Logger) Create(
        EmailDraft? draft = null)
    {
        var repository = new FakeEmailDraftRepository();
        if (draft is not null)
        {
            repository.Items.Add(draft);
        }

        var client = new TestGmailClient().With(EmailSamples.Message());
        var audit = new FakeAuditLog();
        var logger = new TestLogger<EmailDraftService>();
        var service = new EmailDraftService(repository, client, audit, new FakeClock(Now, new DateOnly(2026, 12, 8)), logger);
        return (service, repository, client, audit, logger);
    }

    [Fact]
    public async Task Approve_creates_the_draft_and_says_it_was_not_sent()
    {
        var draft = Draft();
        var (service, repository, client, audit, _) = Create(draft);

        var result = await service.ApproveAsync(draft.Id, CancellationToken.None);

        Assert.Equal(EmailDraftStatus.Created, result.Response!.Status);
        Assert.Equal("gmail-draft-1", result.Response.GmailDraftId);
        Assert.Equal("Draft saved in Gmail. It was not sent.", result.Response.Message);
        Assert.Null(result.Response.ErrorCode);
        Assert.Equal(1, client.DraftCount);

        // The call used the stored values, including the Message-ID for In-Reply-To.
        var created = Assert.Single(client.CreatedDrafts);
        Assert.Equal("jane.roe@example.com", created.To);
        Assert.Equal("<original@example.com>", created.InReplyTo);
        Assert.Equal("t1", created.ThreadId);

        Assert.Equal(EmailDraftStatus.Created, repository.Items[0].Status);
        Assert.Equal("gmail-draft-1", repository.Items[0].GmailDraftId);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal("gmail.draft.created", entry.Action);
        Assert.Equal(draft.Id.ToString(), entry.Target);
    }

    [Fact]
    public async Task A_gmail_failure_marks_the_draft_failed_and_never_claims_success()
    {
        var draft = Draft();
        var (service, repository, client, audit, _) = Create(draft);
        client.DraftFailure = new GmailDraftException("gmail_500");

        var result = await service.ApproveAsync(draft.Id, CancellationToken.None);

        Assert.Equal(EmailDraftStatus.Failed, result.Response!.Status);
        Assert.Null(result.Response.GmailDraftId);
        Assert.Equal("gmail_500", result.Response.ErrorCode);
        Assert.Equal("The draft was not created in Gmail.", result.Response.Message);
        Assert.Equal(EmailDraftStatus.Failed, repository.Items[0].Status);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task A_gmail_unavailable_failure_is_failed_too()
    {
        var draft = Draft();
        var (service, repository, client, _, _) = Create(draft);
        client.DraftFailure = new GmailUnavailableException();

        var result = await service.ApproveAsync(draft.Id, CancellationToken.None);

        Assert.Equal(EmailDraftStatus.Failed, result.Response!.Status);
        Assert.Equal(nameof(GmailUnavailableException), result.Response.ErrorCode);
        Assert.Equal(EmailDraftStatus.Failed, repository.Items[0].Status);
    }

    [Fact]
    public async Task An_unclassified_gmail_failure_marks_the_draft_failed_with_unknown_outcome()
    {
        var draft = Draft();
        var (service, repository, client, audit, _) = Create(draft);
        client.DraftFailure = new InvalidOperationException("SECRET failure detail");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApproveAsync(draft.Id, CancellationToken.None));

        // The row never stays approving: it is failed with a fixed code, never the message.
        Assert.Equal(EmailDraftStatus.Failed, repository.Items[0].Status);
        Assert.Equal("unknown_outcome", repository.Items[0].ErrorCode);
        Assert.Null(repository.Items[0].GmailDraftId);
        Assert.Empty(audit.Entries);
        Assert.Equal(1, client.DraftCount);
    }

    [Fact]
    public async Task A_cancelled_gmail_call_marks_the_draft_failed_with_cancelled()
    {
        var draft = Draft();
        var (service, repository, client, audit, _) = Create(draft);
        client.DraftFailure = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.ApproveAsync(draft.Id, CancellationToken.None));

        Assert.Equal(EmailDraftStatus.Failed, repository.Items[0].Status);
        Assert.Equal("cancelled", repository.Items[0].ErrorCode);
        Assert.Null(repository.Items[0].GmailDraftId);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task A_double_approve_is_409_and_calls_gmail_once()
    {
        var draft = Draft();
        var (service, _, client, _, _) = Create(draft);

        var first = await service.ApproveAsync(draft.Id, CancellationToken.None);
        var second = await service.ApproveAsync(draft.Id, CancellationToken.None);

        Assert.NotNull(first.Response);
        Assert.Equal(EmailDraftFailure.NotProposed, second.Failure);
        Assert.Equal(1, client.DraftCount);
    }

    [Fact]
    public async Task Two_parallel_approves_create_exactly_one_gmail_draft()
    {
        var draft = Draft();
        var (service, _, client, _, _) = Create(draft);

        // Both requests overlap: the first one holds the Gmail call open while the second runs.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.DraftGate = gate;

        var first = service.ApproveAsync(draft.Id, CancellationToken.None);
        var second = service.ApproveAsync(draft.Id, CancellationToken.None);
        gate.SetResult();
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, client.DraftCount);
        Assert.Single(results, result => result.Response is not null);
        Assert.Single(results, result => result.Failure == EmailDraftFailure.NotProposed);
    }

    [Fact]
    public async Task Reject_then_approve_is_409_and_nothing_is_created()
    {
        var draft = Draft();
        var (service, _, client, audit, _) = Create(draft);

        var rejected = await service.RejectAsync(draft.Id, CancellationToken.None);
        var approve = await service.ApproveAsync(draft.Id, CancellationToken.None);

        Assert.Equal(EmailDraftStatus.Rejected, rejected.Response!.Status);
        Assert.Equal(EmailDraftFailure.NotProposed, approve.Failure);
        Assert.Equal(0, client.DraftCount);
        Assert.Equal("gmail.draft.rejected", Assert.Single(audit.Entries).Action);
    }

    [Fact]
    public async Task An_unknown_draft_is_not_found()
    {
        var (service, _, _, _, _) = Create();

        Assert.Equal(EmailDraftFailure.NotFound, (await service.ApproveAsync(Guid.NewGuid(), CancellationToken.None)).Failure);
        Assert.Equal(EmailDraftFailure.NotFound, (await service.RejectAsync(Guid.NewGuid(), CancellationToken.None)).Failure);
        Assert.Null(await service.GetAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Null(await service.UpdateAsync(Guid.NewGuid(), new UpdateEmailDraftRequest(), CancellationToken.None));
    }

    [Fact]
    public async Task An_approved_draft_cannot_be_edited()
    {
        var draft = Draft(EmailDraftStatus.Created);
        var (service, _, _, _, _) = Create(draft);

        await Assert.ThrowsAsync<EmailDraftNotProposedException>(() => service.UpdateAsync(
            draft.Id,
            new UpdateEmailDraftRequest { To = "jane@example.com", Subject = "New", Body = "New body" },
            CancellationToken.None));
    }

    [Fact]
    public async Task A_proposed_draft_can_be_edited()
    {
        var draft = Draft();
        var (service, repository, _, _, _) = Create(draft);

        var updated = await service.UpdateAsync(
            draft.Id,
            new UpdateEmailDraftRequest { To = "sam@example.com", Subject = "Re: other", Body = "Edited body" },
            CancellationToken.None);

        Assert.Equal("sam@example.com", updated!.To);
        Assert.Equal("Edited body", repository.Items[0].Body);
    }

    [Fact]
    public async Task The_edit_reports_every_bad_field_at_once()
    {
        var draft = Draft();
        var (service, _, _, _, _) = Create(draft);

        var exception = await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(
            draft.Id,
            new UpdateEmailDraftRequest
            {
                To = "not-an-address",
                Subject = "Subject\r\nBcc: attacker@example.com",
                Body = new string('b', EmailDraftLimits.BodyMaxLength + 1),
            },
            CancellationToken.None));

        Assert.True(exception.Errors.ContainsKey("to"));
        Assert.True(exception.Errors.ContainsKey("subject"));
        Assert.True(exception.Errors.ContainsKey("body"));
    }

    [Theory]
    [InlineData("a@example.com\r\nBcc: b@example.com")]
    [InlineData("a@example.com\nBcc: b@example.com")]
    public void A_cr_or_lf_in_the_recipient_is_rejected(string to)
    {
        var exception = Assert.Throws<ValidationException>(() =>
            EmailDraftValidators.ValidateDraft(to, "Subject", "Body"));

        Assert.True(exception.Errors.ContainsKey("to"));
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("a@b")]
    [InlineData("a@example.com, b@example.com")]
    [InlineData("Jane <jane@example.com>")]
    [InlineData("jane@example.com; sam@example.com")]
    public void Only_one_plain_email_address_is_accepted(string to)
    {
        Assert.Throws<ValidationException>(() => EmailDraftValidators.ValidateDraft(to, "Subject", "Body"));
        Assert.False(EmailDraftValidators.IsSingleEmailAddress(to));
    }

    [Fact]
    public void The_recipient_is_trimmed_before_it_is_checked()
    {
        var validated = EmailDraftValidators.ValidateDraft("  jane@example.com  ", "Subject", "Body");

        Assert.Equal("jane@example.com", validated.To);
    }

    [Fact]
    public void A_plain_address_is_accepted()
    {
        Assert.True(EmailDraftValidators.IsSingleEmailAddress("jane.roe@example.com"));
        var validated = EmailDraftValidators.ValidateDraft("jane.roe@example.com", "Subject", "Body");
        Assert.Equal("jane.roe@example.com", validated.To);
    }

    [Fact]
    public async Task The_draft_logs_never_contain_the_subject_the_body_or_the_address()
    {
        var draft = Draft();
        draft.Subject = "SECRET DRAFT SUBJECT";
        draft.Body = "SECRET DRAFT BODY";
        draft.To = "secret.recipient@example.com";
        var (service, _, _, _, logger) = Create(draft);

        await service.ApproveAsync(draft.Id, CancellationToken.None);

        Assert.NotEmpty(logger.Messages);
        foreach (var message in logger.Messages)
        {
            Assert.DoesNotContain("SECRET DRAFT SUBJECT", message, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET DRAFT BODY", message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret.recipient@example.com", message, StringComparison.Ordinal);
        }
    }
}
