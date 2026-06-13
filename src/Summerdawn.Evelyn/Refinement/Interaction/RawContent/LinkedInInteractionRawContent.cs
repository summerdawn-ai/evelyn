using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents the raw LinkedIn messages loaded for one LinkedIn interaction.
/// </summary>
/// <param name="Messages">The raw LinkedIn messages in the interaction window.</param>
public sealed record LinkedInInteractionRawContent(IReadOnlyList<RawLinkedInMessageRecord> Messages)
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
                AddParticipant(participants, seen, null, message.FromName, message.SenderProfileUrl);

                string[] urls = ConversionHeuristics.ParseStringArray(message.RecipientProfileUrlsJson);
                if (urls.Length == 0)
                {
                    AddParticipant(participants, seen, null, message.ToName, null);
                    continue;
                }

                foreach (string url in urls)
                {
                    AddParticipant(participants, seen, null, message.ToName, url);
                }
            }

            return participants;
        }
    }
}
