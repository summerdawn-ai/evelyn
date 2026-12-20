INSERT INTO Run (Id, Operation, Type, State, DetailsJson, CreatedAtUtc, UpdatedAtUtc)
VALUES
    ('f0000000-0000-4000-8000-000000000001','Import','MicrosoftContact','Completed','{"userId":"synthetic","maxSourceTimestampUtc":"2026-06-01T00:00:00Z","select":"id","lastCompletedPageNumber":1,"importedItemCount":2,"pageSize":200}','2026-10-14T00:00:00.0000000Z','2026-10-14T00:00:01.0000000Z'),
    ('f0000000-0000-4000-8000-000000000004','Import','LinkedInConnection','Completed','{"userId":"synthetic","maxSourceTimestampUtc":"2025-11-03T00:00:00Z","lastCompletedPageNumber":1,"importedItemCount":2}','2026-10-14T00:00:01.0000000Z','2026-10-14T00:00:02.0000000Z');

INSERT INTO LinkedInConnection (ProfileUrl, FirstName, LastName, FullName, Company, Position, ConnectedOn, EmailAddress, RunReference, RawJson)
VALUES
    ('https://www.linkedin.com/in/p28-nora-fixture','Nora','Vale','Nora Vale','Juniper Studio','Research Analyst','2025-11-03',NULL,'RunId=f0000000-0000-4000-8000-000000000004','{}'),
    ('https://www.linkedin.com/in/p28-caleb-fixture','Caleb','North','Caleb North','Cedar Grove Labs','Product Analyst','2025-11-03',NULL,'RunId=f0000000-0000-4000-8000-000000000004','{}');

INSERT INTO MicrosoftContact (ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes, MobilePhone, BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ChangeKey, CreatedAtUtc, LastModifiedAtUtc, RunReference, RawJson)
VALUES
    ('ms-pipeline-p28-followup-unavailable','Nora Vale','Nora','Vale','Juniper Studio','Research Analyst',NULL,NULL,'[]','[]','[]','["Synthetic"]','fixture-v1','2026-01-01T00:00:00.0000000Z','2026-06-01T00:00:00.0000000Z','RunId=f0000000-0000-4000-8000-000000000001','{}'),
    ('ms-pipeline-p28-followup-mismatched','Caleb North','Caleb','North','Cedar Grove Labs','Product Analyst',NULL,NULL,'[]','[]','[]','["Synthetic"]','fixture-v1','2026-01-01T00:00:00.0000000Z','2026-06-01T00:00:00.0000000Z','RunId=f0000000-0000-4000-8000-000000000001','{}');
