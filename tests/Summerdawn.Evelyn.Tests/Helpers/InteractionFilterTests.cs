using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Helpers;

public sealed class InteractionFilterTests
{
    private readonly InteractionFilter filter = new(
        new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserOptions
                    {
                        EmailAddresses =
                        [
                            "maverick@elemental.ch",
                            "me@singularitopian.com",
                        ],
                        Names =
                        [
                            "Björn%",
                        ],
                        ProfileUrls =
                        [
                            "https://www.linkedin.com/in/singularitopian",
                        ],
                    },
                })));

    [Fact]
    public void Evaluate_WithSelfOnlyEmailConversation_FiltersAsIrrelevant()
    {
        var candidate = new InteractionFilterCandidate(
            InteractionType.EmailConversation,
            DataSourceKind.EmailConversation,
            "Alias sync",
            "Alias sync",
            [
                new InteractionFilterParticipant("maverick@elemental.ch", "Björn Jarisch", null, true, 0),
                new InteractionFilterParticipant("me@singularitopian.com", "Björn Jarisch", null, false, 1),
            ]);

        var result = filter.Evaluate(candidate);

        Assert.True(result.IsIrrelevant);
        Assert.Equal("Every observed email participant matches the configured user identities.", result.Reason);
    }

    [Theory]
    [InlineData("Temu", "temu@orders.temu.com", "Your Temu order confirmation (#PO-192-01249861038630631)", "The email conversation looks like transactional system mail based on its subject and non-person sender labels.")]
    [InlineData("GitHub", "notifications@github.com", "[summerdawn-ai/kagami] Investigating CLI interface and sync architecture", "The email conversation only contains automated participants after removing the configured user identities.")]
    public void Evaluate_WithAutomatedEmailConversation_FiltersAsIrrelevant(string senderName, string senderAddress, string subject, string expectedReason)
    {
        var candidate = new InteractionFilterCandidate(
            InteractionType.EmailConversation,
            DataSourceKind.EmailConversation,
            subject,
            subject,
            [
                new InteractionFilterParticipant(senderAddress, senderName, null, true, 0),
                new InteractionFilterParticipant("maverick@elemental.ch", "Björn Jarisch", null, false, 1),
            ]);

        var result = filter.Evaluate(candidate);

        Assert.True(result.IsIrrelevant);
        Assert.Equal(expectedReason, result.Reason);
    }

    [Fact]
    public void Evaluate_WithLargeAudienceEmailConversation_FiltersAsIrrelevant()
    {
        var participants = Enumerable.Range(1, 21)
            .Select(index => new InteractionFilterParticipant($"person{index}@example.com", $"Person {index}", null, false, index))
            .ToArray();
        var candidate = new InteractionFilterCandidate(
            InteractionType.EmailConversation,
            DataSourceKind.EmailConversation,
            "Neighborhood update",
            "Neighborhood update",
            [new InteractionFilterParticipant("organizer@example.com", "Organizer Example", null, true, 0), .. participants]);

        var result = filter.Evaluate(candidate);

        Assert.True(result.IsIrrelevant);
        Assert.Equal("The email conversation has 22 distinct meaningful participants, which looks like a broadcast or newsletter thread.", result.Reason);
    }

    [Fact]
    public void Evaluate_WithAnonymousLinkedInConversation_FiltersAsIrrelevant()
    {
        var candidate = new InteractionFilterCandidate(
            InteractionType.LinkedInConversation,
            DataSourceKind.LinkedInConversation,
            "Looking for a New Challenge?",
            "Looking for a New Challenge?",
            [
                new InteractionFilterParticipant(null, "Björn Jarisch", "https://www.linkedin.com/in/singularitopian", true, 0),
                new InteractionFilterParticipant(null, "LinkedIn Member", null, false, 1),
            ]);

        var result = filter.Evaluate(candidate);

        Assert.True(result.IsIrrelevant);
        Assert.Equal("The LinkedIn conversation only exposes anonymous 'LinkedIn Member' placeholder participants.", result.Reason);
    }

    [Fact]
    public void Evaluate_WithSponsoredLinkedInConversation_FiltersAsIrrelevant()
    {
        var candidate = new InteractionFilterCandidate(
            InteractionType.LinkedInConversation,
            DataSourceKind.LinkedInConversation,
            "Sponsored Conversation",
            "Sponsored Conversation",
            [
                new InteractionFilterParticipant(null, "Recruiter Example", "https://www.linkedin.com/in/recruiter-example", false, 0),
            ]);

        var result = filter.Evaluate(candidate);

        Assert.True(result.IsIrrelevant);
        Assert.Equal("The LinkedIn conversation is marked as a sponsored conversation.", result.Reason);
    }

    [Fact]
    public void GetMeaningfulParticipants_RemovesSelfAutomatedAndAnonymousParticipants()
    {
        var candidate = new InteractionFilterCandidate(
            InteractionType.LinkedInConversation,
            DataSourceKind.LinkedInConversation,
            "Conversation",
            "Conversation",
            [
                new InteractionFilterParticipant("maverick@elemental.ch", "Björn Jarisch", null, true, 0),
                new InteractionFilterParticipant("notifications@github.com", "GitHub", null, true, 1),
                new InteractionFilterParticipant(null, "LinkedIn Member", null, false, 2),
                new InteractionFilterParticipant(null, "Alice Example", "https://www.linkedin.com/in/alice-example", false, 3),
            ]);

        var meaningfulParticipants = filter.GetMeaningfulParticipants(candidate);

        var participant = Assert.Single(meaningfulParticipants);
        Assert.Equal("Alice Example", participant.Name);
    }
}
