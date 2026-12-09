using System.Security.Cryptography;
using System.Text;

namespace PersonalExecutive.Application.Google;

/// <summary>
/// PKCE (RFC 7636) as Google requires it: a random <c>code_verifier</c> and its
/// <c>code_challenge</c> = BASE64URL(SHA256(ASCII(verifier))), always with
/// <c>code_challenge_method=S256</c> (<c>docs/GOOGLE_API.md</c>).
/// </summary>
public static class Pkce
{
    /// <summary>Method name sent as <c>code_challenge_method</c>.</summary>
    public const string Method = "S256";

    /// <summary>A verifier of 64 random bytes, base64url without padding (43–128 chars are allowed).</summary>
    public static string CreateCodeVerifier() => Base64UrlEncode(RandomNumberGenerator.GetBytes(64));

    /// <summary>BASE64URL(SHA256(ASCII(verifier))), no padding.</summary>
    public static string CreateCodeChallenge(string codeVerifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(codeVerifier);
        return Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
    }

    /// <summary>base64url without padding, as every OAuth value here needs it.</summary>
    public static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
