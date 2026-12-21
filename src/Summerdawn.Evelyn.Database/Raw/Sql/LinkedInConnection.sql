CREATE TABLE IF NOT EXISTS LinkedInConnection (
    ProfileUrl      TEXT NOT NULL PRIMARY KEY,
    FirstName       TEXT,
    LastName        TEXT,
    FullName        TEXT,
    Company         TEXT,
    Position        TEXT,
    ConnectedOn     TEXT,
    EmailAddress    TEXT,
    RunReference    TEXT NOT NULL,
    RawJson         TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_LinkedInConnection_RunReference ON LinkedInConnection (RunReference);
CREATE INDEX IF NOT EXISTS IX_LinkedInConnection_ConnectedOn ON LinkedInConnection (ConnectedOn);
CREATE INDEX IF NOT EXISTS IX_LinkedInConnection_LastName_FirstName ON LinkedInConnection (LastName, FirstName);
CREATE INDEX IF NOT EXISTS IX_LinkedInConnection_EmailAddress ON LinkedInConnection (EmailAddress);
CREATE INDEX IF NOT EXISTS IX_LinkedInConnection_Company ON LinkedInConnection (Company);
