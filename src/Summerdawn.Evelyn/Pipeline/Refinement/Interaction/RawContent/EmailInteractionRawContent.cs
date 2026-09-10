using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the raw email messages loaded for one email interaction.
/// </summary>
/// <param name="Messages">The raw email messages in the interaction window.</param>
/// <param name="UserIdentityHelper">The configured user identity helper.</param>
public sealed record EmailInteractionRawContent(IReadOnlyList<MicrosoftEmailRecord> Messages, IUserIdentityHelper UserIdentityHelper) : InteractionRawContent
{
    /// <inheritdoc />
    public override IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> ParticipantCandidates
    {
        get
        {
            var participants = new List<(string? Address, string? Name, string? LinkedInProfileUrl)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var message in Messages)
            {
                AddParticipant(participants, seen, UserIdentityHelper, message.SenderAddress ?? message.FromAddress, message.SenderName ?? message.FromName, null);
                foreach (var participant in message.Participants)
                {
                    AddParticipant(participants, seen, UserIdentityHelper, participant.Address, participant.DisplayName, null);
                }
            }

            return participants;
        }
    }
}
