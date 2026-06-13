CREATE TABLE IF NOT EXISTS Contact (
    Id              TEXT NOT NULL PRIMARY KEY,
    DisplayName     TEXT NOT NULL,
    GivenName       TEXT,
    FamilyName      TEXT,
    PrimaryCompany  TEXT,
    PrimaryTitle    TEXT,
    StrengthScore   REAL,
    StrengthLabel   TEXT,
    Summary         TEXT,
    State           TEXT GENERATED ALWAYS AS (
        CASE
            WHEN NeedsDeduplication = 1 THEN 'Provisional'
            WHEN NeedsEnrichment = 1 THEN 'Draft'
            WHEN NeedsRollup = 1 THEN 'Enriched'
            ELSE 'RolledUp'
        END
    ) STORED,
    NeedsEnrichment INTEGER NOT NULL DEFAULT 0,
    NeedsDeduplication INTEGER NOT NULL DEFAULT 0,
    NeedsRollup     INTEGER NOT NULL DEFAULT 0,
    SourceMethod    TEXT NOT NULL,
    SourceKind      TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence  TEXT,
    CreatedUtc      TEXT NOT NULL,
    LastUpdatedUtc  TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_Contact_NeedsEnrichment
    ON Contact(NeedsEnrichment);

CREATE INDEX IF NOT EXISTS IX_Contact_NeedsDeduplication
    ON Contact(NeedsDeduplication);

CREATE INDEX IF NOT EXISTS IX_Contact_NeedsRollup
    ON Contact(NeedsRollup);

CREATE INDEX IF NOT EXISTS IX_Contact_SourceKind
    ON Contact(SourceKind);

CREATE INDEX IF NOT EXISTS IX_Contact_DisplayName
    ON Contact(DisplayName);
