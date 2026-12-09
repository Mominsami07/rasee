using Microsoft.AspNetCore.DataProtection;
using PersonalExecutive.Application.Google;

namespace PersonalExecutive.Infrastructure.Google;

/// <summary>
/// Encrypts OAuth tokens and PKCE verifiers with ASP.NET Core Data Protection (part of the shared
/// framework, so no package). One purpose string for every Google secret, so a value protected here
/// can never be unprotected by another subsystem.
/// <para>
/// The key ring lives in <c>Google:KeyRingPath</c> (outside the repository). In tests an ephemeral
/// provider is used instead, so nothing is written to disk.
/// </para>
/// </summary>
public sealed class DataProtectionTokenProtector : ITokenProtector
{
    public const string Purpose = "PersonalExecutive.GoogleTokens.v1";

    private readonly IDataProtector _protector;

    public DataProtectionTokenProtector(IDataProtectionProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _protector = provider.CreateProtector(Purpose);
    }

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        return _protector.Protect(plaintext);
    }

    public string Unprotect(string protectedText)
    {
        ArgumentNullException.ThrowIfNull(protectedText);

        try
        {
            return _protector.Unprotect(protectedText);
        }
        catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException)
        {
            // A different key ring or corrupt data: a typed failure, never a raw crypto message.
            throw new TokenUnprotectException(
                "The stored Google authorization cannot be read with the current key ring. Connect Google again.",
                exception);
        }
    }
}
