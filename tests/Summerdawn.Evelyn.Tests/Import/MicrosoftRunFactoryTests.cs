using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Import;

namespace Summerdawn.Evelyn.Tests.Import;

public sealed class MicrosoftRunFactoryTests
{
    [Fact]
    public void CreateIncremental_AddsLastModifiedCutoffForMessages()
    {
        string tempRoot = CreateTempRoot();
        try
        {
            var factory = CreateFactory();
            var sourceRun = CreateSourceRun(
                resource: "email",
                tempRoot,
                status: "done",
                filter: "isRead eq false",
                select: "id,subject",
                startedAtUtc: DateTime.ParseAsUtc("2026-06-01T10:00:00Z"),
                pageSize: 321);

            var incrementalRun = factory.CreateIncremental(sourceRun);

            string expectedCutoff = sourceRun.StartedAtUtc.ToUniversalTime().ToString("O");
            Assert.Equal(sourceRun.OutputRoot, incrementalRun.OutputRoot);
            Assert.Equal(sourceRun.Select, incrementalRun.Select);
            Assert.Equal(sourceRun.PageSize, incrementalRun.PageSize);
            Assert.Equal($"({sourceRun.Filter}) and lastModifiedDateTime ge {expectedCutoff}", incrementalRun.Filter);
            Assert.Contains($"$filter={Uri.EscapeDataString(incrementalRun.Filter!)}", incrementalRun.NextLink);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void CreateIncremental_UsesThirtyDayOverlapForCalendar()
    {
        string tempRoot = CreateTempRoot();
        try
        {
            var factory = CreateFactory();
            var sourceRun = CreateSourceRun(
                resource: "calendar",
                tempRoot,
                status: "done",
                select: "id,changeKey,subject",
                startedAtUtc: DateTime.ParseAsUtc("2026-06-10T08:30:00Z"));

            var now = DateTime.ParseAsUtc("2026-06-23T15:00:00Z");
            var incrementalRun = factory.CreateIncremental(sourceRun, now);

            string expectedStart = sourceRun.StartedAtUtc.AddDays(-30).ToUniversalTime().ToString("O");
            string expectedEnd = DateTime.SpecifyKind(now.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc).ToString("O");

            Assert.Null(incrementalRun.Filter);
            Assert.Equal(expectedStart, incrementalRun.StartDateTime);
            Assert.Equal(expectedEnd, incrementalRun.EndDateTime);
            Assert.Equal(expectedStart, incrementalRun.CalendarSliceStartDateTime);
            Assert.Equal(expectedEnd, incrementalRun.CalendarSliceEndDateTime);
            Assert.Equal(sourceRun.PageSize, incrementalRun.PageSize);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void Create_ThrowsWhenCalendarFilterIsProvided()
    {
        var factory = CreateFactory();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            factory.Create(
                MicrosoftDownloadResource.Calendar,
                output: Path.GetTempPath(),
                filter: "isCancelled eq false",
                select: "id,subject",
                start: DateTime.ParseAsUtc("2026-06-01T00:00:00Z"),
                end: DateTime.ParseAsUtc("2026-06-02T00:00:00Z")));

        Assert.Equal("Filtering is not supported for the calendar view.", exception.Message);
    }

    private static MicrosoftRunFactory CreateFactory() =>
        new(Options.Create(new MicrosoftConnectorOptions
        {
            TenantId = "tenant-id",
            UserId = "user@example.com",
        }));

    private static MicrosoftRun CreateSourceRun(
        string resource,
        string outputRoot,
        string status,
        string? filter = null,
        string? select = null,
        DateTime? startedAtUtc = null,
        int pageSize = 200)
    {
        startedAtUtc ??= DateTime.ParseAsUtc("2026-06-01T10:00:00Z");

        string resourceRoot = Path.Combine(outputRoot, "Microsoft", "user@example.com", resource);
        string runFolder = Path.Combine(resourceRoot, "20260601T100000Z");

        return new MicrosoftRun
        {
            Status = status,
            Resource = resource,
            EndpointSegment = resource switch
            {
                "email" => "messages",
                "calendar" => "calendar/calendarView",
                _ => "contacts",
            },
            UserId = "user@example.com",
            TenantId = "tenant-id",
            OutputRoot = outputRoot,
            ResourceRoot = resourceRoot,
            RunFolder = runFolder,
            Filter = filter,
            StartDateTime = null,
            EndDateTime = null,
            CalendarSliceStartDateTime = null,
            CalendarSliceEndDateTime = null,
            Select = select ?? "id",
            NextLink = null,
            LastCompletedPageNumber = 0,
            StartedAtUtc = startedAtUtc.Value,
            CompletedAtUtc = status == "done" ? startedAtUtc : null,
            PageSize = pageSize,
        };
    }

    private static string CreateTempRoot()
    {
        string path = Path.Combine(Path.GetTempPath(), "summerdawn-evelyn-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
