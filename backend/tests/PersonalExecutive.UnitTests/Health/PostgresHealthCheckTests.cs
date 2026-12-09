using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PersonalExecutive.Api.Health;
using PersonalExecutive.Infrastructure.Persistence;

namespace PersonalExecutive.UnitTests.Health;

/// <summary>
/// The readiness check's retry after a pool clear (B-001), tested through its connect and pool-clear
/// seams: no database, no network.
/// </summary>
public sealed class PostgresHealthCheckTests
{
    private sealed record Outcome(HealthCheckResult Result, int Attempts, int PoolClears);

    /// <summary>A check whose connect answers the scripted results in order (the last one repeats).</summary>
    private static async Task<Outcome> CheckAsync(params Func<Task<bool>>[] script)
    {
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql("Host=127.0.0.1;Port=5432;Database=design_time;Username=design_time"));
        await using var provider = services.BuildServiceProvider();

        var attempts = 0;
        var clears = 0;
        var check = new PostgresHealthCheck(
            provider.GetRequiredService<IServiceScopeFactory>(),
            (_, _) =>
            {
                var step = script[Math.Min(attempts, script.Length - 1)];
                attempts++;
                return step();
            },
            _ => clears++);

        var result = await check.CheckHealthAsync(new HealthCheckContext(), CancellationToken.None);
        return new Outcome(result, attempts, clears);
    }

    [Fact]
    public async Task A_failed_connect_clears_the_pool_and_the_retry_succeeds_so_the_check_is_healthy()
    {
        var outcome = await CheckAsync(
            () => throw new InvalidOperationException("stale pooled connection"),
            () => Task.FromResult(true));

        Assert.Equal(HealthStatus.Healthy, outcome.Result.Status);
        Assert.Equal(2, outcome.Attempts);
        Assert.Equal(1, outcome.PoolClears);
    }

    [Fact]
    public async Task Both_attempts_failing_is_unhealthy_after_two_attempts()
    {
        var outcome = await CheckAsync(
            () => Task.FromResult(false),
            () => Task.FromResult(false));

        Assert.Equal(HealthStatus.Unhealthy, outcome.Result.Status);
        Assert.Equal(2, outcome.Attempts);
        Assert.Equal(1, outcome.PoolClears);
    }

    [Fact]
    public async Task A_timeout_is_unhealthy_with_no_retry_and_no_pool_clear()
    {
        var outcome = await CheckAsync(() => new TaskCompletionSource<bool>().Task);

        Assert.Equal(HealthStatus.Unhealthy, outcome.Result.Status);
        Assert.Equal(1, outcome.Attempts);
        Assert.Equal(0, outcome.PoolClears);
    }

    [Fact]
    public async Task A_successful_first_connect_is_one_attempt_and_no_pool_clear()
    {
        var outcome = await CheckAsync(() => Task.FromResult(true));

        Assert.Equal(HealthStatus.Healthy, outcome.Result.Status);
        Assert.Equal(1, outcome.Attempts);
        Assert.Equal(0, outcome.PoolClears);
    }
}
