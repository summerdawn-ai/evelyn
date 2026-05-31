CREATE TABLE IF NOT EXISTS interaction_contacts (
    interaction_id TEXT NOT NULL REFERENCES interactions(interaction_id) ON DELETE CASCADE,
    contact_id     TEXT NOT NULL REFERENCES contacts(contact_id) ON DELETE CASCADE,
    role           TEXT,
    confidence     REAL,
    evidence       TEXT,
    PRIMARY KEY (interaction_id, contact_id)
);

CREATE INDEX IF NOT EXISTS idx_interaction_contacts_contact_id
    ON interaction_contacts(contact_id);
