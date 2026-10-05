using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class ContactResponseParserTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    public void TryParse_WithInvalidPayload_ReturnsNull(string response)
    {
        Assert.Null(ContactResponseParser.TryParseEnrichmentResult(response));
        Assert.Null(ContactResponseParser.TryParseRollupPatch(response));
        Assert.Null(ContactResponseParser.TryParseAttributionDecision(response));
    }

    [Fact]
    public void TryParse_WithExpandedDesiredState_ParsesContactAttributesAndNotes()
    {
        string response =
            """
            {
              "contact": {
                "displayName": "Alice Example",
                "givenName": "Alice",
                "familyName": "Example",
                "primaryCompany": "Example Corp",
                "primaryTitle": "Founder"
              },
              "summary": "Founder building AI developer tools.",
              "attributes": [
                {
                  "type": "Topic",
                  "value": "AI",
                  "relation": "interested-in",
                  "stability": "Durable"
                },
                {
                  "type": "Organization",
                  "value": "Example Corp",
                  "relation": "founded",
                  "stability": "Permanent"
                }
              ],
              "notes": [
                {
                  "type": "ProfileExcerpt",
                  "text": "Public profile highlights AI tooling work."
                }
              ]
            }
            """;

        var result = ContactResponseParser.TryParseEnrichmentResult(response);

        Assert.NotNull(result);
        Assert.Equal("Alice Example", result!.Contact.DisplayName);
        Assert.Equal("Alice", result.Contact.GivenName);
        Assert.Equal("Example", result.Contact.FamilyName);
        Assert.Equal("Example Corp", result.Contact.PrimaryCompany);
        Assert.Equal("Founder", result.Contact.PrimaryTitle);
        Assert.Equal("Founder building AI developer tools.", result.Summary);
        Assert.Collection(
            result.Attributes,
            attribute =>
            {
                Assert.Equal(AttributeType.Topic, attribute.Type);
                Assert.Equal("AI", attribute.Value);
                Assert.Equal("interested-in", attribute.Relation);
                Assert.Equal(AttributeStability.Durable, attribute.Stability);
            },
            attribute =>
            {
                Assert.Equal(AttributeType.Organization, attribute.Type);
                Assert.Equal("Example Corp", attribute.Value);
                Assert.Equal("founded", attribute.Relation);
                Assert.Equal(AttributeStability.Permanent, attribute.Stability);
            });
        var note = Assert.Single(result.Notes);
        Assert.Equal(NoteType.ProfileExcerpt, note.Type);
        Assert.Equal("Public profile highlights AI tooling work.", note.Text);
    }

    [Fact]
    public void TryParse_WithLegacyTopics_FallsBackToTopicAttributes()
    {
        string response =
            """
            {
              "contact": {
                "displayName": "Alice Example",
                "givenName": "Alice",
                "familyName": "Example",
                "primaryCompany": null,
                "primaryTitle": null
              },
              "summary": null,
              "topics": ["AI", "Developer Tools", "AI"],
              "notes": []
            }
            """;

        var result = ContactResponseParser.TryParseEnrichmentResult(response);

        Assert.NotNull(result);
        Assert.Collection(
            result!.Attributes,
            attribute =>
            {
                Assert.Equal(AttributeType.Topic, attribute.Type);
                Assert.Equal("AI", attribute.Value);
                Assert.Equal("about", attribute.Relation);
            },
            attribute =>
            {
                Assert.Equal(AttributeType.Topic, attribute.Type);
                Assert.Equal("Developer Tools", attribute.Value);
                Assert.Equal("about", attribute.Relation);
            });
        Assert.Empty(result.Notes);
    }
}
