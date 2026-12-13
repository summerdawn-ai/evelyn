using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;

using Summerdawn.Evelyn.Assistant;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Carries a pending local clarification across separate CLI processes without writing conversation
/// history into the database. Only the local ask branch resolves this service.
/// </summary>
internal sealed class LocalInteractionCapture(InteractionCapture capture, IDataProtectionProvider protection)
{
    private const string Prefix = "lunch_";

    internal async Task<AssistantResult?> TryRunAsync(string message, string? conversationId, CancellationToken cancellationToken)
    {
        var protector = protection.CreateProtector("local-lunch-v1").ToTimeLimitedDataProtector();
        InteractionCapture.Pending? pending = null;
        if (conversationId?.StartsWith(Prefix, StringComparison.Ordinal) is true)
        {
            try
            {
                pending = JsonSerializer.Deserialize<InteractionCapture.Pending>(protector.Unprotect(conversationId[Prefix.Length..]));
            }
            catch (CryptographicException)
            {
                return new("That clarification is invalid or expired. Nothing was saved.", null, null);
            }
        }

        var reply = await capture.TryRunAsync(message, pending, cancellationToken);
        if (reply is null)
        {
            return null;
        }

        string? id = reply.Clarification is not null
            ? Prefix + protector.Protect(JsonSerializer.Serialize(reply.Clarification), TimeSpan.FromMinutes(10))
            : conversationId;
        return new(reply.Answer, id, null);
    }

    // Only registered by the local command composition root. Remote and peer commands use A2A.
    internal sealed class LocalAccess : IInteractionWriteAccess
    {
        public bool IsOwner => true;
    }
}
