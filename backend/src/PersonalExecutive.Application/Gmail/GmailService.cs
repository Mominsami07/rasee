using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Application.Gmail;

/// <summary>
/// The Gmail reads as the API uses them: every response carries the client's mode, and each
/// message or thread opened is audited (<c>gmail.read</c>, the id only: never a subject, an
/// address or a snippet).
/// <para>
/// The profile sync stores the account address on the Google connection row (S3-01 left it null
/// because the OAuth scopes do not reveal it), so <c>/api/google/status</c> can report it. It runs
/// only after a successful list, and only when the stored connection has no address yet: a list
/// failure is reported as the list's own problem, and a profile failure never fails the read.
/// </para>
/// </summary>
public interface IGmailService
{
    Task<GmailListResponse> ListAsync(GmailListQuery query, CancellationToken cancellationToken);

    Task<GmailMessageResponse?> GetMessageAsync(string id, CancellationToken cancellationToken);

    Task<GmailThreadResponse?> GetThreadAsync(string id, CancellationToken cancellationToken);
}

/// <summary>The <see cref="IGmailService"/> implementation (clients, audit trail, repositories).</summary>
public sealed class GmailService(
    IGmailClient client,
    IAuditLog auditLog,
    IGoogleConnectionRepository connections,
    IClock clock) : IGmailService
{
    /// <summary>The audit actor for a read the user asked for.</summary>
    public const string AuditActor = "user";

    /// <summary>The audit action of one opened message or thread.</summary>
    public const string AuditAction = "gmail.read";

    public async Task<GmailListResponse> ListAsync(GmailListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // The list comes first: its failure (503, 409) is the answer the user gets, with no other
        // Gmail call made before it.
        var result = await client.ListMessagesAsync(query, cancellationToken);
        var response = new GmailListResponse(client.Mode, result.Items, result.NextPageToken);

        await TrySyncProfileAsync(cancellationToken);
        return response;
    }

    public async Task<GmailMessageResponse?> GetMessageAsync(string id, CancellationToken cancellationToken)
    {
        var message = await client.GetMessageAsync(id, cancellationToken);
        if (message is null)
        {
            return null;
        }

        await AuditReadAsync("message", message.Id, cancellationToken);
        return new GmailMessageResponse(client.Mode, message);
    }

    public async Task<GmailThreadResponse?> GetThreadAsync(string id, CancellationToken cancellationToken)
    {
        var thread = await client.GetThreadAsync(id, cancellationToken);
        if (thread is null)
        {
            return null;
        }

        await AuditReadAsync("thread", thread.Id, cancellationToken);
        return new GmailThreadResponse(client.Mode, thread);
    }

    /// <summary>
    /// Fills the account address of the connection row, once: only when a connection exists and
    /// it has no address yet (so a normal inbox load makes no extra Gmail call). Best effort: every
    /// failure is swallowed, because the list itself already succeeded.
    /// </summary>
    private async Task TrySyncProfileAsync(CancellationToken cancellationToken)
    {
        try
        {
            var connection = await connections.GetAsync(cancellationToken);
            if (connection is null || !string.IsNullOrEmpty(connection.AccountEmail))
            {
                return;
            }

            var profile = await client.GetProfileAsync(cancellationToken);
            if (string.IsNullOrEmpty(profile.EmailAddress))
            {
                return;
            }

            connection.AccountEmail = profile.EmailAddress;
            connection.UpdatedAtUtc = clock.UtcNow;
            await connections.SaveAsync(connection, cancellationToken);
            await connections.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (
            exception is GmailUnavailableException
                or GoogleNotConfiguredException
                or GoogleReconnectRequiredException
                or GoogleTokenException)
        {
            // The address is a convenience: a failed read leaves the stored value alone and the
            // list request still answers with its own result.
        }
    }

    /// <summary>
    /// One entry per opened message or thread: the id only, no content, no address.
    /// </summary>
    private Task AuditReadAsync(string kind, string id, CancellationToken cancellationToken) =>
        auditLog.RecordAsync(
            new AuditEntry(AuditActor, AuditAction, id, "read", $$"""{"kind":"{{kind}}"}"""),
            cancellationToken);
}
