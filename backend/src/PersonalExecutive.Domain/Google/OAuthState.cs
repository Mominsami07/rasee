namespace PersonalExecutive.Domain.Google;

/// <summary>
/// One pending OAuth authorization: the random <c>state</c> the callback must echo, the PKCE
/// <c>code_verifier</c> (stored encrypted) that proves the callback comes from the same client,
/// and its 10-minute lifetime.
/// <para>
/// Single use: <see cref="Used"/> is set atomically by the callback, and a used or expired state is
/// rejected (a replayed callback never exchanges a code twice). Old rows are swept on each start.
/// </para>
/// </summary>
public sealed class OAuthState
{
    public Guid Id { get; set; }

    /// <summary>The random state value (base64url, 32+ random bytes); unique.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Ciphertext of the PKCE code verifier (never the plain value).</summary>
    public string EncryptedCodeVerifier { get; set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>True once a callback claimed it; a second callback with the same state is rejected.</summary>
    public bool Used { get; set; }
}
