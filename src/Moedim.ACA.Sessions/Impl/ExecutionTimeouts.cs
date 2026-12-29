using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Carries the timeout of an execution request to the resilience pipeline, which derives the HTTP timeouts from it.
/// </summary>
internal static class ExecutionTimeouts
{
    /// <summary>
    /// Internal header the interpreters set on a <see cref="SessionsRequest"/>; <see cref="SessionsHttpClient"/> consumes
    /// and removes it, so it is never sent.
    /// </summary>
    internal const string HeaderName = "x-moedim-execution-timeout";

    internal static readonly ResiliencePropertyKey<TimeSpan> ExecutionTimeoutKey = new("Moedim.ACA.Sessions.ExecutionTimeout");

    private static readonly TimeSpan AttemptMargin = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan TotalMargin = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MinimumTotal = TimeSpan.FromSeconds(300);

    /// <summary>Stamps the execution timeout on the request's resilience context.</summary>
    internal static void Stamp(HttpRequestMessage message, TimeSpan executionTimeout, CancellationToken cancellationToken)
    {
        var context = message.GetResilienceContext() ?? ResilienceContextPool.Shared.Get(message.RequestUri?.AbsolutePath ?? "execution", cancellationToken);
        context.Properties.Set(ExecutionTimeoutKey, executionTimeout);
        message.SetResilienceContext(context);
    }

    /// <summary>Attempt timeout: the execution timeout plus 30 seconds, or null when the request carries none.</summary>
    internal static TimeSpan? Attempt(ResilienceContext context)
        => context.Properties.TryGetValue(ExecutionTimeoutKey, out var timeout) ? timeout + AttemptMargin : null;

    /// <summary>Total timeout: attempt plus 60 seconds, at least 300 seconds, or null when the request carries none.</summary>
    internal static TimeSpan? Total(ResilienceContext context)
        => Attempt(context) is { } attempt ? Max(attempt + TotalMargin, MinimumTotal) : null;

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
