namespace Summerdawn.Evelyn.App.Models;

/// <summary>
/// Represents the persisted app session state restored between launches.
/// </summary>
/// <param name="ConnectionSettings">The saved connection settings, when configured.</param>
/// <param name="ConversationId">The current provider conversation identifier, when available.</param>
/// <param name="Messages">The restored chat transcript.</param>
public sealed record AppSessionSnapshot(ConnectionSettings? ConnectionSettings, string? ConversationId, IReadOnlyList<ChatMessage> Messages);
