using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Tests.Helpers;

public sealed class UserIdentityHelperTests
{
    private readonly IUserIdentityHelper helper = new UserIdentityHelper(
        Options.Create(
            new UserIdentityHelperOptions
            {
                User = new UserOptions
                {
                    EmailAddresses =
                    [
                        "maverick@elemental.ch",
                        "%@summerdawn.ai",
                        "bjoern.jarisch@%",
                    ],
                    Names =
                    [
                        "Björn Jarisch",
                        "Björn%",
                        "% Maverick",
                    ],
                    ProfileUrls =
                    [
                        "https://www.linkedin.com/in/singularitopian",
                        "https://www.linkedin.com/in/bjorn%",
                    ],
                },
            }));

    [Theory]
    [InlineData("maverick@elemental.ch", true)]
    [InlineData("MAVERICK@ELEMENTAL.CH", true)]
    [InlineData("  MAVERICK@ELEMENTAL.CH  ", true)]
    [InlineData("bj@summerdawn.ai", true)]
    [InlineData("bjoern.jarisch@example.com", true)]
    [InlineData("alice@example.com", false)]
    [InlineData("bjoern@example.com", false)]
    public void IsUserEmail_MatchesConfiguredPatterns(string value, bool expected)
    {
        bool result = helper.IsUserEmail(value);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("Björn Jarisch", true)]
    [InlineData("björn jarisch", true)]
    [InlineData("Björn Oliver", true)]
    [InlineData("Bjorn Jarisch", true)]
    [InlineData("Captain Maverick", true)]
    [InlineData("Alice Example", false)]
    [InlineData("Bjoern Jarisch", false)]
    public void IsUserName_MatchesConfiguredPatterns(string value, bool expected)
    {
        bool result = helper.IsUserName(value);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void RemoveUserEmails_FiltersMatchingEntries()
    {
        string[] result = helper.RemoveUserEmails(
        [
            "alice@example.com",
            "MAVERICK@ELEMENTAL.CH",
            "bj@summerdawn.ai",
            null,
            " bjoern.jarisch@example.com ",
            "bob@example.com",
        ]);

        Assert.Equal(["alice@example.com", "bob@example.com"], result);
    }

    [Fact]
    public void RemoveUserNames_FiltersMatchingEntries()
    {
        string[] result = helper.RemoveUserNames(
        [
            "Alice Example",
            " Björn Jarisch ",
            "Björn Oliver",
            "Captain Maverick",
            null,
            "Bob Example",
        ]);

        Assert.Equal(["Alice Example", "Bob Example"], result);
    }

    [Theory]
    [InlineData("https://www.linkedin.com/in/singularitopian", true)]
    [InlineData("https://www.linkedin.com/in/bjorn-jarisch", true)]
    [InlineData("https://www.linkedin.com/in/alice-example", false)]
    public void IsUserProfileUrl_MatchesConfiguredPatterns(string value, bool expected)
    {
        bool result = helper.IsUserProfileUrl(value);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void IsUserEmail_WithMultiplePercents_DoesNotTreatPatternAsWildcard()
    {
        var customHelper = new UserIdentityHelper(
            Options.Create(
                new UserIdentityHelperOptions
                {
                    User = new UserOptions
                    {
                        EmailAddresses = ["bj%jarisch@%"],
                    },
                }));

        bool result = customHelper.IsUserEmail("bjoern.jarisch@example.com");

        Assert.False(result);
    }
}
