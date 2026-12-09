using PersonalExecutive.Application.Gmail;
using PersonalExecutive.Infrastructure.Gmail;

namespace PersonalExecutive.UnitTests.Gmail;

/// <summary>
/// The synthetic Gmail client: its full messages carry the headers Gmail puts on the top-level
/// payload (From, To, Subject, Date, Message-ID), so the message detail, the thread and the email
/// AI see a sender and a subject in fake mode, the same ones the list shows.
/// </summary>
public sealed class FakeGmailClientTests
{
    [Fact]
    public async Task Every_fake_message_has_a_sender_a_subject_and_a_message_id_in_full_format()
    {
        var client = new FakeGmailClient();

        foreach (var message in client.Messages)
        {
            var detail = await client.GetMessageAsync(message.Id, CancellationToken.None);
            Assert.NotNull(detail);

            Assert.False(string.IsNullOrWhiteSpace(detail.From.Address), $"{message.Id} has no sender address.");
            Assert.False(string.IsNullOrWhiteSpace(detail.Subject), $"{message.Id} has no subject.");
            Assert.False(string.IsNullOrWhiteSpace(detail.MessageIdHeader), $"{message.Id} has no Message-ID header.");

            // The list (metadata format) and the full message agree on the sender and the subject.
            var listItem = GmailPayloadMapper.ToListItem(GmailPayloadMapper.ParseMessage(message.MetadataJson));
            Assert.Equal(listItem.From, detail.From);
            Assert.Equal(listItem.Subject, detail.Subject);
        }
    }

    [Fact]
    public async Task The_inbox_list_shows_the_same_sender_and_subject_as_the_full_messages()
    {
        var client = new FakeGmailClient();

        var inbox = await client.ListMessagesAsync(new GmailListQuery(MaxResults: 50), CancellationToken.None);
        Assert.NotEmpty(inbox.Items);

        foreach (var item in inbox.Items)
        {
            var detail = await client.GetMessageAsync(item.Id, CancellationToken.None);
            Assert.NotNull(detail);
            Assert.Equal(item.From.Address, detail.From.Address);
            Assert.Equal(item.Subject, detail.Subject);
        }
    }

    [Fact]
    public async Task A_thread_returns_a_sender_and_a_subject_on_every_message()
    {
        var client = new FakeGmailClient();

        var thread = await client.GetThreadAsync("thr000000000008", CancellationToken.None);
        Assert.NotNull(thread);

        // Three messages plus the injection reply.
        Assert.Equal(4, thread.Messages.Count);
        Assert.All(thread.Messages, message =>
        {
            Assert.False(string.IsNullOrWhiteSpace(message.From.Address));
            Assert.False(string.IsNullOrWhiteSpace(message.Subject));
        });
    }
}
