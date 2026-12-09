using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using PersonalExecutive.Infrastructure.Persistence;

namespace PersonalExecutive.Api.Health;

/// <summary>
/// Readiness probe: can the API open a PostgreSQL connection through <see cref="AppDbContext"/>?
/// The response is bounded by <see cref="Timeout"/> no matter what the driver does: the connect is
/// awaited with <see cref="Task.WaitAsync(TimeSpan, CancellationToken)"/>, because Npgsql does not
/// always stop a connect on cancellation alone (a peer that accepts TCP and never answers).
/// Failures, timeouts and exceptions become <see cref="HealthCheckResult.Unhealthy"/> (never a 500).
/// <para>
/// <b>One retry after a pool clear (B-001):</b> a connect that fails (an exception or false, not a
/// timeout and not a cancellation) may be a stale pooled connection, for example right after a
/// PostgreSQL restart. The Npgsql pool of that connection string is cleared and the connect is
/// tried once more within the same overall budget; the retry's result is the answer.
/// </para>
/// </summary>
public sealed class PostgresHealthCheck : IHealthCheck
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>The connect step, as a seam so it can be unit tested without a database.</summary>
    internal delegate Task<bool> ConnectAttempt(AppDbContext dbContext, CancellationToken cancellationToken);

    /// <summary>Clears the Npgsql connection pool the context's connection belongs to (a seam).</summary>
    internal delegate void PoolReset(AppDbContext dbContext);

    private enum Attempt
    {
        Connected,
        Failed,
        TimedOut,
        Cancelled,
    }

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConnectAttempt _connect;
    private readonly PoolReset _clearPool;
    private readonly TimeSpan _timeout;

    public PostgresHealthCheck(IServiceScopeFactory scopeFactory)
        : this(scopeFactory, DefaultConnectAsync, DefaultClearPool)
    {
    }

    internal PostgresHealthCheck(
        IServiceScopeFactory scopeFactory,
        ConnectAttempt connect,
        PoolReset clearPool,
        TimeSpan? timeout = null)
    {
        _scopeFactory = scopeFactory;
        _connect = connect;
        _clearPool = clearPool;
        _timeout = timeout ?? Timeout;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var scope = _scopeFactory.CreateAsyncScope();
        var disposeScopeNow = true;
        try
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var elapsed = Stopwatch.StartNew();

            var (result, error, firstAttempt) = await RunAsync(() => _connect(dbContext, cancellationToken), elapsed, cancellationToken);
            switch (result)
            {
                case Attempt.Connected:
                    return HealthCheckResult.Healthy();
                case Attempt.TimedOut:
                    return Abandon(scope, firstAttempt!, ref disposeScopeNow);
                case Attempt.Cancelled:
                    return Abandon(scope, firstAttempt!, ref disposeScopeNow, "PostgreSQL connection attempt was cancelled.");
            }

            // A failed connect: the pooled connection may be dead, so clear the pool and retry once
            // within the same overall budget.
            _clearPool(dbContext);
            var (retryResult, retryError, retryAttempt) = await RunAsync(() => _connect(dbContext, cancellationToken), elapsed, cancellationToken);
            switch (retryResult)
            {
                case Attempt.Connected:
                    return HealthCheckResult.Healthy();
                case Attempt.TimedOut:
                    return Abandon(scope, retryAttempt!, ref disposeScopeNow);
                case Attempt.Cancelled:
                    return Abandon(scope, retryAttempt!, ref disposeScopeNow, "PostgreSQL connection attempt was cancelled.");
            }

            var failure = retryError ?? error;
            return failure is null
                ? HealthCheckResult.Unhealthy("PostgreSQL connection failed.")
                : HealthCheckResult.Unhealthy(Describe(failure));
        }
        finally
        {
            if (disposeScopeNow)
            {
                await scope.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// One connect attempt, bounded by what is left of the overall budget. A timeout or a
    /// cancellation never triggers the retry. The created connect task is returned so the caller
    /// can dispose the scope once it ends.
    /// </summary>
    private async Task<(Attempt Result, Exception? Error, Task<bool>? ConnectTask)> RunAsync(
        Func<Task<bool>> connect,
        Stopwatch elapsed,
        CancellationToken cancellationToken)
    {
        Task<bool>? connectTask = null;
        try
        {
            var remaining = _timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                return (Attempt.TimedOut, null, connectTask);
            }

            connectTask = connect();
            return (await connectTask.WaitAsync(remaining, cancellationToken) ? Attempt.Connected : Attempt.Failed, null, connectTask);
        }
        catch (TimeoutException)
        {
            return (Attempt.TimedOut, null, connectTask);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return (Attempt.Cancelled, null, connectTask);
        }
        catch (Exception exception)
        {
            return (Attempt.Failed, exception, connectTask);
        }
    }

    /// <summary>An attempt that outlived the budget: its scope is disposed when it finally ends.</summary>
    private HealthCheckResult Abandon(AsyncServiceScope scope, Task connectTask, ref bool disposeScopeNow) =>
        Abandon(scope, connectTask, ref disposeScopeNow, $"PostgreSQL did not respond within {_timeout.TotalSeconds:0} s.");

    private static HealthCheckResult Abandon(
        AsyncServiceScope scope,
        Task connectTask,
        ref bool disposeScopeNow,
        string description)
    {
        // The connect is still running: the scope cannot be disposed yet (Npgsql refuses to close a
        // connection that is still connecting), so dispose it when the connect ends.
        disposeScopeNow = false;
        DisposeScopeWhenCompleted(scope, connectTask);
        return HealthCheckResult.Unhealthy(description);
    }

    /// <summary>
    /// Observes the abandoned connect task (so a late failure is not unobserved) and disposes the
    /// scope only once it has finished.
    /// </summary>
    private static void DisposeScopeWhenCompleted(AsyncServiceScope scope, Task connectTask) =>
        _ = connectTask.ContinueWith(
            async completed =>
            {
                _ = completed.Exception;
                try
                {
                    await scope.DisposeAsync();
                }
                catch (Exception)
                {
                    // Cleanup only: a failure here must not affect the health response.
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default).Unwrap();

    private static Task<bool> DefaultConnectAsync(AppDbContext dbContext, CancellationToken cancellationToken) =>
        dbContext.Database.CanConnectAsync(cancellationToken);

    private static void DefaultClearPool(AppDbContext dbContext)
    {
        if (dbContext.Database.GetDbConnection() is NpgsqlConnection connection)
        {
            NpgsqlConnection.ClearPool(connection);
        }
        else
        {
            NpgsqlConnection.ClearAllPools();
        }
    }

    private static string Describe(Exception exception)
    {
        var message = exception.GetBaseException().Message;
        if (string.IsNullOrWhiteSpace(message))
        {
            return exception.GetType().Name;
        }

        return message.Length > 300 ? message[..300] : message;
    }
}
