CREATE TABLE IF NOT EXISTS Contact (
    Id              TEXT NOT NULL PRIMARY KEY,
    ProcessingState TEXT NOT NULL,
    DisplayName     TEXT NOT NULL,
    GivenName       TEXT,
    FamilyName      TEXT,
    PrimaryCompany  TEXT,
    PrimaryTitle    TEXT,
    StrengthScore   REAL,
    StrengthLabel   TEXT,
    Summary         TEXT,
    SourceMethod    TEXT NOT NULL,
    SourceKind      TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence  TEXT,
    CreatedUtc      TEXT NOT NULL,
    LastUpdatedUtc  TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_Contact_ProcessingState
    ON Contact(ProcessingState);

CREATE INDEX IF NOT EXISTS IX_Contact_SourceKind
    ON Contact(SourceKind);

CREATE INDEX IF NOT EXISTS IX_Contact_DisplayName
    ON Contact(DisplayName);
