CREATE TABLE IF NOT EXISTS ShareGrant (
    Id             TEXT NOT NULL PRIMARY KEY,
    Name           TEXT NOT NULL,
    ApiKey         TEXT NOT NULL,
    PolicyText     TEXT NOT NULL,
    AllowedTables  TEXT NOT NULL,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ShareGrant_ApiKey
    ON ShareGrant(ApiKey);
