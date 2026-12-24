using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Assistant;

// Agent Framework's session-store contract remains experimental.
#pragma warning disable MAAI001

/// <summary>
/// Binds the framework's in-memory chat history to ordered messages in the application database.
/// </summary>
internal sealed class ConversationSessionAdapter(IDbContextFactory<EvelynAppDbContext> database) : AgentSessionStore
{
    private const string SavedPosition = "Evelyn.SavedPosition";

    private sealed record Position(int Count, string LastMessageId);

    /// <inheritdoc />
    public override async ValueTask<AgentSession?> GetSessionAsync(AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default)
    {
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        var stored = await Find(db, agent, key).SelectMany(c => c.Messages).OrderBy(m => m.Sequence)
            .Select(m => new { m.Id, m.MessageJson }).ToListAsync(cancellationToken);
        if (stored.Count == 0)
        {
            return null;
        }

        var session = await agent.CreateSessionAsync(cancellationToken);
        var messages = stored.ConvertAll(m => JsonSerializer.Deserialize<ChatMessage>(m.MessageJson, AIJsonUtilities.DefaultOptions)!);
        GetHistory(agent).SetMessages(session, messages);
        session.StateBag.SetValue(SavedPosition, new Position(messages.Count, stored[^1].Id));
        return session;
    }

    /// <inheritdoc />
    public override async ValueTask SaveSessionAsync(AIAgent agent, AgentSessionStoreKey key, AgentSession session, CancellationToken cancellationToken = default)
    {
        var position = session.StateBag.GetValue<Position>(SavedPosition);
        int saved = position?.Count ?? 0;

        // System messages describe current peers and grant policy. The agent regenerates them on every run.
        var added = GetHistory(agent).GetMessages(session).Where(message => message.Role != ChatRole.System).Skip(saved)
            .Select(message => new
            {
                Id = Guid.NewGuid().ToString(),
                Role = message.Role.Value,
                message.Text,
                MessageJson = JsonSerializer.Serialize(message, AIJsonUtilities.DefaultOptions)
            }).ToList();
        if (added.Count == 0)
        {
            return;
        }

        // SQLite's default immediate transaction reserves the writer before we read the next sequence number.
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var conversation = await Find(db, agent, key).SingleOrDefaultAsync(cancellationToken);
        if (conversation is null)
        {
            conversation = new ConversationEntity
            {
                Id = Guid.NewGuid().ToString(),
                AgentKey = agent.Name!,
                IsolationKey = GetIsolationKey(key),
                SessionKey = key.SessionId
            };
            db.Conversations.Add(conversation);
        }

        // Another turn may have committed since inference began. Link this turn to the last message the agent saw,
        // then chain its messages together independently of their sequence in the database.
        string? parentId = position?.LastMessageId;
        foreach (var message in added)
        {
            conversation.Messages.Add(new ConversationMessageEntity
            {
                Id = message.Id,
                ConversationId = conversation.Id,
                ParentMessageId = parentId,
                Sequence = conversation.MessageCount++,
                Role = message.Role,
                Text = message.Text,
                MessageJson = message.MessageJson
            });
            parentId = message.Id;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Concurrent turns advance the database sequence, but are not part of this in-memory session.
        session.StateBag.SetValue(SavedPosition, new Position(saved + added.Count, added[^1].Id));
    }

    /// <inheritdoc />
    public override async ValueTask DeleteSessionAsync(AIAgent agent, AgentSessionStoreKey key, CancellationToken cancellationToken = default)
    {
        await using var db = await database.CreateDbContextAsync(cancellationToken);
        await Find(db, agent, key).ExecuteDeleteAsync(cancellationToken);
    }

    private static InMemoryChatHistoryProvider GetHistory(AIAgent agent) =>
        agent.GetService<ChatClientAgent>()?.ChatHistoryProvider as InMemoryChatHistoryProvider
        ?? throw new InvalidOperationException("Local conversations require an in-memory chat history provider.");

    private static IQueryable<ConversationEntity> Find(EvelynAppDbContext db, AIAgent agent, AgentSessionStoreKey key)
    {
        string isolationKey = GetIsolationKey(key);
        return db.Conversations.Where(c => c.AgentKey == agent.Name && c.IsolationKey == isolationKey && c.SessionKey == key.SessionId);
    }

    /// <summary>
    /// Builds the isolation key from all session partitions regardless of their insertion order.
    /// </summary>
    private static string GetIsolationKey(AgentSessionStoreKey key) =>
        key.Partitions is null ? string.Empty : JsonSerializer.Serialize(key.Partitions.OrderBy(pair => pair.Key, StringComparer.Ordinal));
}

#pragma warning restore MAAI001
