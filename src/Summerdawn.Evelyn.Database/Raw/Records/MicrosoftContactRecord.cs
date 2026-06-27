namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one Microsoft contact row loaded from the raw database.
/// </summary>
/// <param name="ContactId">The source contact identifier.</param>
/// <param name="DisplayName">The source display name.</param>
/// <param name="GivenName">The source given name.</param>
/// <param name="Surname">The source surname.</param>
/// <param name="CompanyName">The source company name.</param>
/// <param name="JobTitle">The source job title.</param>
/// <param name="PersonalNotes">The source personal notes field.</param>
/// <param name="MobilePhone">The source mobile phone number.</param>
/// <param name="BusinessPhonesJson">The raw business phone JSON payload.</param>
/// <param name="HomePhonesJson">The raw home phone JSON payload.</param>
/// <param name="EmailAddressesJson">The raw email-address JSON payload.</param>
/// <param name="CategoriesJson">The raw category JSON payload.</param>
/// <param name="ChangeKey">The source version identifier reported by Microsoft Graph.</param>
/// <param name="CreatedAtUtc">The source creation timestamp.</param>
/// <param name="LastModifiedAtUtc">The source last-modified timestamp.</param>
public sealed record MicrosoftContactRecord(string ContactId, string? DisplayName, string? GivenName, string? Surname, string? CompanyName, string? JobTitle, string? PersonalNotes, string? MobilePhone, string? BusinessPhonesJson, string? HomePhonesJson, string? EmailAddressesJson, string? CategoriesJson, string? ChangeKey = null, DateTime? CreatedAtUtc = null, DateTime? LastModifiedAtUtc = null)
{
}
