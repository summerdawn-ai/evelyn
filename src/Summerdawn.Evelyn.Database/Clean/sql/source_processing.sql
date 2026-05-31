CREATE TABLE IF NOT EXISTS source_processing (
    source_system            TEXT NOT NULL,
    source_entity_type       TEXT NOT NULL,
    source_entity_id         TEXT NOT NULL,
    source_title             TEXT,
    status                   TEXT NOT NULL,
    processed_at_utc         TEXT NOT NULL,
    matched_contact_ids_json TEXT,
    reason                   TEXT,
    PRIMARY KEY (source_system, source_entity_type, source_entity_id)
);

CREATE INDEX IF NOT EXISTS idx_source_processing_status
    ON source_processing(status, source_entity_type);
