using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class MicrosoftGraphContinuationTokenTests
{
    [Fact]
    public void Create_CalendarDownload_UsesTheNewestFiveYearSlice()
    {
        var overallStart = DateTime.ParseAsUtc("2020-01-01T00:00:00Z");
        var overallEnd = DateTime.ParseAsUtc("2026-01-01T00:00:00Z");

        var token = MicrosoftGraphContinuationToken.Create("user@example.com", MicrosoftImportResource.Calendar, null, null, overallStart.ToString("O"), overallEnd.ToString("O"), 200);

        Assert.True(token.IsCalendar);
        Assert.Equal(overallStart.ToString("O"), token.OverallStartDateTime);
        Assert.Equal(overallEnd.ToString("O"), token.OverallEndDateTime);
        Assert.Equal(overallEnd.AddDays(-1825).ToUniversalTime().ToString("O"), token.SliceStartDateTime);
        Assert.Equal(overallEnd.ToUniversalTime().ToString("O"), token.SliceEndDateTime);
        Assert.Contains("startDateTime=", token.RequestUrl);
        Assert.Contains("endDateTime=", token.RequestUrl);
    }

    [Fact]
    public void Advance_CalendarDownload_WithGraphNextLink_StaysOnTheSameSlice()
    {
        var overallStart = DateTime.ParseAsUtc("2020-01-01T00:00:00Z");
        var overallEnd = DateTime.ParseAsUtc("2026-01-01T00:00:00Z");
        var token = MicrosoftGraphContinuationToken.Create("user@example.com", MicrosoftImportResource.Calendar, null, null, overallStart.ToString("O"), overallEnd.ToString("O"), 200);

        var next = token.Advance("https://graph.microsoft.com/v1.0/users/user@example.com/calendar/calendarView?startDateTime=2021-01-02T00%3A00%3A00.0000000Z&endDateTime=2026-01-01T00%3A00%3A00.0000000Z&%24skiptoken=abc");
        string requestedUrl = Uri.UnescapeDataString(next.RequestUrl);

        Assert.False(next.IsDone);
        Assert.Equal(token.OverallStartDateTime, next.OverallStartDateTime);
        Assert.Equal(token.OverallEndDateTime, next.OverallEndDateTime);
        Assert.Equal(token.SliceStartDateTime, next.SliceStartDateTime);
        Assert.Equal(token.SliceEndDateTime, next.SliceEndDateTime);
        Assert.Contains("$skiptoken=abc", requestedUrl);
        Assert.Contains("startDateTime=2021-01-02T00:00:00.0000000Z", requestedUrl);
    }

    [Fact]
    public void Advance_CalendarDownload_IteratesAcrossMultipleSlicesUntilDone()
    {
        var overallStart = DateTime.ParseAsUtc("2015-01-01T00:00:00Z");
        var overallEnd = DateTime.ParseAsUtc("2026-01-01T00:00:00Z");
        var token = MicrosoftGraphContinuationToken.Create("user@example.com", MicrosoftImportResource.Calendar, null, null, overallStart.ToString("O"), overallEnd.ToString("O"), 200);

        var slices = new List<(string Start, string End)>();
        while (!token.IsDone)
        {
            slices.Add((token.SliceStartDateTime!, token.SliceEndDateTime!));
            token = token.Advance(null);
        }

        Assert.Equal(3, slices.Count);
        Assert.Equal(overallStart.ToString("O"), slices[^1].Start);
        Assert.Equal(slices[0].Start, slices[1].End);
        Assert.Equal(slices[1].Start, slices[2].End);
    }
}
