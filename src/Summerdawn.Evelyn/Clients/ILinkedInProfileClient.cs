namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Fetches normalized public LinkedIn profile data from an external API.
/// </summary>
public interface ILinkedInProfileClient
{
    /// <summary>
    /// Fetches one public LinkedIn profile by URL.
    /// </summary>
    /// <param name="profileUrl">
    /// The public LinkedIn profile URL.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    /// <returns>
    /// The normalized LinkedIn profile result when the fetch succeeded.
    /// </returns>
    public Task<LinkedInProfileClientResult?> GetProfileAsync(
        string profileUrl, CancellationToken cancellationToken = default);
}
