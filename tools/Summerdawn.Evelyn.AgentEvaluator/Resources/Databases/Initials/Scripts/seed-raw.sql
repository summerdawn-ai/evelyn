INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
VALUES
    ('f0000000-0000-4000-8000-000000000001','Import','MicrosoftContact','Completed','{"userId":"synthetic","maxSourceTimestampUtc":"2026-10-01T00:00:00Z","select":"id","lastCompletedPageNumber":1,"importedItemCount":1,"pageSize":200}','2026-10-14T00:00:00.0000000Z','2026-10-14T00:00:01.0000000Z');

INSERT INTO MicrosoftContact (ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes, MobilePhone, BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ChangeKey, CreatedAtUtc, LastModifiedAtUtc, RunReference, RawJson)
VALUES
    ('ms-initial-ambiguity-001','Morgan, C.','C.','Morgan','Juniper Works','Research Lead',NULL,NULL,'[]','[]','[]','["Synthetic"]','fixture-v1','2026-01-01T00:00:00.0000000Z','2026-10-01T00:00:00.0000000Z','RunId=f0000000-0000-4000-8000-000000000001','{}');
