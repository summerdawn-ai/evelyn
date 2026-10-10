CREATE TABLE IF NOT EXISTS Credential (
    Id             TEXT NOT NULL PRIMARY KEY,
    Category       TEXT NOT NULL,
    Key            TEXT NOT NULL,
    Type           TEXT NOT NULL,
    StorageMethod  TEXT NOT NULL,
    Value          BLOB NOT NULL,
    CreatedUtc     TEXT NOT NULL,
    LastUpdatedUtc TEXT NOT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS UX_Credential_Category_Key
    ON Credential(Category, Key);
