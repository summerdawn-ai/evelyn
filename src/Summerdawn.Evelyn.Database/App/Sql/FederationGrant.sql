CREATE TABLE IF NOT EXISTS FederationGrant (
    Id             TEXT NOT NULL PRIMARY KEY,
    Name           TEXT NOT NULL,
    ApiKey         TEXT NOT NULL,
    PolicyText     TEXT NOT NULL,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_FederationGrant_ApiKey
    ON FederationGrant(ApiKey);

CREATE UNIQUE INDEX IF NOT EXISTS UX_FederationGrant_Name
    ON FederationGrant(Name COLLATE NOCASE);
