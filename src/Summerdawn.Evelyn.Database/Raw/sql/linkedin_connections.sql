CREATE TABLE IF NOT EXISTS linkedin_connections (
    profile_url       TEXT NOT NULL PRIMARY KEY,
    first_name        TEXT,
    last_name         TEXT,
    full_name         TEXT,
    company           TEXT,
    position          TEXT,
    connected_on      TEXT,
    email_address     TEXT,
    source_run_folder TEXT NOT NULL,
    raw_json          TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_linkedin_connections_connected_on ON linkedin_connections (connected_on);
CREATE INDEX IF NOT EXISTS idx_linkedin_connections_last_name ON linkedin_connections (last_name, first_name);
CREATE INDEX IF NOT EXISTS idx_linkedin_connections_email_address ON linkedin_connections (email_address);
CREATE INDEX IF NOT EXISTS idx_linkedin_connections_company ON linkedin_connections (company);
