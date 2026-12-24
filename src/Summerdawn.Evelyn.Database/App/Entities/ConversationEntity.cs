using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Represents one local agent conversation within a caller partition.
/// </summary>
[Table("Conversation")]
[Index(nameof(AgentKey), nameof(IsolationKey), nameof(SessionKey), IsUnique = true)]
public sealed class ConversationEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the internal database identifier.
    /// </summary>
    [Key]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the agent key.
    /// </summary>
    public required string AgentKey { get; set; }

    /// <summary>
    /// Gets or sets the ordered session partitions, including the owner or authenticated federation grant.
    /// </summary>
    public required string IsolationKey { get; set; }

    /// <summary>
    /// Gets or sets the opaque session identifier supplied by the caller or protocol.
    /// </summary>
    public required string SessionKey { get; set; }

    /// <summary>
    /// Gets or sets the number of persisted messages.
    /// </summary>
    public int MessageCount { get; set; }

    /// <summary>
    /// Gets the UTC creation timestamp.
    /// </summary>
    public DateTime CreatedUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp of the last turn.
    /// </summary>
    public DateTime LastUpdatedUtc { get; private set; }

    /// <summary>
    /// Gets the messages in the conversation.
    /// </summary>
    public List<ConversationMessageEntity> Messages { get; } = [];
}
