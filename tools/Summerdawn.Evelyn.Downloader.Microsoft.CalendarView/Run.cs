namespace Summerdawn.Evelyn.Downloader.Microsoft.CalendarView;

internal sealed record Run
{
    public required string Status { get; set; }

    public required string Resource { get; init; }

    public required string EndpointSegment { get; init; }

    public required string UserId { get; init; }

    public required string TenantId { get; init; }

    public required string OutputRoot { get; init; }

    public required string ResourceRoot { get; init; }

    public required string RunFolder { get; init; }

    public required string StartDateTime { get; init; }

    public required string EndDateTime { get; init; }

    public required string Select { get; init; }

    public string? NextLink { get; set; }

    public int LastCompletedPageNumber { get; set; }

    public required DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    public string? SourceRunFolder { get; init; }

    public int PageSize { get; init; }
}
