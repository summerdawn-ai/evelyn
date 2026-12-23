INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
VALUES
    ('c2153d11-fe6e-514b-90fd-df2fbe54e7fe','Import','MicrosoftContact','Completed','{"userId":"synthetic","maxSourceTimestampUtc":"2026-12-23T12:00:00.0000000Z","select":"id","lastCompletedPageNumber":1,"importedItemCount":7,"pageSize":200}','2026-12-23T12:00:00.0000000Z','2026-12-23T12:00:00.0000000Z');

INSERT INTO MicrosoftContact (ContactId, DisplayName, GivenName, Surname, CompanyName, PersonalNotes, BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ChangeKey, CreatedAtUtc, LastModifiedAtUtc, RunReference, RawJson)
VALUES
    ('ms-new-mail','Mira Vale','Mira','Vale','Lime Press',NULL,'[]','[]','["new-mail@people.example"]','[]','fixture-v1','2021-02-01T12:00:00.0000000Z','2021-02-01T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}'),
    ('ms-stale','Iris Reed','Iris','Reed','Lime Press',NULL,'[]','[]','["stale@people.example"]','[]','fixture-v1','2021-02-01T12:00:00.0000000Z','2021-02-01T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}'),
    ('ms-reverse','Alex Rill','Alex','Rill','Cedar Lab','September 2026: Alex confirmed leaving North Mill and joining Cedar Lab.','[]','[]','["reverse@people.example"]','[]','fixture-v1','2021-02-01T12:00:00.0000000Z','2026-09-22T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}'),
    ('ms-parallel','Noa Hart','Noa','Hart','Lime Press',NULL,'[]','[]','["parallel@people.example"]','[]','fixture-v1','2021-02-01T12:00:00.0000000Z','2021-02-01T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}'),
    ('ms-sparse','Kit Marsh','Kit','Marsh',NULL,NULL,'[]','[]','["sparse@people.example"]','[]','fixture-v1','2021-02-01T12:00:00.0000000Z','2021-02-01T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}'),
    ('ms-topics','Eli Dell','Eli','Dell',NULL,'Eli explicitly mentioned a lasting interest in astronomy.','[]','[]','["topics@people.example"]','["Workshop"]','fixture-v1','2021-02-01T12:00:00.0000000Z','2026-09-22T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}'),
    ('ms-correction','Bea Rain','Bea','Rain',NULL,'June 2026 correction: Bea grew up in Oslo, not Bergen. Bergen was a data entry error.','[]','[]','["correction@people.example"]','[]','fixture-v1','2021-02-01T12:00:00.0000000Z','2026-09-22T12:00:00.0000000Z','RunId=c2153d11-fe6e-514b-90fd-df2fbe54e7fe','{}');
