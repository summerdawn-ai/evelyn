---
type: historical-analysis
created: 2026-07-05
status: archival
source: agent-generated
---

This archival report documents a 2026-07-05 prompt-improvement pass for the Evelyn query agent using `USECASES.md`, the live `derived.db`, and verbose dev-harness runs.

# Query Agent Prompt Iteration Report

## Scope

Target: Evelyn query agent in `C:\Users\Maverick\Source\summerdawn-ai\evelyn`

Inputs reviewed:

- `docs/USECASES.md` (query section)
- live `derived.db`
- current query prompt
- dev harness verbose output

Artifacts created:

- `docs/analysis/2026-07-05-query-agent-prompt-iteration-report.md`
- `docs/analysis/2026-07-05-query-agent-sample-queries.md`

Raw verbose harness logs were captured during the evaluation session.

## Query Set

See [`2026-07-05-query-agent-sample-queries.md`](2026-07-05-query-agent-sample-queries.md).

## Live DB Findings That Matter For Querying

- `ContactAttribute.Type` is a fixed enum-like set: `Topic`, `Location`, `Person`, `Organization`, `Occupation`, `Date`, `ImportedLabel`.
- The current data is rich in `Topic` rows and that is where "interested in X" mostly lives.
- Common useful relations:
  - `Topic`: `interested-in`, `specializes-in`, `experienced-in`
  - `Location`: `based-in`, `met-at`
  - `Organization`: `works-at`, `worked-at`
  - `Occupation`: `works-as`
  - `Date`: `met-on`, `connected-on`
- `State` is not location data and should not be used as city/country.
- `InteractionForQuery` and `ParticipationForQuery` are the right surfaces for user-visible history.
- `DisplayName` is the most reliable name field; one-token names need broader matching.
- A lot of useful answers require more than one SQL query.

## What I Changed In The Prompt

I replaced the old full-DDL-style prompt with a shorter operational prompt that:

- tells the agent the real attribute type vocabulary
- explains common attribute relations
- explicitly forbids invented types like `Interest`
- tells the agent to verify assumptions when a first query returns nothing
- tells the agent to use multiple small queries rather than one fragile one
- adds person-resolution rules for ambiguous names
- adds explicit heuristics for:
  - recently contacted
  - who to reach out to
  - recruiter ranking
  - location questions
  - fuzzy music / DJ / wedding queries
- calls out data caveats such as partial `Date` attributes and nullable relationship fields

## Before vs After

| Query | Before | After | Outcome |
| --- | --- | --- | --- |
| Who do I know who's into AI? | Queried `ContactAttribute.Type = 'interest'`; returned none | Queried `Type = 'Topic'` with AI-related relations; returned real AI contacts | Fixed |
| Who is interested in music? | Queried `Type = 'Interest'`; returned none | Queried `Type = 'Topic'` and found music-related contacts | Fixed |
| Who could I have lunch with in London? | Queried `Contact.State = 'London'`; returned none | Queried `Location/based-in` and found Fredrik Gustafsson | Fixed |
| Who should I reach out to? | Asked for clarification instead of answering | Uses a default heuristic based on relationship strength + recency | Improved |
| Who have I contacted recently? | Returned repeated rows for the same person | Groups by contact and returns distinct recent contacts | Fixed |
| What is my history with Charles? | Grabbed one `Charles` and ignored ambiguity | Finds both `Charles` and `Charles Winmar`, then explains which one has real history | Improved |
| When did I meet Charles? | Used exact-match style lookup and ignored ambiguity | Handles broader Charles matching; still tends to anchor on the more meaningful Charles | Improved |
| Where do I know Joel from? | Mixed quality depending on run; not explicitly ambiguity-first | Recognizes multiple Joels and summarizes how each is known | Improved |
| Who are my most important recruiters? | Relied mainly on `Relationship = 'Recruiter'`; weak ordering | Uses recruiter attributes too and explicit strength ordering | Improved |
| DJ / wedding contacts | Mostly title/summary-only | Uses multiple signals across summary/title/topic/occupation and returns better candidates | Improved |

## Representative Before Problems

### AI Interest Query

Before:

```sql
SELECT c.DisplayName, c.PrimaryCompany, c.PrimaryTitle, ca.Value as Interest, ca.LastUpdatedUtc
FROM Contact c
JOIN ContactAttribute ca ON c.Id = ca.ContactId
WHERE ca.Type = 'interest' ...
```

After:

```sql
SELECT c.Id, c.DisplayName, c.PrimaryCompany, c.PrimaryTitle
FROM Contact c
JOIN ContactAttribute ca ON ca.ContactId = c.Id
WHERE ca.Type = 'Topic'
  AND ca.Relation IN ('interested-in', 'specializes-in')
  AND lower(ca.Value) LIKE '%ai%'
```

### London Query

Before:

