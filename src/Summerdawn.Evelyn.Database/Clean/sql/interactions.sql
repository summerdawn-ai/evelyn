CREATE TABLE IF NOT EXISTS interactions (
    interaction_id     TEXT NOT NULL PRIMARY KEY,
    interaction_type   TEXT NOT NULL,
    description        TEXT,
    summary            TEXT,
    started_at_utc     TEXT,
    ended_at_utc       TEXT,
    location_text      TEXT,
    source_system      TEXT NOT NULL,
    source_entity_type TEXT NOT NULL,
    source_entity_id   TEXT NOT NULL,
    confidence         REAL,
    analysis_notes     TEXT,
    created_at_utc     TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_interactions_started_at
    ON interactions(started_at_utc DESC);
