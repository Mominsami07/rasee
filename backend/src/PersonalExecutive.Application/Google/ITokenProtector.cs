namespace PersonalExecutive.Application.Google;

/// <summary>
/// Encrypts the OAuth tokens and PKCE verifiers before they reach the database (Data Protection,
/// implemented in Infrastructure). Only ciphertext is ever stored or logged.
/// </summary>
public interface ITokenProtector
{
    string Protect(string plaintext);

    /// <summary>Decrypts; throws <see cref="TokenUnprotectException"/> when the value cannot be read.</summary>
    string Unprotect(string protectedText);
}

/// <summary>A stored value could not be decrypted (a different key ring, or corrupt data).</summary>
public sealed class TokenUnprotectException : Exception
{
    public TokenUnprotectException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
