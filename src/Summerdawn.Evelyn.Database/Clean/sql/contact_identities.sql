CREATE TABLE IF NOT EXISTS contact_identities (
    id             INTEGER PRIMARY KEY AUTOINCREMENT,
    contact_id     TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
    identity_type  TEXT NOT NULL,
    identity_value TEXT NOT NULL,
    source_system  TEXT,
    is_primary     INTEGER NOT NULL DEFAULT 0,
    confidence     REAL,
    analysis_notes TEXT,
    UNIQUE(identity_type, identity_value)
);

CREATE INDEX IF NOT EXISTS idx_contact_identities_lookup
    ON contact_identities(identity_type, identity_value);