```sql
SELECT ... FROM Contact
WHERE State = 'London'
```

After:

```sql
SELECT ... FROM Contact
WHERE Id IN (
  SELECT ContactId
  FROM ContactAttribute
  WHERE Type = 'Location'
    AND Value LIKE '%London%'
    AND Relation = 'based-in'
)
```

### Recent Contacts Query

Before:

- returned raw interaction rows, so the same person appeared multiple times

After:

```sql
SELECT c.Id, c.DisplayName,
       MAX(COALESCE(i.StartedAtUtc, i.EndedAtUtc, i.CreatedUtc, i.LastUpdatedUtc)) AS MostRecentInteraction
FROM Contact c
JOIN ParticipationForQuery p ON c.Id = p.ContactId
JOIN InteractionForQuery i ON i.Id = p.InteractionId
GROUP BY c.Id, c.DisplayName
ORDER BY MostRecentInteraction DESC
```

## Current Quality After Improvement

What is clearly better now:

- attribute semantics are much better
- zero-result false negatives are much less common
- recency queries are much more sensible
- ambiguous-name handling is better, especially for `Joel` and `Charles`
- recruiter ranking is materially better
- fuzzy recommendation queries are more plausible

What is still imperfect:

- the model still sometimes ends answers with follow-up offers like "let me know..."
- `Who should I reach out to?` still surfaces some odd contacts because the DB lacks a dedicated "reach out priority" feature and some contact labels are low-quality
- `When did I meet Charles?` still prefers the more meaningful Charles rather than always presenting both candidates side-by-side
- some outputs are still more verbose than ideal

## Architecture / Data Improvements I Recommend

### 1. Add a Dedicated Contact-Resolution Tool or Server-Side Helper

Why:

- Prompt-only ambiguity handling is better now, but still brittle.
- A helper that returns the top candidate contacts for a name token would make person queries much more reliable.

Best fit:

- a query-agent tool such as `resolve_contacts(name)` returning top candidates with recency/strength/context

### 2. Add a Query-Focused Contact Quality / Ranking View

Why:

- `Who should I reach out to?` is fundamentally heuristic.
- The DB currently has no single quality-controlled feature for "good contact to re-engage".

Best fit:

- a derived view or materialized score combining:
  - relationship strength
  - recency
  - interaction frequency
  - relationship type
  - contact quality / user-facing name sanity

### 3. Improve Location Enrichment

Why:

- London worked only because there was one explicit `Location/based-in` row.
- Many location-like facts are only `met-at`, which is weak evidence for where someone is now.

Best fit:

- stronger contact-level location rollups such as `current-city`, `current-region`, `current-country`

### 4. Add Better First-Meeting / Relationship-Origin Rollups

Why:

- Queries like "Where do I know Joel from?" and "When did I meet Charles?" are much easier when there is a first-class best-known origin.

Best fit:

- a deterministic or rollup-owned contact field for:
  - first meaningful interaction
  - best-known meeting context
  - confidence

### 5. Add a Normalized Recruiter / Role Facet

Why:

- Recruiter inference currently spans `Relationship`, `Occupation`, and `ImportedLabel`.
- That is workable, but a dedicated normalized role facet would simplify many useful queries.

### 6. Consider Public-Profile Enrichment or Web Search Only for Aspirational Fuzzy Queries

Why:

- Core internal-history queries do **not** require web search.
- But fuzzy vision-level queries like wedding DJ recommendations, community introductions, or "who might know someone in X scene" would improve with richer external signals.

Recommendation:

- not necessary for the current core query agent
- likely valuable later for the more aspirational `USECASES.md` items

### 7. Add Repeatable Prompt-Eval Regression Coverage

Why:

- This work was productive precisely because the harness exposed raw SQL.
- A small checked-in evaluation set should remain runnable after prompt changes.

Best fit:

- keep an archival query set in `docs/analysis`
- optionally add a lightweight prompt-eval command or snapshot-based regression harness later

## Validation

Baseline and post-change test status:

- `dotnet test Evelyn.slnx --no-restore`
- Passed before changes: 156/156
- Passed after changes: 156/156

## Files Changed During The Iteration

- `src/Summerdawn.Evelyn/Agents/Prompts/query-system-prompt.md`
- `docs/analysis/2026-07-05-query-agent-prompt-iteration-report.md`
- `docs/analysis/2026-07-05-query-agent-sample-queries.md`

## Bottom Line

The prompt changes materially improved the query agent.

The biggest gains came from:

1. teaching the real attribute model
2. forcing multi-query verification
3. handling ambiguous names more deliberately
4. giving explicit heuristics for recency, recruiter ranking, and fuzzy recommendation queries

The next meaningful step is no longer prompt-only work; it is adding stronger query-time primitives for contact resolution, location, first-meeting attribution, and reach-out ranking.
