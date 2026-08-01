using System.Net;

namespace MoriiCoffee.Infrastructure.Resilience;

/// <summary>
/// Single source of truth for resilience policy configuration across all third-party integrations
/// (GHN shipping, VNPAY payment, Stripe payment, Brevo email).
/// </summary>
public static class ThirdPartyResilienceDefaults
{
    /// <summary>Initial delay (milliseconds) between retry attempts. Scales exponentially on each retry.</summary>
    public const int RetryInitialDelayMs = 1000;

    /// <summary>Maximum number of retry attempts (including initial attempt).</summary>
    public const int MaxRetryAttempts = 3;

    /// <summary>Overall timeout for the entire operation (initial attempt + all retries).</summary>
    public static readonly TimeSpan OverallTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Circuit breaker failure ratio threshold. Opens after 50% of recent calls have failed.</summary>
    public const double CircuitBreakerFailureRatio = 0.5;

    /// <summary>Minimum number of calls required before circuit breaker makes a decision.</summary>
    public const int CircuitBreakerMinimumThroughput = 5;

    /// <summary>Rolling window duration (seconds) for circuit breaker failure ratio calculation.</summary>
    public const int CircuitBreakerSamplingWindowSeconds = 30;

    /// <summary>Duration (seconds) the circuit breaker stays open before attempting a test call.</summary>
    public const int CircuitBreakerBreakDurationSeconds = 30;

    /// <summary>
    /// Determines if an HTTP status code is transient (retriable).
    /// Returns true for 5xx errors and 429 (Too Many Requests), false for 4xx client errors.
    /// </summary>
    public static bool IsTransientStatusCode(int statusCode)
    {
        return statusCode >= 500 || statusCode == (int)HttpStatusCode.TooManyRequests;
    }

    /// <summary>
    /// Determines if an HTTP status code is transient (retriable).
    /// Returns true for 5xx errors and 429 (Too Many Requests), false for 4xx client errors.
    /// </summary>
    public static bool IsTransientStatusCode(HttpStatusCode statusCode)
    {
        return IsTransientStatusCode((int)statusCode);
    }
}
