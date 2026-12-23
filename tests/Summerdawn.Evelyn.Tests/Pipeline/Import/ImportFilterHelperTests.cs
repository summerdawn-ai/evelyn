using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Tests.Pipeline.Import;

public sealed class ImportFilterHelperTests
{
    private static readonly DateTimeOffset NowUtc = new(2026, 9, 29, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(MicrosoftResource.Email, "receivedDateTime gt 2026-07-01T12:00:00.0000000+00:00")]
    [InlineData(MicrosoftResource.Calendar, "startAtUtc gt 2026-07-01T12:00:00.0000000+00:00")]
    public void GetAgeFilter_WithDuration_UsesResourceSpecificMicrosoftTimestamp(MicrosoftResource resource, string expected)
    {
        Assert.Equal(expected, ImportFilterHelper.GetMicrosoftFilter(resource, "P90D", NowUtc));
    }

    [Fact]
    public void GetAgeFilter_WithTimestamp_UsesFixedUtcCutoff()
    {
        Assert.Equal("receivedDateTime gt 2024-06-01T12:00:00.0000000+00:00",
            ImportFilterHelper.GetMicrosoftFilter(MicrosoftResource.Email, "2024-06-01T13:00:00+01:00", NowUtc));
    }

    [Fact]
    public void GetCalendarFilter_ProducesAnExclusiveCalendarWindowStart()
    {
        string? filter = ImportFilterHelper.GetMicrosoftFilter(MicrosoftResource.Calendar, "P90D", NowUtc);

        Assert.NotNull(filter);
        Assert.Equal(new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc),
            ImportFilterHelper.ParseMicrosoftCalendarWindow(filter).Start);
    }

    [Fact]
    public void GetLinkedInInboxFilter_ProducesFilterAcceptedByInboxWorker()
    {
        string? filter = ImportFilterHelper.GetLinkedInFilter(LinkedInResource.Inbox, "P18M", NowUtc);

        Assert.Equal("sentAtUtc gt 2025-03-29T12:00:00.0000000+00:00", filter);
        Assert.NotNull(ImportFilterHelper.ParseLinkedInFilter(filter, LinkedInResource.Inbox));
    }

    [Fact]
    public void GetFilters_DoesNotApplyInteractionAgeToContactsOrConnections()
    {
        Assert.Null(ImportFilterHelper.GetMicrosoftFilter(MicrosoftResource.Contacts, "P90D"));
        Assert.Null(ImportFilterHelper.GetLinkedInFilter(LinkedInResource.Connections, "P90D"));
    }

    [Theory]
    [InlineData("P0D")]
    [InlineData("5 years")]
    [InlineData("2024-06-01T12:00:00")]
    public void GetAgeFilter_WithInvalidMaxAge_ThrowsFormatException(string value)
    {
        Assert.Throws<FormatException>(() => ImportFilterHelper.GetMicrosoftFilter(MicrosoftResource.Email, value, NowUtc));
    }

    [Fact]
    public void GetFilters_WithInvalidMaxAgeOnNonInteractionResource_ThrowsFormatException()
    {
        Assert.Throws<FormatException>(() => ImportFilterHelper.GetMicrosoftFilter(MicrosoftResource.Contacts, "invalid", NowUtc));
        Assert.Throws<FormatException>(() => ImportFilterHelper.GetLinkedInFilter(LinkedInResource.Connections, "invalid", NowUtc));
    }
}
