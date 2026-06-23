CREATE TABLE IF NOT EXISTS Contact (
    Id              TEXT NOT NULL PRIMARY KEY,
    DisplayName     TEXT NOT NULL,
    GivenName       TEXT,
    FamilyName      TEXT,
    PrimaryCompany  TEXT,
    PrimaryTitle    TEXT,
    Summary         TEXT,
    History         TEXT,
    Relationship    TEXT,
    RelationshipStrength TEXT,
    State           TEXT GENERATED ALWAYS AS (
        CASE
            WHEN NeedsEnrichment = 1 THEN 'Draft'
            WHEN LastRollupUtc IS NULL THEN 'Enriched'
            ELSE 'RolledUp'
        END
    ) STORED,
    NeedsEnrichment INTEGER NOT NULL DEFAULT 0,
    LastRollupUtc   TEXT,
    SourceMethod    TEXT NOT NULL,
    SourceKind      TEXT NOT NULL,
    SourceConfidence REAL,
    SourceEvidence  TEXT,
    SourceReference TEXT,
    SourceVersion   TEXT,
    CreatedUtc      TEXT NOT NULL,
    LastUpdatedUtc  TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_Contact_NeedsEnrichment
    ON Contact(NeedsEnrichment);

CREATE INDEX IF NOT EXISTS IX_Contact_LastRollupUtc
    ON Contact(LastRollupUtc);

CREATE INDEX IF NOT EXISTS IX_Contact_SourceKind
    ON Contact(SourceKind);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Contact_SourceKind_SourceReference
    ON Contact(SourceKind, SourceReference)
    WHERE SourceReference IS NOT NULL;

CREATE INDEX IF NOT EXISTS IX_Contact_DisplayName
    ON Contact(DisplayName);
