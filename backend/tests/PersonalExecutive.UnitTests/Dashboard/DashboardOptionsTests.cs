using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PersonalExecutive.Api.Configuration;
using PersonalExecutive.Application.Dashboard;

namespace PersonalExecutive.UnitTests.Dashboard;

/// <summary>
/// <c>Dashboard:*</c> startup validation (mandatory test 7): a bad time or an end before the start
/// aborts the host with the key named, and the one-zone check fails when
/// <c>App:TimeZone</c> and <c>Calendar:TimeZone</c> resolve to different zones (both empty is the
/// machine zone and passes).
/// </summary>
public sealed class DashboardOptionsTests
{
    private static DashboardOptions ResolveWorkday(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        var services = new ServiceCollection();
        services.AddDashboardOptions(configuration);

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<DashboardOptions>>().Value;
    }

    [Fact]
    public void The_defaults_are_0900_and_1700()
    {
        var options = ResolveWorkday([]);

        Assert.Equal(new TimeOnly(9, 0), options.ParsedWorkdayStart);
        Assert.Equal(new TimeOnly(17, 0), options.ParsedWorkdayEnd);
    }

    [Theory]
    [InlineData("9:00", "17:00")]
    [InlineData("09:00", "25:00")]
    [InlineData("morning", "17:00")]
    [InlineData("09:00", "")]
    public void A_bad_time_fails_validation_and_names_the_key(string start, string end)
    {
        var result = DashboardOptionsValidation.ValidateWorkday(start, end);

        Assert.NotEqual(ValidationResult.Success, result);
        if (start != "09:00")
        {
            Assert.Contains(DashboardOptions.WorkdayStartKey, result!.ErrorMessage, StringComparison.Ordinal);
        }

        if (end != "17:00")
        {
            Assert.Contains(DashboardOptions.WorkdayEndKey, result!.ErrorMessage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_end_before_or_equal_to_the_start_fails_validation()
    {
        var before = DashboardOptionsValidation.ValidateWorkday("17:00", "09:00");
        var equal = DashboardOptionsValidation.ValidateWorkday("09:00", "09:00");

        Assert.NotEqual(ValidationResult.Success, before);
        Assert.Contains(DashboardOptions.WorkdayEndKey, before!.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains(DashboardOptions.WorkdayStartKey, before.ErrorMessage, StringComparison.Ordinal);
        Assert.NotEqual(ValidationResult.Success, equal);
    }

    [Fact]
    public void The_host_configuration_fails_to_start_with_an_end_before_the_start()
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
            ResolveWorkday(new()
            {
                [DashboardOptions.WorkdayStartKey] = "17:00",
                [DashboardOptions.WorkdayEndKey] = "09:00",
            }));

        Assert.Contains(DashboardOptions.WorkdayStartKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(DashboardOptions.WorkdayEndKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_valid_workday_is_bound()
    {
        var options = ResolveWorkday(new()
        {
            [DashboardOptions.WorkdayStartKey] = "08:30",
            [DashboardOptions.WorkdayEndKey] = "18:15",
        });

        Assert.Equal((new TimeOnly(8, 30), new TimeOnly(18, 15)), options.ResolveWorkday());
    }

    // --- one zone ------------------------------------------------------------------------

    [Fact]
    public void The_same_zone_passes()
    {
        Assert.Equal(ValidationResult.Success, TimeZoneConsistency.Validate("Europe/Berlin", "Europe/Berlin"));
        Assert.Equal(ValidationResult.Success, TimeZoneConsistency.Validate(null, ""));
    }

    [Fact]
    public void Different_zones_fail_and_both_keys_are_named()
    {
        var message = TimeZoneConsistency.Check("Europe/Berlin", "America/New_York");

        Assert.NotNull(message);
        Assert.Contains(TimeZoneConsistency.AppKey, message, StringComparison.Ordinal);
        Assert.Contains(TimeZoneConsistency.CalendarKey, message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_host_configuration_fails_to_start_with_two_zones()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:TimeZone"] = "Europe/Berlin",
                ["Calendar:TimeZone"] = "Asia/Tokyo",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddDashboardOptions(configuration);

        using var provider = services.BuildServiceProvider();
        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IOptions<TimeZoneConsistencyOptions>>().Value);

        Assert.Contains(TimeZoneConsistency.AppKey, exception.Message, StringComparison.Ordinal);
        Assert.Contains(TimeZoneConsistency.CalendarKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_settings_empty_is_the_machine_zone_and_passes()
    {
        Assert.Null(TimeZoneConsistency.Check(null, ""));
        Assert.Equal(TimeZoneInfo.Local.Id, TimeZoneConsistency.ResolveAppZone("").Id);
    }
}
