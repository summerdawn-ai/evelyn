using System.Net;
using System.Net.Http.Headers;

using Polly;
using Polly.Retry;

using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.Tests.DependencyInjection;

public sealed class RetryAfterDelayGeneratorTests
{
    [Theory]
    [InlineData("Retry-After", "2", 2000)]
    [InlineData("retry-after-ms", "1500", 1500)]
    [InlineData("x-ms-retry-after-ms", "1500", 1500)]
    [InlineData("retry-after-ms", "0", 0)]
    [InlineData("Retry-After", "invalid", null)]
    [InlineData("retry-after-ms", "-1", null)]
    [InlineData("retry-after-ms", "invalid", null)]
    [InlineData("retry-after-ms", "9223372036854775807", null)]
    [InlineData("x-ms-retry-after-ms", "invalid", null)]
    public async Task GenerateAsync_HonorsValidHeadersOrDefersToRetryBackoff(string header, string value, int? expectedMilliseconds)
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.TryAddWithoutValidation(header, value);

        var delay = await GenerateAsync(response);

        Assert.Equal(expectedMilliseconds.HasValue ? TimeSpan.FromMilliseconds(expectedMilliseconds.Value) : null, delay);
    }

    [Fact]
    public async Task GenerateAsync_UsesLongestSuppliedHeaderDelay()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
        response.Headers.TryAddWithoutValidation("retry-after-ms", "1500");
        response.Headers.TryAddWithoutValidation("x-ms-retry-after-ms", "3000");

        Assert.Equal(TimeSpan.FromSeconds(3), await GenerateAsync(response));
    }

    [Fact]
    public async Task GenerateAsync_HonorsStandardHttpDate()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddMinutes(1));

        var delay = await GenerateAsync(response);

        Assert.InRange(delay!.Value, TimeSpan.FromSeconds(55), TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task GenerateAsync_MissingHeadersDefersToRetryBackoff()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        Assert.Null(await GenerateAsync(response));
    }

    private static async Task<TimeSpan?> GenerateAsync(HttpResponseMessage response)
    {
        var context = ResilienceContextPool.Shared.Get();
        try
        {
            return await RetryAfterDelayGenerator.GenerateAsync(new RetryDelayGeneratorArguments<HttpResponseMessage>(context, Outcome.FromResult(response), 0));
        }
        finally
        {
            ResilienceContextPool.Shared.Return(context);
        }
    }
}
