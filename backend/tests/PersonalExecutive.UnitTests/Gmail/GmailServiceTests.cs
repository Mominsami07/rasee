using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Domain.Google;
using PersonalExecutive.UnitTests.Assistant;
using PersonalExecutive.UnitTests.Google;
using PersonalExecutive.UnitTests.Tasks;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The <see cref="GmailService"/> profile sync: it runs only after a successful list and only when
/// the stored connection has no account address, so a normal inbox load makes one Gmail call.
/// </summary>
public sealed class GmailServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static GmailService CreateService(
        RecordingGmailClient client,
        FakeGoogleConnectionRepository connections) =>
        new(client, new FakeAuditLog(), connections, new FakeClock(Now, new DateOnly(2026, 12, 8)));

    private static FakeGoogleConnectionRepository ConnectionWith(string? accountEmail) =>
        new()
        {
            Item = new GoogleConnection
            {
                Id = Guid.NewGuid(),
                AccountEmail = accountEmail,
                Status = GoogleConnectionStatus.Connected,
                ConnectedAtUtc = Now,
                UpdatedAtUtc = Now,
            },
        };

    [Fact]
    public async Task Listing_with_a_stored_account_email_makes_no_profile_request()
    {
        var client = new RecordingGmailClient();
        var connections = ConnectionWith("stored.user@example.com");

        var response = await CreateService(client, connections).ListAsync(new GmailListQuery(), CancellationToken.None);

        Assert.Equal(GmailModes.Fake, response.Mode);
        Assert.Equal(["list"], client.Calls);
        Assert.Equal("stored.user@example.com", connections.Item!.AccountEmail);
        Assert.Equal(0, connections.SaveCount);
    }

    [Fact]
    public async Task Listing_without_an_account_email_reads_the_profile_after_the_list_and_stores_it()
    {
        var client = new RecordingGmailClient();
        var connections = ConnectionWith(accountEmail: null);

        await CreateService(client, connections).ListAsync(new GmailListQuery(), CancellationToken.None);

        Assert.Equal(["list", "profile"], client.Calls);
        Assert.Equal("demo.user@example.com", connections.Item!.AccountEmail);
        Assert.Equal(Now, connections.Item.UpdatedAtUtc);
        Assert.Equal(1, connections.SaveCount);
    }

    [Fact]
    public async Task Listing_without_a_connection_makes_no_profile_request()
    {
        var client = new RecordingGmailClient();
        var connections = new FakeGoogleConnectionRepository();

        await CreateService(client, connections).ListAsync(new GmailListQuery(), CancellationToken.None);

        Assert.Equal(["list"], client.Calls);
        Assert.Null(connections.Item);
    }

    [Fact]
    public async Task A_profile_failure_never_fails_the_list()
    {
        var client = new RecordingGmailClient { ProfileFailure = new GmailUnavailableException() };
        var connections = ConnectionWith(accountEmail: null);

        var response = await CreateService(client, connections).ListAsync(new GmailListQuery(), CancellationToken.None);

        Assert.Empty(response.Items);
        Assert.Equal(["list", "profile"], client.Calls);
        Assert.Null(connections.Item!.AccountEmail);
        Assert.Equal(0, connections.SaveCount);
    }

    [Fact]
    public async Task A_list_failure_is_reported_without_any_profile_request()
    {
        var client = new RecordingGmailClient { ListFailure = new GmailUnavailableException() };
        var connections = ConnectionWith(accountEmail: null);

        await Assert.ThrowsAsync<GmailUnavailableException>(() =>
            CreateService(client, connections).ListAsync(new GmailListQuery(), CancellationToken.None));

        Assert.Equal(["list"], client.Calls);
        Assert.Null(connections.Item!.AccountEmail);
    }

    /// <summary>An <see cref="IGmailClient"/> that records the calls it receives and can fail them.</summary>
    private sealed class RecordingGmailClient : IGmailClient
    {
        public string Mode => GmailModes.Fake;

        public List<string> Calls { get; } = [];

        public Exception? ListFailure { get; init; }

        public Exception? ProfileFailure { get; init; }

        public Task<GmailListResult> ListMessagesAsync(GmailListQuery query, CancellationToken cancellationToken)
        {
            Calls.Add("list");
            return ListFailure is null
                ? Task.FromResult(new GmailListResult([], null))
                : Task.FromException<GmailListResult>(ListFailure);
        }

        public Task<GmailMessageDetail?> GetMessageAsync(string id, CancellationToken cancellationToken)
        {
            Calls.Add("message");
            return Task.FromResult<GmailMessageDetail?>(null);
        }

        public Task<GmailThread?> GetThreadAsync(string id, CancellationToken cancellationToken)
        {
            Calls.Add("thread");
            return Task.FromResult<GmailThread?>(null);
        }

        public Task<GmailProfile> GetProfileAsync(CancellationToken cancellationToken)
        {
            Calls.Add("profile");
            return ProfileFailure is null
                ? Task.FromResult(new GmailProfile("demo.user@example.com"))
                : Task.FromException<GmailProfile>(ProfileFailure);
        }

        public Task<string> CreateDraftAsync(
            string to,
            string subject,
            string body,
            string? threadId,
            string? inReplyToMessageIdHeader,
            CancellationToken cancellationToken)
        {
            Calls.Add("draft");
            return Task.FromResult("draft-id");
        }
    }
}
