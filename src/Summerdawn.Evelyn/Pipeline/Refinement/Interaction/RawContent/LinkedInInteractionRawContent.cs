using Summerdawn.Evelyn.Database.Raw;

using static Summerdawn.Evelyn.JsonHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the raw LinkedIn messages loaded for one LinkedIn interaction.
/// </summary>
/// <param name="Messages">The raw LinkedIn messages in the interaction window.</param>
/// <param name="UserIdentityHelper">The configured user identity helper.</param>
public sealed record LinkedInInteractionRawContent(IReadOnlyList<LinkedInMessageRecord> Messages, IUserIdentityHelper UserIdentityHelper)
    : InteractionRawContent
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
                AddParticipant(participants, seen, UserIdentityHelper, null, message.FromName, message.SenderProfileUrl);

                string[] urls = ParseAndCleanStringArray(message.RecipientProfileUrlsJson);
                if (urls.Length == 0)
                {
                    AddParticipant(participants, seen, UserIdentityHelper, null, message.ToName, null);
                    continue;
                }

                foreach (string url in urls)
                {
                    AddParticipant(participants, seen, UserIdentityHelper, null, message.ToName, url);
                }
            }

            return participants;
        }
    }
}
