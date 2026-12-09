using PersonalExecutive.Application.Common;
using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// <see cref="DashboardQueryValidator"/>: an empty date is today, a good date is parsed strictly,
/// and a bad one is a field error on <c>date</c> (the 400 every endpoint answers through the
/// global handler, for the briefing and the summary alike).
/// </summary>
public sealed class DashboardQueryValidatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_date_is_today(string? date)
    {
        Assert.Equal(Today, DashboardQueryValidator.ParseDate(date, Today));
    }

    [Fact]
    public void A_good_date_is_parsed()
    {
        Assert.Equal(new DateOnly(2026, 3, 24), DashboardQueryValidator.ParseDate("2026-03-24", Today));
    }

    [Theory]
    [InlineData("bad")]
    [InlineData("2026-13-01")]
    [InlineData("24.03.2026")]
    [InlineData("2026-03-24T10:00:00")]
    public void A_bad_date_is_one_400_with_the_date_error(string date)
    {
        var exception = Assert.Throws<ValidationException>(() => DashboardQueryValidator.ParseDate(date, Today));

        var error = Assert.Single(exception.Errors);
        Assert.Equal(DashboardFieldNames.Date, error.Key);
        Assert.Contains("yyyy-MM-dd", error.Value[0], StringComparison.Ordinal);
    }
}
