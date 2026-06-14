using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Conversion;

public sealed class ContactComparerTests
{
    public static IEnumerable<object?[]> MatchCases()
    {
        yield return ["alice@example.com", "Alice Example", null, "contact-alice", 0.98];
        yield return [null, "Alice Example", "https://www.linkedin.com/in/alice-example", "contact-alice", 1.0];
        yield return ["alice+new@example.com", "Alice Example", null, "contact-alice", 0.75];
        yield return [null, "Chris Example", null, null, null];
    }

    [Theory]
    [MemberData(nameof(MatchCases))]
    public void Match_WithKnownEvidence_ReturnsExpectedContact(string? emailAddress, string? displayName, string? linkedInProfileUrl, string? expectedContactId, double? expectedConfidence)
    {
        var comparer = new ContactComparer();
        var index = ContactLookupIndex.Create([ ConvertTestData.CreateContact("contact-alice", "Alice Example", (ContactIdentityType.EmailAddress, "alice@example.com"),
                (ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example")),
            ConvertTestData.CreateContact("contact-chris-1", "Chris Example", (ContactIdentityType.EmailAddress, "chris.one@example.com")),
            ConvertTestData.CreateContact("contact-chris-2", "Chris Example", (ContactIdentityType.EmailAddress, "chris.two@example.com")),
        ]);

        var result = comparer.Match(index, emailAddress, displayName, linkedInProfileUrl, DataSourceKind.EmailConversation, DataSourceMethod.Deterministic);

        if (expectedContactId is null)
        {
            Assert.Null(result);
            return;
        }

        Assert.NotNull(result);
        Assert.Equal(expectedContactId, result.ContactId);
        Assert.Equal(expectedConfidence, result.Confidence);
    }

    [Fact]
    public void Match_WithUniqueNormalizedNameAndNewEmail_SuggestsDerivedIdentity()
    {
        var comparer = new ContactComparer();
        var index = ContactLookupIndex.Create(
        [
            ConvertTestData.CreateContact("contact-alice", "Dr. Alice Example", (ContactIdentityType.LinkedInProfileUrl, "https://www.linkedin.com/in/alice-example")),
        ]);

        var result = comparer.Match(index, "alice@newco.example", "Alice Example", null, DataSourceKind.EmailConversation, DataSourceMethod.Deterministic);

        Assert.NotNull(result);
        Assert.Equal("contact-alice", result.ContactId);
        Assert.NotNull(result.SuggestedIdentity);
        Assert.Equal(ContactIdentityType.EmailAddress, result.SuggestedIdentity.Type);
        Assert.Equal("alice@newco.example", result.SuggestedIdentity.Value);
    }

    [Fact]
    public void Match_WithFirstNameOnly_DoesNotNameMatch()
    {
        var comparer = new ContactComparer();
        var index = ContactLookupIndex.Create(
        [
            ConvertTestData.CreateContact("contact-christoph", "Christoph"),
        ]);

        var result = comparer.Match(index, null, "Christoph", null, DataSourceKind.EmailConversation, DataSourceMethod.Deterministic);

        Assert.Null(result);
    }
}
