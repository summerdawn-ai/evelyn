using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Represents one message in the model-facing history.
/// </summary>
[Table("ConversationMessage")]
[Index(nameof(ConversationId), nameof(Sequence), IsUnique = true)]
public sealed class ConversationMessageEntity : IHasCreatedUtc
{
    /// <summary>
    /// Gets or sets the local message identifier, independent of any provider message ID.
    /// </summary>
    [Key]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the owning conversation identifier.
    /// </summary>
    public required string ConversationId { get; set; }

    /// <summary>
    /// Gets or sets the previous message in the agent's session, which may differ from the previous message in commit order.
    /// </summary>
    public string? ParentMessageId { get; set; }

    /// <summary>
    /// Gets or sets the zero-based message position.
    /// </summary>
    public required int Sequence { get; set; }

    /// <summary>
    /// Gets or sets the message role.
    /// </summary>
    public required string Role { get; set; }

    /// <summary>
    /// Gets or sets the plain text for display and search.
    /// </summary>
    public required string Text { get; set; }

    /// <summary>
    /// Gets or sets the complete structured chat message for replay.
    /// </summary>
    public required string MessageJson { get; set; }

    /// <summary>
    /// Gets the UTC creation timestamp.
    /// </summary>
    public DateTime CreatedUtc { get; private set; }
}
