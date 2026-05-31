CREATE TABLE IF NOT EXISTS public_linkedin_profiles (
    linkedin_profile_url TEXT NOT NULL PRIMARY KEY,
    username             TEXT,
    linkedin_id          INTEGER,
    linkedin_urn         TEXT,
    fetch_status         INTEGER,
    fetched_at_utc       TEXT NOT NULL,
    summary              TEXT,
    headline             TEXT,
    location             TEXT,
    industry             TEXT,
    profile_picture_url  TEXT,
    follower_count       INTEGER,
    connections_count    INTEGER,
    raw_json             TEXT
);
