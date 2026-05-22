CREATE TABLE IF NOT EXISTS calendar_attendees (
    id                INTEGER PRIMARY KEY AUTOINCREMENT,
    event_id          TEXT NOT NULL REFERENCES calendar_events (event_id) ON DELETE CASCADE,
    role              TEXT,
    display_name      TEXT,
    address           TEXT,
    response_status   TEXT,
    response_time_utc TEXT,
    ordinal           INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS idx_calendar_attendees_event_id ON calendar_attendees (event_id);
CREATE INDEX IF NOT EXISTS idx_calendar_attendees_address ON calendar_attendees (address);
