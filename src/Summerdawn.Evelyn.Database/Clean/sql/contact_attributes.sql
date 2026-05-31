CREATE TABLE IF NOT EXISTS contact_attributes (
    id                    INTEGER PRIMARY KEY AUTOINCREMENT,
    contact_id            TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
    attribute_type        TEXT NOT NULL,
    attribute_value       TEXT NOT NULL,
    attribute_status      TEXT NOT NULL,
    confidence            REAL,
    source_summary        TEXT,
    source_interaction_id TEXT,
    valid_from_utc        TEXT,
    valid_to_utc          TEXT,
    analysis_notes        TEXT
);

CREATE INDEX IF NOT EXISTS idx_contact_attributes_lookup
    ON contact_attributes(attribute_type, attribute_value);
