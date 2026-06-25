namespace Summerdawn.Evelyn;

/// <summary>
/// Determines whether emails or names belong to the configured user and filters them from candidate sets.
/// </summary>
public interface IUserIdentityHelper
{
    /// <summary>
    /// Determines whether the supplied email matches a configured user email pattern.
    /// </summary>
    public bool IsUserEmail(string? value);

    /// <summary>
    /// Removes configured user email addresses from a candidate set.
    /// </summary>
    public string[] RemoveUserEmails(IEnumerable<string?> values);

    /// <summary>
    /// Determines whether the supplied name matches a configured user-name pattern.
    /// </summary>
    public bool IsUserName(string? value);

    /// <summary>
    /// Removes configured user names from a candidate set.
    /// </summary>
    public string[] RemoveUserNames(IEnumerable<string?> values);
}
