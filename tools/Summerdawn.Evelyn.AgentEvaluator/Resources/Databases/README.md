# Synthetic Databases

Each folder contains fictional data in `app.db`, `raw.db` and `derived.db`. Copy a set for local development. The evaluator copies the files into a temporary directory and discards its copies after use.

To rebuild a set, create empty databases with Evelyn's embedded App, Raw and Derived schemas. For each database, execute the matching `Scripts/seed-*.sql` inside a transaction with deferred foreign keys.

| Database | Contents | Scenarios |
| --- | --- | --- |
| [Focused](Focused/) | 12 contacts and 15 interactions with ambiguous names and misleading matches | [Seven assistant questions](../Scenarios/assistant-focused.json) |
| [Network](Network/) | 27 contacts, 40 interactions and three profile snapshots | [Contacts](../Scenarios/contact-questions.json), [interactions](../Scenarios/interaction-questions.json) and [federation](../Scenarios/federation.json) |
| [Pipeline](Pipeline/) | 31 contacts, 51 interactions and linked Microsoft and LinkedIn records | All nine refinement agents, including [contact enrichment](../Scenarios/contact-enrichment.json) and [privacy](../Scenarios/privacy-filter.json) |
| [ContactFacts](ContactFacts/) | Seven contacts with conflicting, missing or overlapping evidence and 17 interactions | [Contact enrichment](../Scenarios/contact-enrichment-facts.json) and [contact rollup](../Scenarios/contact-rollup-facts.json) |
| [Identities](Identities/) | Ambiguous names, introductions and notification senders | [Deduplication](../Scenarios/contact-deduplication-identities.json) |
| [Initials](Initials/) | A Microsoft contact whose given name is an initial | [Name uncertainty](../Scenarios/contact-enrichment-initials.json) |
| [Profiles](Profiles/) | A missing public profile and a profile belonging to someone else | [Profile evidence](../Scenarios/contact-enrichment-profiles.json) |

The Network tag sample lives in the optional [network-tags variant](../Variants/network-tags.json). The two assistant question sets omit those hints so the baseline can discover topics independently. The Pipeline late-reply cases use opening messages over 255 characters and neutral descriptions so the first preview alone cannot reveal the answer.

Use stable IDs to connect raw rows, derived rows and scenario inputs. Update the scripts and snapshots together using only synthetic data. The optional `profiles.json` maps local IDs to fictional public profile responses. A case lists allowed IDs under `input.profiles`. The agent looks up a URL, and the evaluator returns a matching local snapshot or an unavailable result. No request goes to LinkedIn.
