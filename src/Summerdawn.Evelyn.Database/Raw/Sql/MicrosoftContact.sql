CREATE TABLE IF NOT EXISTS MicrosoftContact (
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
    ChangeKey          TEXT,
    CreatedAtUtc       TEXT,
    LastModifiedAtUtc  TEXT,
    RunReference       TEXT NOT NULL,
    RawJson            TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_MicrosoftContact_RunReference ON MicrosoftContact (RunReference);
CREATE INDEX IF NOT EXISTS IX_MicrosoftContact_DisplayName ON MicrosoftContact (DisplayName);
CREATE INDEX IF NOT EXISTS IX_MicrosoftContact_Surname_GivenName ON MicrosoftContact (Surname, GivenName);
CREATE INDEX IF NOT EXISTS IX_MicrosoftContact_CompanyName ON MicrosoftContact (CompanyName);