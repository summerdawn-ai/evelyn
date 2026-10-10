using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

using Microsoft.EntityFrameworkCore;

namespace Summerdawn.Evelyn.Database.App;

/// <summary>
/// Represents one saved external credential or login session.
/// </summary>
[Table("Credential")]
[Index(nameof(Category), nameof(Key), IsUnique = true)]
public sealed class CredentialEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the credential.
    /// </summary>
    [Key]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the category of the configured owner.
    /// </summary>
    public required CredentialCategory Category { get; set; }

    /// <summary>
    /// Gets or sets the configured owner's unique name within its category.
    /// </summary>
    public required string Key { get; set; }

    /// <summary>
    /// Gets or sets the format of the unprotected payload.
    /// </summary>
    [Required]
    public required CredentialValueType Type { get; set; }

    /// <summary>
    /// Gets or sets the protection method used for the saved value.
    /// </summary>
    [Required]
    public CredentialStorageMethod StorageMethod { get; set; }

    /// <summary>
    /// Gets or sets the payload bytes or the reference to an OS-protected secret.
    /// </summary>
    public required byte[] Value { get; set; }

    /// <summary>
    /// Gets the UTC creation timestamp.
    /// </summary>
    public DateTime CreatedUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp of the last update.
    /// </summary>
    public DateTime LastUpdatedUtc { get; private set; }
}
