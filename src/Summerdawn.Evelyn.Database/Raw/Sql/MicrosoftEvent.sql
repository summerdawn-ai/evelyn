CREATE TABLE IF NOT EXISTS MicrosoftEvent (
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
    RunReference        TEXT NOT NULL,
    RawJson             TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEvent_RunReference ON MicrosoftEvent (RunReference);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEvent_StartAtUtc ON MicrosoftEvent (StartAtUtc);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEvent_EndAtUtc ON MicrosoftEvent (EndAtUtc);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEvent_IcalUid ON MicrosoftEvent (IcalUid);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEvent_OrganizerAddress ON MicrosoftEvent (OrganizerAddress);
CREATE INDEX IF NOT EXISTS IX_MicrosoftEvent_SeriesMasterId ON MicrosoftEvent (SeriesMasterId);