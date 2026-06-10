using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the raw email messages and participants loaded for one email interaction.
/// </summary>
/// <param name="Messages">The raw email messages in the interaction window.</param>
/// <param name="Participants">The raw email participant rows for the loaded messages.</param>
public sealed record EmailInteractionRawContent(
    IReadOnlyList<RawEmailMessageRecord> Messages,
    IReadOnlyList<RawEmailParticipantRecord> Participants) : InteractionRawContent
{
    /// <inheritdoc />
    public override IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> ParticipantCandidates
    {
        get
        {
            var participants = new List<(string? Address, string? Name, string? LinkedInProfileUrl)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var messageIds = Messages.Select(message => message.MessageId).ToHashSet(StringComparer.Ordinal);

            foreach (var message in Messages)
            {
                AddParticipant(participants, seen, message.SenderAddress ?? message.FromAddress, message.SenderName ?? message.FromName, null);
            }

            foreach (var participant in Participants.Where(participant => messageIds.Contains(participant.MessageId)))
            {
                AddParticipant(participants, seen, participant.Address, participant.DisplayName, null);
            }

            return participants;
        }
    }
}
