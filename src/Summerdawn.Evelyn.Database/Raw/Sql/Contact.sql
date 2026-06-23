CREATE TABLE IF NOT EXISTS Contact (
    ContactId          TEXT NOT NULL PRIMARY KEY,
    DisplayName        TEXT,
    GivenName          TEXT,
    Surname            TEXT,
    CompanyName        TEXT,
    JobTitle           TEXT,
    PersonalNotes      TEXT,
    MobilePhone        TEXT,
    BusinessPhonesJson TEXT,
    HomePhonesJson     TEXT,
    EmailAddressesJson TEXT,
    CategoriesJson     TEXT,
    ParentFolderId     TEXT,
    ChangeKey          TEXT,
    CreatedAtUtc       TEXT,
    LastModifiedAtUtc  TEXT,
    SourceRunFolder    TEXT NOT NULL,
    RawJson            TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_Contact_DisplayName ON Contact (DisplayName);
CREATE INDEX IF NOT EXISTS IX_Contact_Surname_GivenName ON Contact (Surname, GivenName);
CREATE INDEX IF NOT EXISTS IX_Contact_CompanyName ON Contact (CompanyName);
