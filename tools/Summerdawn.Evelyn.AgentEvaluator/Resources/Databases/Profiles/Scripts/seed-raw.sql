INSERT INTO LinkedInConnection (ProfileUrl, FirstName, LastName, FullName, Company, Position, ConnectedOn, EmailAddress, RunReference, RawJson)
VALUES
    ('https://www.linkedin.com/in/p28-nora-fixture','Nora','Vale','Nora Vale','Juniper Studio','Research Analyst','2025-11-03',NULL,'pipeline-p28-followup-unavailable','{}'),
    ('https://www.linkedin.com/in/p28-caleb-fixture','Caleb','North','Caleb North','Cedar Grove Labs','Product Analyst','2025-11-03',NULL,'pipeline-p28-followup-mismatched','{}');

INSERT INTO MicrosoftContact (ContactId, DisplayName, GivenName, Surname, CompanyName, JobTitle, PersonalNotes, MobilePhone, BusinessPhonesJson, HomePhonesJson, EmailAddressesJson, CategoriesJson, ChangeKey, CreatedAtUtc, LastModifiedAtUtc, RunReference, RawJson)
VALUES
    ('ms-pipeline-p28-followup-unavailable','Nora Vale','Nora','Vale','Juniper Studio','Research Analyst',NULL,NULL,'[]','[]','[]','["Synthetic"]','fixture-v1','2026-01-01T00:00:00.0000000Z','2026-06-01T00:00:00.0000000Z','pipeline-p28-followup-unavailable','{}'),
    ('ms-pipeline-p28-followup-mismatched','Caleb North','Caleb','North','Cedar Grove Labs','Product Analyst',NULL,NULL,'[]','[]','[]','["Synthetic"]','fixture-v1','2026-01-01T00:00:00.0000000Z','2026-06-01T00:00:00.0000000Z','pipeline-p28-followup-mismatched','{}');
