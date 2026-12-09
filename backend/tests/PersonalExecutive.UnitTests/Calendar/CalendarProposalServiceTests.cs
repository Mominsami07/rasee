using PersonalExecutive.Application.Calendar;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Calendar;
using PersonalExecutive.Infrastructure.Calendar;
using PersonalExecutive.UnitTests.Assistant;
using PersonalExecutive.UnitTests.Google;
using PersonalExecutive.UnitTests.TestDoubles;

namespace PersonalExecutive.UnitTests.Calendar;

/// <summary>
/// <see cref="CalendarProposalService"/>: validation (all field errors at once), the approval gate
/// (created only after Google's 2xx or a confirmed existing event, failed otherwise), the 409
/// resolution, the unknown outcome, the single-use claim, and the conflict hint.
/// </summary>
public sealed class CalendarProposalServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 24, 9, 0, 0, TimeSpan.FromHours(1));

    private readonly FakeCalendarProposalRepository _proposals = new();
    private readonly ScriptedCalendarClient _client = new();
    private readonly FakeAuditLog _audit = new();
    private readonly TestClock _clock = new(Now);
    private readonly TestLogger<CalendarProposalService> _logger = new();
    private readonly CalendarProposalService _service;

    public CalendarProposalServiceTests()
    {
        _service = new CalendarProposalService(
            _proposals,
            _client,
            _audit,
            _clock,
            new CalendarOptions { TimeZoneId = "Europe/Berlin" },
            _logger);
    }

    private static CalendarProposalRequest Request(
        string? summary = "Planning",
        string? description = null,
        string? location = null,
        DateTimeOffset? start = null,
        DateTimeOffset? end = null) =>
        new()
        {
            Summary = summary,
            Description = description,
            Location = location,
            Start = start ?? Now.AddDays(1),
            End = end ?? Now.AddDays(1).AddHours(1),
        };

    [Fact]
    public async Task Several_bad_fields_are_reported_at_once()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(
                Request(
                    summary: " ",
                    location: "Room\r\nBcc: attacker@example.com",
                    start: Now.AddDays(1).AddHours(2),
                    end: Now.AddDays(1)),
                CancellationToken.None));

        Assert.Contains("summary", exception.Errors.Keys);
        Assert.Contains("location", exception.Errors.Keys);
        Assert.Contains("end", exception.Errors.Keys);
        Assert.Empty(_proposals.Items);
    }

    [Fact]
    public async Task An_end_before_the_start_is_a_field_error()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(Request(start: Now.AddHours(2), end: Now.AddHours(1)), CancellationToken.None));

        Assert.Contains("end", exception.Errors.Keys);
    }

    [Fact]
    public async Task More_than_24_hours_is_a_field_error()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(Request(start: Now.AddHours(1), end: Now.AddHours(26)), CancellationToken.None));

        Assert.Contains("end", exception.Errors.Keys);
    }

    [Fact]
    public async Task A_line_break_in_the_summary_is_a_field_error()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(Request(summary: "Plan\nInjected: yes"), CancellationToken.None));

        Assert.Contains("summary", exception.Errors.Keys);
    }

    [Fact]
    public async Task A_start_more_than_two_years_ahead_is_a_field_error()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(Request(start: Now.AddDays(2 * 365 + 1), end: Now.AddDays(2 * 365 + 1).AddHours(1)), CancellationToken.None));

        Assert.Contains("start", exception.Errors.Keys);
    }

    [Fact]
    public async Task The_json_type_errors_of_the_body_reader_are_merged_with_the_semantic_ones()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _service.CreateAsync(
                Request(summary: "", start: null, end: Now),
                CancellationToken.None,
                new Dictionary<string, string[]> { ["start"] = ["start must be an ISO 8601 date-time string or null."] }));

        // start is reported once (the binding error), summary and end by the validator.
        Assert.StartsWith("start must be", Assert.Single(exception.Errors["start"]), StringComparison.Ordinal);
        Assert.Contains("summary", exception.Errors.Keys);
        Assert.Contains("end", exception.Errors.Keys);
    }

    [Fact]
    public async Task A_created_proposal_is_only_stored_nothing_goes_to_google()
    {
        var created = await _service.CreateAsync(Request(description: "Agenda", location: "Room 1"), CancellationToken.None);

        Assert.Equal(CalendarProposalStatus.Proposed, created.Status);
        Assert.Equal("Europe/Berlin", created.TimeZone);
        Assert.Equal("user", created.Source);
        Assert.Null(created.GoogleEventId);
        Assert.Single(_proposals.Items);
        Assert.Empty(_client.Inserts);
    }

    [Fact]
    public async Task An_approve_creates_the_event_and_answers_with_the_honest_message()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        _client.InsertResponse = new CalendarEvent("created-id", "confirmed", "Planning", null, null, Now, Now.AddHours(1), false, "opaque", null, true, "https://calendar.example.test/e");

        var result = await _service.ApproveAsync(created.Id, CancellationToken.None);

        var response = Assert.IsType<CalendarProposalDecisionResponse>(result.Response);
        Assert.Equal(CalendarProposalStatus.Created, response.Status);
        Assert.Equal("created-id", response.GoogleEventId);
        Assert.Equal(CalendarProposalService.CreatedMessage, response.Message);
        Assert.Equal("Event created in your Google Calendar. No invitations were sent.", response.Message);

        var insert = Assert.Single(_client.Inserts);
        Assert.Equal(created.Id.ToString("N"), insert.Id);
        Assert.Equal("Europe/Berlin", insert.TimeZone);

        Assert.Contains(_audit.Entries, entry =>
            entry.Action == "calendar.event.created"
            && entry.Target == created.Id.ToString()
            && entry.Details!.Contains("created-id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_google_500_on_approve_marks_it_failed_and_the_answer_does_not_claim_success()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        _client.InsertFailure = new CalendarUnavailableException();

        var result = await _service.ApproveAsync(created.Id, CancellationToken.None);

        var response = Assert.IsType<CalendarProposalDecisionResponse>(result.Response);
        Assert.Equal(CalendarProposalStatus.Failed, response.Status);
        Assert.Null(response.GoogleEventId);
        Assert.Equal("calendar_unavailable", response.ErrorCode);
        Assert.Equal(CalendarProposalService.FailedMessage, response.Message);
        Assert.DoesNotContain("Event created", response.Message, StringComparison.Ordinal);
        Assert.Equal(CalendarProposalStatus.Failed, Assert.Single(_proposals.Items).Status);
    }

    [Fact]
    public async Task A_409_whose_event_exists_is_recorded_as_created()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        var existing = new CalendarEvent(created.Id.ToString("N"), "confirmed", "Planning", null, null, Now, Now.AddHours(1), false, "opaque", null, true, "https://calendar.example.test/e");
        _client.InsertFailure = new CalendarEventAlreadyExistsException(created.Id.ToString("N"));
        _client.GetResponse = existing;

        var result = await _service.ApproveAsync(created.Id, CancellationToken.None);

        var response = Assert.IsType<CalendarProposalDecisionResponse>(result.Response);
        Assert.Equal(CalendarProposalStatus.Created, response.Status);
        Assert.Equal(existing.Id, response.GoogleEventId);
        Assert.Equal(CalendarProposalService.CreatedMessage, response.Message);
    }

    [Fact]
    public async Task A_409_whose_event_is_missing_is_conflict_unresolved()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        _client.InsertFailure = new CalendarEventAlreadyExistsException(created.Id.ToString("N"));
        _client.GetResponse = null;

        var result = await _service.ApproveAsync(created.Id, CancellationToken.None);

        var response = Assert.IsType<CalendarProposalDecisionResponse>(result.Response);
        Assert.Equal(CalendarProposalStatus.Failed, response.Status);
        Assert.Equal("conflict_unresolved", response.ErrorCode);
        Assert.Null(response.GoogleEventId);
    }

    [Fact]
    public async Task An_unexpected_exception_is_failed_unknown_outcome_and_rethrown()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        _client.InsertFailure = new InvalidOperationException("boom");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ApproveAsync(created.Id, CancellationToken.None));

        var stored = Assert.Single(_proposals.Items);
        Assert.Equal(CalendarProposalStatus.Failed, stored.Status);
        Assert.Equal("unknown_outcome", stored.ErrorCode);
    }

    [Fact]
    public async Task A_cancellation_is_failed_cancelled_and_rethrown()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        _client.InsertFailure = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => _service.ApproveAsync(created.Id, CancellationToken.None));

        var stored = Assert.Single(_proposals.Items);
        Assert.Equal(CalendarProposalStatus.Failed, stored.Status);
        Assert.Equal("cancelled", stored.ErrorCode);
    }

    [Fact]
    public async Task A_double_approve_is_409_and_inserts_exactly_once()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);

        var first = await _service.ApproveAsync(created.Id, CancellationToken.None);
        var second = await _service.ApproveAsync(created.Id, CancellationToken.None);

        Assert.NotNull(first.Response);
        Assert.Equal(CalendarProposalFailure.NotProposed, second.Failure);
        Assert.Single(_client.Inserts);
    }

    [Fact]
    public async Task An_approve_after_a_reject_is_409_and_inserts_nothing()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);

        await _service.RejectAsync(created.Id, CancellationToken.None);
        var result = await _service.ApproveAsync(created.Id, CancellationToken.None);

        Assert.Equal(CalendarProposalFailure.NotProposed, result.Failure);
        Assert.Empty(_client.Inserts);
    }

    [Fact]
    public async Task An_unknown_id_is_not_found()
    {
        Assert.Equal(CalendarProposalFailure.NotFound, (await _service.ApproveAsync(Guid.NewGuid(), CancellationToken.None)).Failure);
        Assert.Equal(CalendarProposalFailure.NotFound, (await _service.RejectAsync(Guid.NewGuid(), CancellationToken.None)).Failure);
    }

    [Fact]
    public async Task An_edit_after_a_decision_is_409()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);
        await _service.RejectAsync(created.Id, CancellationToken.None);

        await Assert.ThrowsAsync<CalendarProposalNotProposedException>(() =>
            _service.UpdateAsync(created.Id, Request(summary: "Edited"), CancellationToken.None));
    }

    [Fact]
    public async Task An_edit_of_a_proposed_proposal_changes_it()
    {
        var created = await _service.CreateAsync(Request(), CancellationToken.None);

        var updated = await _service.UpdateAsync(
            created.Id,
            Request(summary: "Edited", location: "Room 2", start: Now.AddDays(2), end: Now.AddDays(2).AddHours(2)),
            CancellationToken.None);

        Assert.NotNull(updated);
        Assert.Equal("Edited", updated.Summary);
        Assert.Equal("Room 2", updated.Location);
        Assert.Equal("proposed", updated.Status.ToString().ToLowerInvariant());
    }

    [Fact]
    public async Task A_proposal_lists_the_busy_overlapping_events_and_ignores_free_ones()
    {
        var busy = new CalendarEvent("busy", "confirmed", "Busy meeting", null, null, Now.AddDays(1), Now.AddDays(1).AddHours(1), false, "opaque", null, false, null);
        var free = new CalendarEvent("free", "confirmed", "Focus", null, null, Now.AddDays(1), Now.AddDays(1).AddHours(1), false, "transparent", null, false, null);
        _client.ListResponse = [busy, free];

        var created = await _service.CreateAsync(Request(), CancellationToken.None);

        var conflict = Assert.Single(created.ConflictsWith);
        Assert.Equal("busy", conflict.Id);
        Assert.Equal("Busy meeting", conflict.Summary);
        Assert.Equal(ProposalConflictCheck.Checked, created.ConflictCheck);
    }

    [Fact]
    public async Task When_calendar_is_unavailable_the_conflict_check_is_unavailable_and_the_list_is_empty()
    {
        _client.ListFailure = new CalendarUnavailableException();

        var created = await _service.CreateAsync(Request(), CancellationToken.None);

        Assert.Empty(created.ConflictsWith);
        Assert.Equal(ProposalConflictCheck.Unavailable, created.ConflictCheck);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-5)]
    public async Task The_stored_start_and_end_are_utc_whatever_the_input_offset(int offsetHours)
    {
        var offset = TimeSpan.FromHours(offsetHours);
        var start = new DateTimeOffset(2026, 12, 9, 10, 0, 0, offset);
        var end = start.AddHours(1);
        var asserting = new AssertingCalendarProposalRepository();
        var service = new CalendarProposalService(
            asserting,
            _client,
            _audit,
            // The real clock is always UTC (TimeProvider.GetUtcNow): the stamps must be too.
            new TestClock(Now.ToUniversalTime()),
            new CalendarOptions { TimeZoneId = "Europe/Berlin" },
            _logger);

        var created = await service.CreateAsync(Request(start: start, end: end), CancellationToken.None);

        var stored = Assert.Single(asserting.Items);
        Assert.Equal(TimeSpan.Zero, stored.Start.Offset);
        Assert.Equal(TimeSpan.Zero, stored.End.Offset);
        Assert.Equal(start.UtcDateTime, stored.Start.UtcDateTime);
        Assert.Equal(end.UtcDateTime, stored.End.UtcDateTime);

        // The response is the same instant, shown in the calendar's zone.
        var berlin = new CalendarOptions { TimeZoneId = "Europe/Berlin" }.ResolveTimeZone();
        Assert.Equal(start.ToUniversalTime(), created.Start.ToUniversalTime());
        Assert.Equal(berlin.GetUtcOffset(created.Start), created.Start.Offset);

        await service.UpdateAsync(
            created.Id,
            Request(start: start.AddDays(1), end: end.AddDays(1)),
            CancellationToken.None);

        Assert.Equal(TimeSpan.Zero, stored.Start.Offset);
        Assert.Equal(TimeSpan.Zero, stored.End.Offset);
    }

    [Fact]
    public async Task The_logs_never_contain_the_summary_or_description()
    {
        var created = await _service.CreateAsync(
            Request(summary: "Secret summit", description: "Secret plan"),
            CancellationToken.None);
        await _service.ApproveAsync(created.Id, CancellationToken.None);

        Assert.NotEmpty(_logger.Messages);
        foreach (var message in _logger.Messages)
        {
            Assert.DoesNotContain("Secret summit", message, StringComparison.Ordinal);
            Assert.DoesNotContain("Secret plan", message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// In-memory <see cref="ICalendarProposalRepository"/> with the same single-use rule as the SQL
    /// implementation: only a row in the expected status can be transitioned, once.
    /// </summary>
    private sealed class FakeCalendarProposalRepository : ICalendarProposalRepository
    {
        public List<CalendarEventProposal> Items { get; } = [];

        public Task AddAsync(CalendarEventProposal proposal, CancellationToken cancellationToken)
        {
            Items.Add(proposal);
            return Task.CompletedTask;
        }

        public Task<CalendarEventProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

        public Task<IReadOnlyList<CalendarEventProposal>> ListAsync(CalendarProposalStatus? status, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CalendarEventProposal>>(
                Items.Where(item => status == null || item.Status == status).ToArray());

        public Task<CalendarEventProposal?> GetBySourceRefAsync(string sourceRef, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(item => item.SourceRef == sourceRef));

        public Task<IReadOnlyList<CalendarEventProposal>> ListBySourceRefsAsync(
            IReadOnlyCollection<string> sourceRefs,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CalendarEventProposal>>(
                Items.Where(item => item.SourceRef != null && sourceRefs.Contains(item.SourceRef)).ToArray());

        public Task<bool> TryTransitionAsync(
            Guid id,
            CalendarProposalStatus expected,
            CalendarProposalStatus next,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var item = Items.FirstOrDefault(candidate => candidate.Id == id && candidate.Status == expected);
            if (item is null)
            {
                return Task.FromResult(false);
            }

            item.Status = next;
            item.UpdatedAtUtc = now;
            return Task.FromResult(true);
        }

        public Task SetOutcomeAsync(
            Guid id,
            CalendarProposalStatus status,
            string? googleEventId,
            string? htmlLink,
            string? errorCode,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var item = Items.Single(candidate => candidate.Id == id);
            item.Status = status;
            item.GoogleEventId = googleEventId;
            item.HtmlLink = htmlLink;
            item.ErrorCode = errorCode;
            item.UpdatedAtUtc = now;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// In-memory repository that fails the test when a non-UTC instant reaches the store (Npgsql
    /// cannot write one to <c>timestamptz</c>).
    /// </summary>
    private sealed class AssertingCalendarProposalRepository : ICalendarProposalRepository
    {
        public List<CalendarEventProposal> Items { get; } = [];

        public Task AddAsync(CalendarEventProposal proposal, CancellationToken cancellationToken)
        {
            AssertUtc(proposal);
            Items.Add(proposal);
            return Task.CompletedTask;
        }

        public Task<CalendarEventProposal?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

        public Task<IReadOnlyList<CalendarEventProposal>> ListAsync(CalendarProposalStatus? status, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CalendarEventProposal>>(
                Items.Where(item => status == null || item.Status == status).ToArray());

        public Task<CalendarEventProposal?> GetBySourceRefAsync(string sourceRef, CancellationToken cancellationToken) =>
            Task.FromResult(Items.FirstOrDefault(item => item.SourceRef == sourceRef));

        public Task<IReadOnlyList<CalendarEventProposal>> ListBySourceRefsAsync(
            IReadOnlyCollection<string> sourceRefs,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CalendarEventProposal>>(
                Items.Where(item => item.SourceRef != null && sourceRefs.Contains(item.SourceRef)).ToArray());

        public Task<bool> TryTransitionAsync(
            Guid id,
            CalendarProposalStatus expected,
            CalendarProposalStatus next,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var item = Items.FirstOrDefault(candidate => candidate.Id == id && candidate.Status == expected);
            if (item is null)
            {
                return Task.FromResult(false);
            }

            item.Status = next;
            item.UpdatedAtUtc = now;
            return Task.FromResult(true);
        }

        public Task SetOutcomeAsync(
            Guid id,
            CalendarProposalStatus status,
            string? googleEventId,
            string? htmlLink,
            string? errorCode,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var item = Items.Single(candidate => candidate.Id == id);
            item.Status = status;
            item.GoogleEventId = googleEventId;
            item.HtmlLink = htmlLink;
            item.ErrorCode = errorCode;
            item.UpdatedAtUtc = now;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            foreach (var item in Items)
            {
                AssertUtc(item);
            }

            return Task.CompletedTask;
        }

        private static void AssertUtc(CalendarEventProposal proposal)
        {
            Assert.Equal(TimeSpan.Zero, proposal.Start.Offset);
            Assert.Equal(TimeSpan.Zero, proposal.End.Offset);
            Assert.Equal(TimeSpan.Zero, proposal.CreatedAtUtc.Offset);
            Assert.Equal(TimeSpan.Zero, proposal.UpdatedAtUtc.Offset);
        }
    }

    /// <summary>Scripted <see cref="ICalendarClient"/> recording the inserts.</summary>
    private sealed class ScriptedCalendarClient : ICalendarClient
    {
        public string Mode => CalendarModes.Fake;

        public List<CalendarEventInsert> Inserts { get; } = [];

        public IReadOnlyList<CalendarEvent> ListResponse { get; set; } = [];

        public Exception? ListFailure { get; set; }

        public Exception? InsertFailure { get; set; }

        public CalendarEvent? InsertResponse { get; set; }

        public CalendarEvent? GetResponse { get; set; }

        public Task<IReadOnlyList<CalendarEvent>> ListEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            ListFailure is { } failure
                ? Task.FromException<IReadOnlyList<CalendarEvent>>(failure)
                : Task.FromResult(ListResponse);

        public Task<CalendarEvent> InsertEventAsync(CalendarEventInsert insert, CancellationToken cancellationToken)
        {
            Inserts.Add(insert);
            return InsertFailure is { } failure
                ? Task.FromException<CalendarEvent>(failure)
                : Task.FromResult(InsertResponse ?? new CalendarEvent(
                    insert.Id, "confirmed", insert.Summary, insert.Description, insert.Location,
                    insert.Start, insert.End, false, "opaque", null, true, null));
        }

        public Task<CalendarEvent?> GetEventAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(GetResponse);
    }
}
