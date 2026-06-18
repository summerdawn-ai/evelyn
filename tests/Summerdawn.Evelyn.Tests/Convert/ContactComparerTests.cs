using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Convert;

public sealed class ContactComparerTests
{
    [Fact]
    public async Task MatchAsync_WithNormalizedEmailMatch_ReturnsExistingContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(CreateContact("contact-alice", "Alice Example", ("identity-alice", ContactIdentityType.EmailAddress, "alice@example.com")));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, " Alice@Example.com ", "Alice Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.Equal("contact-alice", result.ContactId);
        Assert.Equal(0.98, result.Confidence);
        Assert.Null(result.SuggestedIdentity);
    }

    [Fact]
    public async Task MatchAsync_WithLinkedInUrlMatch_ReturnsExistingContact()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(CreateContact("contact-alice", "Alice Example",
            ("identity-linkedin", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example")));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, null, "Alice Example", "https://www.linkedin.com/in/alice-example",
            DataSourceKind.LinkedInConnection, DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.Equal("contact-alice", result.ContactId);
        Assert.Equal(1.0, result.Confidence);
    }

    [Fact]
    public async Task MatchAsync_WithUniqueNormalizedNameAndNewEmail_SuggestsDerivedIdentity()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(CreateContact("contact-alice", "Dr. Alice Example",
            ("identity-linkedin", ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example")));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, "alice@newco.example", "Alice Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.Equal("contact-alice", result.ContactId);
        Assert.NotNull(result.SuggestedIdentity);
        Assert.Equal(ContactIdentityType.EmailAddress, result.SuggestedIdentity.Type);
        Assert.Equal("alice@newco.example", result.SuggestedIdentity.Value);
    }

    [Fact]
    public async Task MatchAsync_WithDuplicateNormalizedName_ReturnsNull()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(
            CreateContact("contact-chris-1", "Chris Example", ("identity-chris-1", ContactIdentityType.EmailAddress, "chris.one@example.com")),
            CreateContact("contact-chris-2", "Chris Example", ("identity-chris-2", ContactIdentityType.EmailAddress, "chris.two@example.com")));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, null, "Chris Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.Null(result);
    }

    [Fact]
    public async Task MatchAsync_WithFirstNameOnly_ReturnsNull()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(CreateContact("contact-christoph", "Christoph"));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, null, "Christoph", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.Null(result);
    }

    [Fact]
    public async Task MatchAsync_WithAutomatedEmail_ReturnsNull()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(CreateContact("contact-alice", "Alice Example"));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, "noreply@example.com", "Alice Example", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.Null(result);
    }

    [Fact]
    public async Task MatchAsync_WithSelfEmail_ReturnsNull()
    {
        await using var fixture = await DerivedDatabaseFixture.CreateAsync();
        await fixture.SaveContactGraphAsync(CreateContact("contact-self", "Bjorn Jarisch"));

        var comparer = new ContactComparer();
        await using var dbContext = fixture.CreateDbContext();

        var result = await comparer.MatchAsync(dbContext, "maverick@elemental.ch", "Bjorn Jarisch", null, DataSourceKind.EmailConversation,
            DataSourceMethod.Deterministic);

        Assert.Null(result);
    }

    private static ContactEntity CreateContact(string contactId, string displayName, params (string IdentityId, ContactIdentityType Type, string Value)[] identities)
    {
        string[] tokens = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? givenName = tokens.Length >= 2 ? tokens[0].Trim(',', ' ') : tokens.FirstOrDefault();
        string? familyName = tokens.Length >= 2 ? tokens[^1].Trim(',', ' ') : null;

        return new ContactEntity
        {
            Id = contactId,
            DisplayName = displayName,
            GivenName = givenName,
            FamilyName = familyName,
            PrimaryCompany = null,
            PrimaryTitle = null,
            StrengthScore = null,
            StrengthLabel = null,
            Summary = null,
            NeedsEnrichment = false,
            NeedsDeduplication = false,
            NeedsRollup = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "seed",
            Notes = [],
            Identities = identities
                .Select(identity => new ContactIdentityEntity
                {
                    Id = identity.IdentityId,
                    ContactId = contactId,
                    Type = identity.Type,
                    Value = identity.Value,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    IsPrimary = true,
                    SourceConfidence = 1.0,
                    SourceEvidence = "seed",
                })
                .ToList(),
        };
    }
}
