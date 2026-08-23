using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Removes provider-specific raw events from the AG-UI SSE response.
/// </summary>
/// <remarks>
/// This is a host-side response stream filter for the issue discussed at
/// <see href="https://github.com/ag-ui-protocol/ag-ui/issues/2297">AG-UI issue 2297</see>.
/// </remarks>
internal sealed class AGUIRawEventRedactionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api/agent"))
        {
            await next(context);
            return;
        }

        var originalBody = context.Response.Body;
        await using var filteringBody = new AguiSseFilteringStream(originalBody);
        context.Response.Body = filteringBody;

        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    private sealed class AguiSseFilteringStream(Stream inner) : Stream
    {
        private readonly MemoryStream pending = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override async Task FlushAsync(CancellationToken cancellationToken) =>
            await inner.FlushAsync(cancellationToken);

        public override void Write(byte[] buffer, int offset, int count)
        {
            pending.Write(buffer, offset, count);
            WriteCompleteEvents(CancellationToken.None);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await pending.WriteAsync(buffer, cancellationToken);
            WriteCompleteEvents(cancellationToken);
            await inner.FlushAsync(cancellationToken);
        }

        private void WriteCompleteEvents(CancellationToken cancellationToken)
        {
            byte[] bytes = pending.ToArray();
            int eventEnd;
            int consumed = 0;

            while ((eventEnd = FindEventEnd(bytes, consumed)) >= 0)
            {
                int eventLength = eventEnd - consumed;
                byte[] eventBytes = bytes.AsSpan(consumed, eventLength).ToArray();
                byte[] redactedEvent = RedactRawEvent(eventBytes);
                inner.Write(redactedEvent, 0, redactedEvent.Length);
                consumed = eventEnd;
            }

            pending.SetLength(0);
            pending.Write(bytes, consumed, bytes.Length - consumed);
        }

        private static int FindEventEnd(byte[] bytes, int start)
        {
            for (int index = start; index < bytes.Length - 1; index++)
            {
                if (bytes[index] == (byte)'\n' && bytes[index + 1] == (byte)'\n')
                {
                    return index + 2;
                }

                if (index < bytes.Length - 3 && bytes[index] == (byte)'\r' && bytes[index + 1] == (byte)'\n'
                    && bytes[index + 2] == (byte)'\r' && bytes[index + 3] == (byte)'\n')
                {
                    return index + 4;
                }
            }

            return -1;
        }

        private static byte[] RedactRawEvent(byte[] eventBytes)
        {
            string text = Encoding.UTF8.GetString(eventBytes);
            string[] lines = text.Split('\n');

            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index];
                string prefix = line.StartsWith("data: ", StringComparison.Ordinal) ? "data: " : "data:";
                if (!line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    var data = JsonNode.Parse(line[prefix.Length..].TrimEnd('\r'));
                    if (data is JsonObject json)
                    {
                        json.Remove("rawEvent");
                        lines[index] = prefix + json.ToJsonString();
                    }
                }
                catch (JsonException)
                {
                    continue;
                }
            }

            return Encoding.UTF8.GetBytes(string.Join('\n', lines));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pending.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            WriteCompleteEvents(CancellationToken.None);
            await inner.FlushAsync();
            pending.Dispose();
            GC.SuppressFinalize(this);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
