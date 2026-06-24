CREATE TABLE IF NOT EXISTS CalendarEvent (
    EventId             TEXT NOT NULL PRIMARY KEY,
    IcalUid             TEXT,
    SeriesMasterId      TEXT,
    Type                TEXT,
    Subject             TEXT,
    BodyPreview         TEXT,
    BodyContentType     TEXT,
    BodyContent         TEXT,
    BodyText            TEXT,
    OrganizerName       TEXT,
    OrganizerAddress    TEXT,
    StartAtUtc          TEXT,
    EndAtUtc            TEXT,
    StartTimezone       TEXT,
    EndTimezone         TEXT,
    IsAllDay            INTEGER NOT NULL DEFAULT 0,
    IsCancelled         INTEGER NOT NULL DEFAULT 0,
    IsOrganizer         INTEGER NOT NULL DEFAULT 0,
    ShowAs              TEXT,
    LocationDisplayName TEXT,
    CategoriesJson      TEXT,
    ChangeKey           TEXT,
    CreatedAtUtc        TEXT,
    LastModifiedAtUtc   TEXT,
    AttendeesJson       TEXT NOT NULL DEFAULT '[]',
    SourceRunFolder     TEXT NOT NULL,
    RawJson             TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_CalendarEvent_StartAtUtc ON CalendarEvent (StartAtUtc);
CREATE INDEX IF NOT EXISTS IX_CalendarEvent_EndAtUtc ON CalendarEvent (EndAtUtc);
CREATE INDEX IF NOT EXISTS IX_CalendarEvent_IcalUid ON CalendarEvent (IcalUid);
CREATE INDEX IF NOT EXISTS IX_CalendarEvent_OrganizerAddress ON CalendarEvent (OrganizerAddress);
CREATE INDEX IF NOT EXISTS IX_CalendarEvent_SeriesMasterId ON CalendarEvent (SeriesMasterId);
