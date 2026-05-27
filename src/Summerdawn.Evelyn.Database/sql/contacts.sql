CREATE TABLE IF NOT EXISTS contacts (
    contact_id            TEXT NOT NULL PRIMARY KEY,
    display_name          TEXT,
    given_name            TEXT,
    surname               TEXT,
    company_name          TEXT,
    job_title             TEXT,
    personal_notes        TEXT,
    mobile_phone          TEXT,
    business_phones_json  TEXT,
    home_phones_json      TEXT,
    email_addresses_json  TEXT,
    categories_json       TEXT,
    parent_folder_id      TEXT,
    created_at_utc        TEXT,
    last_modified_at_utc  TEXT,
    source_run_folder     TEXT NOT NULL,
    raw_json              TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_contacts_display_name ON contacts (display_name);
CREATE INDEX IF NOT EXISTS idx_contacts_surname_given_name ON contacts (surname, given_name);
CREATE INDEX IF NOT EXISTS idx_contacts_company_name ON contacts (company_name);
