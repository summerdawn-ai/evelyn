CREATE TABLE IF NOT EXISTS Run (
    Id                    TEXT NOT NULL PRIMARY KEY,
    Type                  TEXT NOT NULL,
    State                 TEXT NOT NULL,
    DetailsJson           TEXT NOT NULL,
    LastErrorResponseJson TEXT,
    CreatedAtUtc          TEXT NOT NULL,
    UpdatedAtUtc          TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_Run_Type_State_UpdatedAtUtc ON Run (Type, State, UpdatedAtUtc);
