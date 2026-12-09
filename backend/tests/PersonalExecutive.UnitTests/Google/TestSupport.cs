using Microsoft.AspNetCore.DataProtection;
using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Google;
using PersonalExecutive.Domain.Google;

namespace PersonalExecutive.UnitTests.Google;

/// <summary>A clock whose instant can be moved, for expiry tests.</summary>
internal sealed class TestClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>
/// Reversible fake "encryption" that wraps the value in a marker. Tests assert on what is stored
/// (the marked text, never the plain token) and the services see the original value back.
/// </summary>
internal sealed class FakeTokenProtector : ITokenProtector
{
    public const string Prefix = "dp-protected:";

    public string Protect(string plaintext) => Prefix + plaintext;

    public string Unprotect(string protectedText) =>
        protectedText.StartsWith(Prefix, StringComparison.Ordinal)
            ? protectedText[Prefix.Length..]
            : throw new TokenUnprotectException("Cannot read the stored value.");
}

/// <summary>
/// Real Data Protection with an ephemeral provider (keys in memory, nothing on disk): used where a
/// test must prove that stored bytes do not contain the plain token.
/// </summary>
internal static class EphemeralProtection
{
    public static ITokenProtector CreateProtector() =>
        new PersonalExecutive.Infrastructure.Google.DataProtectionTokenProtector(
            new EphemeralDataProtectionProvider());
}
