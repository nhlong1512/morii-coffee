namespace MoriiCoffee.Infrastructure.Resilience;

/// <summary>
/// Applies Polly resilience policies (retry, circuit breaker, timeout) to SDK calls (Stripe, Brevo)
/// that don't use System.Net.Http.HttpClient directly.
/// Each service gets independent circuit-breaker state to prevent one failing provider from affecting others.
/// </summary>
public interface IThirdPartyResilienceExecutor
{
    /// <summary>
    /// Executes an async operation with resilience policies.
    /// </summary>
    /// <param name="serviceName">Service identifier (e.g., "Stripe", "Brevo") for circuit-breaker isolation.</param>
    /// <param name="action">Async operation to execute.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result of the async operation.</returns>
    Task<T> ExecuteAsync<T>(string serviceName, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes an async operation with resilience policies (non-generic version).
    /// </summary>
    Task ExecuteAsync(string serviceName, Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);
}
