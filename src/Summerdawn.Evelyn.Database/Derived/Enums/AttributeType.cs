namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Specifies the broad semantic family of an attribute.
/// </summary>
public enum AttributeType
{
    /// <summary>
    /// Specifies an attribute about a topic, theme, or subject.
    /// </summary>
    Topic,

    /// <summary>
    /// Specifies an attribute about a place or geographic location.
    /// </summary>
    Location,

    /// <summary>
    /// Specifies an attribute about a person or relationship to a person.
    /// </summary>
    Person,

    /// <summary>
    /// Specifies an attribute about an organization or company.
    /// </summary>
    Organization,

    /// <summary>
    /// Specifies an attribute about a role, title, or occupation.
    /// </summary>
    Occupation,

    /// <summary>
    /// Specifies an attribute about a date or date-based fact.
    /// </summary>
    Date,

    /// <summary>
    /// Specifies an imported label from a source system.
    /// </summary>
    ImportedLabel,
}

