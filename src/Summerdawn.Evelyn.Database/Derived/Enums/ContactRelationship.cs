namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Specifies the derived relationship category between the user and a contact.
/// </summary>
public enum ContactRelationship
{
    /// <summary>
    /// Indicates that there is not enough evidence to determine a reliable relationship category.
    /// </summary>
    Unknown,

    /// <summary>
    /// Indicates that no listed category applies even though the relationship is known.
    /// </summary>
    Other,

    /// <summary>
    /// Indicates a professional relationship.
    /// </summary>
    Professional,

    /// <summary>
    /// Indicates a personal relationship that does not fit a narrower category.
    /// </summary>
    Personal,

    /// <summary>
    /// Indicates a friend relationship.
    /// </summary>
    Friend,

    /// <summary>
    /// Indicates a family relationship.
    /// </summary>
    Family,

    /// <summary>
    /// Indicates a recruiter relationship.
    /// </summary>
    Recruiter,

    /// <summary>
    /// Indicates a client relationship.
    /// </summary>
    Client,

    /// <summary>
    /// Indicates a mentor relationship.
    /// </summary>
    Mentor,

    /// <summary>
    /// Indicates a mentee relationship.
    /// </summary>
    Mentee,

    /// <summary>
    /// Indicates a partner relationship.
    /// </summary>
    Partner,
}
