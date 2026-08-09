namespace Summerdawn.Evelyn.App.Models;

/// <summary>
/// Represents a single chat bubble in the app conversation transcript.
/// </summary>
public sealed class ChatMessage
{
    /// <summary>
    /// Gets or sets the message text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the message was authored by the user.
    /// </summary>
    public bool IsUser { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the message was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets a value indicating whether the message was authored by the agent.
    /// </summary>
    public bool IsAgent => !IsUser;

    /// <summary>
    /// Gets the local-time label shown under the message bubble.
    /// </summary>
    public string TimeLabel => CreatedAtUtc.ToLocalTime().ToString("HH:mm");
}
