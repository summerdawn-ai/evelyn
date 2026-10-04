using System.Globalization;

using Microsoft.Extensions.Http.Resilience;

using Polly.Retry;

namespace Summerdawn.Evelyn.DependencyInjection;

/// <summary>
/// Extends standard Retry-After handling with Foundry's millisecond retry headers.
/// </summary>
internal static class RetryAfterDelayGenerator
{
    private static readonly Func<RetryDelayGeneratorArguments<HttpResponseMessage>, ValueTask<TimeSpan?>> StandardDelayGenerator =
        new HttpRetryStrategyOptions().DelayGenerator ?? throw new InvalidOperationException("The standard HTTP retry delay generator is unavailable.");

    /// <summary>
    /// Computes the longest valid retry-header delay, or a ten-second fallback.
    /// </summary>
    internal static async ValueTask<TimeSpan?> GenerateAsync(RetryDelayGeneratorArguments<HttpResponseMessage> args)
    {
        var delay = await StandardDelayGenerator(args);
        var response = args.Outcome.Result;
        foreach (string header in new[] { "retry-after-ms", "x-ms-retry-after-ms" })
        {
            if (response is not null && response.Headers.TryGetValues(header, out var values))
            {
                foreach (string value in values)
                {
                    if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long milliseconds)
                        && milliseconds >= 0 && milliseconds <= TimeSpan.MaxValue.Ticks / TimeSpan.TicksPerMillisecond)
                    {
                        var headerDelay = TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond);
                        delay = delay is null || headerDelay > delay ? headerDelay : delay;
                    }
                }
            }
        }

        return delay ?? TimeSpan.FromSeconds(10);
    }
}
