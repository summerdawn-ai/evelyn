CREATE TABLE IF NOT EXISTS interaction_attributes (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    interaction_id  TEXT NOT NULL REFERENCES interactions(interaction_id) ON DELETE CASCADE,
    attribute_type  TEXT NOT NULL,
    attribute_value TEXT NOT NULL,
    confidence      REAL,
    source_method   TEXT,
    analysis_notes  TEXT
);

CREATE INDEX IF NOT EXISTS idx_interaction_attributes_interaction
    ON interaction_attributes(interaction_id);

CREATE INDEX IF NOT EXISTS idx_interaction_attributes_type_value
    ON interaction_attributes(attribute_type, attribute_value);
