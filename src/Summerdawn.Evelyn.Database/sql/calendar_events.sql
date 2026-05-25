CREATE TABLE IF NOT EXISTS calendar_events (
    event_id              TEXT NOT NULL PRIMARY KEY,
    ical_uid              TEXT,
    series_master_id      TEXT,
    type                  TEXT,
    subject               TEXT,
    body_preview          TEXT,
    body_content_type     TEXT,
    body_content          TEXT,
    organizer_name        TEXT,
    organizer_address     TEXT,
    start_at_utc          TEXT,
    end_at_utc            TEXT,
    start_timezone        TEXT,
    end_timezone          TEXT,
    is_all_day            INTEGER NOT NULL DEFAULT 0,
    is_cancelled          INTEGER NOT NULL DEFAULT 0,
    show_as               TEXT,
    location_display_name TEXT,
    web_link              TEXT,
    categories_json       TEXT,
    change_key            TEXT,
    created_at_utc        TEXT,
    last_modified_at_utc  TEXT,
    source_run_folder     TEXT NOT NULL,
    raw_json              TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_calendar_events_start_at_utc ON calendar_events (start_at_utc);
CREATE INDEX IF NOT EXISTS idx_calendar_events_end_at_utc ON calendar_events (end_at_utc);
CREATE INDEX IF NOT EXISTS idx_calendar_events_ical_uid ON calendar_events (ical_uid);
CREATE INDEX IF NOT EXISTS idx_calendar_events_organizer_address ON calendar_events (organizer_address);
CREATE INDEX IF NOT EXISTS idx_calendar_events_series_master_id ON calendar_events (series_master_id);
