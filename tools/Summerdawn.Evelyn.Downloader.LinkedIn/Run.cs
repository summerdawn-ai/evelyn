namespace Summerdawn.Evelyn.Downloader.LinkedIn;

internal sealed record Run
{
    public required string Status { get; set; }

    public required string Resource { get; init; }

    public required string Domain { get; init; }

    public required string UserId { get; init; }

    public required string OutputRoot { get; init; }

    public required string ResourceRoot { get; init; }

    public required string RunFolder { get; init; }

    /// <summary>
    /// The LinkedIn snapshot API start offset for the next page to fetch.
    /// Null means the run is done.
    /// </summary>
    public int? NextStart { get; set; }

    public int LastCompletedPageNumber { get; set; }

    public required DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; set; }

    public string? SourceRunFolder { get; init; }
}
