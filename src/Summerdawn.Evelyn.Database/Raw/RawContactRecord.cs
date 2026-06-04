namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawContactRecord(
    string ContactId,
    string? DisplayName,
    string? GivenName,
    string? Surname,
    string? CompanyName,
    string? JobTitle,
    string? PersonalNotes,
    string? MobilePhone,
    string? BusinessPhonesJson,
    string? HomePhonesJson,
    string? EmailAddressesJson,
    string? CategoriesJson,
    string? CreatedAtUtc,
    string? LastModifiedAtUtc);
