namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Specifies the category of a contact or interaction note.
/// </summary>
public enum NoteType
{
    /// <summary>
    /// Specifies a note entered directly by the user.
    /// </summary>
    UserNote,

    /// <summary>
    /// Specifies prose imported directly from a source system.
    /// </summary>
    ImportedNote,

    /// <summary>
    /// Specifies a tag or category label imported directly from a source system.
    /// </summary>
    ImportedTag,

    /// <summary>
    /// Specifies a note that captures meeting-specific summary or memo content.
    /// </summary>
    MeetingMemo,

    /// <summary>
    /// Specifies an excerpt copied from a public profile source.
    /// </summary>
    ProfileExcerpt,
}

