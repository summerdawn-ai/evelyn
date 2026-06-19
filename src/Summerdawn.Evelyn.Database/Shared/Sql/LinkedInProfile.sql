CREATE TABLE IF NOT EXISTS LinkedInProfile (
    Id                 TEXT NOT NULL PRIMARY KEY,
    LinkedInProfileUrl TEXT NOT NULL,
    SourceKind         TEXT NOT NULL,
    ProfileJson        TEXT NOT NULL,
    RawResponseJson    TEXT NOT NULL,
    CreatedUtc         TEXT NOT NULL,
    LastUpdatedUtc     TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_LinkedInProfile_ProfileUrl
    ON LinkedInProfile(LinkedInProfileUrl);
