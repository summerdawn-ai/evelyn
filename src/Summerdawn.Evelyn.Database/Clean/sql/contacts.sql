CREATE TABLE IF NOT EXISTS contacts (
    contact_id      TEXT NOT NULL PRIMARY KEY,
    display_name    TEXT NOT NULL,
    given_name      TEXT,
    family_name     TEXT,
    primary_company TEXT,
    primary_title   TEXT,
    category        TEXT,
    strength_score  REAL,
    strength_label  TEXT,
    location_text   TEXT,
    summary         TEXT,
    analysis_notes  TEXT,
    created_at_utc  TEXT NOT NULL,
    updated_at_utc  TEXT NOT NULL,
    notes           TEXT
);

CREATE INDEX IF NOT EXISTS idx_contacts_category
    ON contacts(category);

CREATE INDEX IF NOT EXISTS idx_contacts_strength_score
    ON contacts(strength_score DESC);
