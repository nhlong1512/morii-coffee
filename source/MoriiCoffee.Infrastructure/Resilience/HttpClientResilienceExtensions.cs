using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace MoriiCoffee.Infrastructure.Resilience;

/// <summary>
/// Polly resilience policies for HttpClient-based third-party integrations (GHN shipping, VNPAY payment).
/// Attached transparently at the HTTP message handler pipeline level, zero code changes required in calling code.
/// </summary>
public static class HttpClientResilienceExtensions
{
    /// <summary>
    /// Adds exponential-backoff retry, circuit breaker, and timeout to an IHttpClientBuilder.
    /// Wraps every HTTP request through this typed client with the shared resilience policy.
    /// </summary>
    public static IHttpClientBuilder AddThirdPartyResilience(this IHttpClientBuilder builder, string serviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        // Build the complete resilience policy for this HttpClient
        var retryPolicy = Policy<HttpResponseMessage>
            .Handle<HttpRequestException>()
            .Or<TaskCanceledException>()
            .Or<OperationCanceledException>()
            .OrResult(r => !r.IsSuccessStatusCode && ThirdPartyResilienceDefaults.IsTransientStatusCode((int)r.StatusCode))
            .WaitAndRetryAsync(
                retryCount: ThirdPartyResilienceDefaults.MaxRetryAttempts - 1,
                sleepDurationProvider: attempt =>
                {
                    var baseDelay = ThirdPartyResilienceDefaults.RetryInitialDelayMs * Math.Pow(2, attempt - 1);
                    var jitter = Random.Shared.Next(0, 100);
                    return TimeSpan.FromMilliseconds(baseDelay + jitter);
                });

        var circuitBreakerPolicy = Policy<HttpResponseMessage>
            .Handle<HttpRequestException>()
            .Or<TaskCanceledException>()
            .Or<OperationCanceledException>()
            .OrResult(r => !r.IsSuccessStatusCode)
            .CircuitBreakerAsync(
                handledEventsAllowedBeforeBreaking: ThirdPartyResilienceDefaults.CircuitBreakerMinimumThroughput,
                durationOfBreak: TimeSpan.FromSeconds(ThirdPartyResilienceDefaults.CircuitBreakerBreakDurationSeconds));

        var timeoutPolicy = Policy.TimeoutAsync<HttpResponseMessage>(
            ThirdPartyResilienceDefaults.OverallTimeout);

        // Combine: timeout wraps retry + circuit breaker
        var combinedPolicy = Policy.WrapAsync(retryPolicy, circuitBreakerPolicy, timeoutPolicy);

        // Attach the policy to the HttpClient via a message handler
        return builder.AddHttpMessageHandler(_ => new PolicyHttpMessageHandler(combinedPolicy));
    }
}

/// <summary>
/// Custom HttpMessageHandler that applies a Polly IAsyncPolicy to each HTTP request.
/// </summary>
internal sealed class PolicyHttpMessageHandler : DelegatingHandler
{
    private readonly IAsyncPolicy<HttpResponseMessage> _policy;

    public PolicyHttpMessageHandler(IAsyncPolicy<HttpResponseMessage> policy)
    {
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Execute the inner handler (real HTTP call) through the policy
        var context = new Polly.Context();
        return await _policy.ExecuteAsync(
            (ct) => base.SendAsync(request, ct),
            cancellationToken);
    }
}
