CREATE TABLE IF NOT EXISTS ExternalPeer (
    Id             TEXT NOT NULL PRIMARY KEY,
    Name           TEXT NOT NULL,
    ApiKey         TEXT NOT NULL,
    EndpointUrl    TEXT NOT NULL,
    PolicyText     TEXT NULL,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_ExternalPeer_Name
    ON ExternalPeer(Name);
