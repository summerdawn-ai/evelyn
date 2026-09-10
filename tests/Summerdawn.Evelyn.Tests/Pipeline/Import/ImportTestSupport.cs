using System.Net;
using System.Text;

namespace Summerdawn.Evelyn.Tests.Pipeline.Import;

internal static class ImportTestSupport
{
    public static HttpMessageHandler CreateSequenceHandler(params (HttpStatusCode StatusCode, string Content)[] responses) =>
        new SequenceHandler(responses);

    private sealed class SequenceHandler((HttpStatusCode StatusCode, string Content)[] responses) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode StatusCode, string Content)> queue = new(responses);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (queue.Count == 0)
            {
                throw new InvalidOperationException("No queued response is available.");
            }

            var next = queue.Dequeue();
            return Task.FromResult(new HttpResponseMessage(next.StatusCode)
            {
                Content = new StringContent(next.Content, Encoding.UTF8, "application/json"),
            });
        }
    }
}
