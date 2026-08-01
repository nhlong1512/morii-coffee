using System.Collections.Concurrent;
using Polly;
using Polly.Retry;

namespace MoriiCoffee.Infrastructure.Resilience;

/// <summary>
/// Implements IThirdPartyResilienceExecutor: wraps SDK method calls (Stripe, Brevo) with retry and timeout.
/// Caches one IAsyncPolicy per serviceName so each service gets independent state.
/// </summary>
public class ThirdPartyResilienceExecutor : IThirdPartyResilienceExecutor
{
    private readonly ConcurrentDictionary<string, IAsyncPolicy> _policies = new();

    public async Task<T> ExecuteAsync<T>(
        string serviceName,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentNullException.ThrowIfNull(action);

        var policy = GetOrCreatePolicy(serviceName);
        return await policy.ExecuteAsync(async ct => await action(ct), cancellationToken);
    }

    public async Task ExecuteAsync(
        string serviceName,
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentNullException.ThrowIfNull(action);

        var policy = GetOrCreatePolicy(serviceName);
        await policy.ExecuteAsync(async ct => { await action(ct); }, cancellationToken);
    }

    private IAsyncPolicy GetOrCreatePolicy(string serviceName)
    {
        return _policies.GetOrAdd(serviceName, _ => BuildPolicy());
    }

    private static IAsyncPolicy BuildPolicy()
    {
        // Retry: exponential backoff 1s, 2s, 4s... with jitter
        var retryPolicy = Policy
            .Handle<Exception>()
            .WaitAndRetryAsync(
                retryCount: ThirdPartyResilienceDefaults.MaxRetryAttempts - 1,
                sleepDurationProvider: attempt =>
                {
                    var baseDelay = ThirdPartyResilienceDefaults.RetryInitialDelayMs * Math.Pow(2, attempt - 1);
                    var jitter = Random.Shared.Next(0, 100);
                    return TimeSpan.FromMilliseconds(baseDelay + jitter);
                });

        // Timeout: entire operation must complete within 5 seconds
        var timeoutPolicy = Policy.TimeoutAsync(ThirdPartyResilienceDefaults.OverallTimeout);

        // Combine: timeout wraps retry
        return Policy.WrapAsync(retryPolicy, timeoutPolicy);
    }
}
