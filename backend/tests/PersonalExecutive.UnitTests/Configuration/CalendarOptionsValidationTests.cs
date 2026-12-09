using System.ComponentModel.DataAnnotations;
using PersonalExecutive.Api.Configuration;

namespace PersonalExecutive.UnitTests.Configuration;

/// <summary>
/// <c>Calendar:TimeZone</c> startup validation: a known IANA id passes, empty passes (local zone),
/// an unknown id fails with a message naming the key.
/// </summary>
public sealed class CalendarOptionsValidationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Europe/Berlin")]
    [InlineData("UTC")]
    public void A_known_or_empty_time_zone_is_valid(string? timeZoneId)
    {
        Assert.Equal(ValidationResult.Success, CalendarOptionsValidation.ValidateTimeZone(timeZoneId));
    }

    [Fact]
    public void An_unknown_time_zone_fails_with_the_key_named()
    {
        var result = CalendarOptionsValidation.ValidateTimeZone("Mars/Olympus");

        Assert.NotNull(result);
        Assert.Contains("Calendar:TimeZone", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("Europe/Berlin", result.ErrorMessage, StringComparison.Ordinal);
    }
}
