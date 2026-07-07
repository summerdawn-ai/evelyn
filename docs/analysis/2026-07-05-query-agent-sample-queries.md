---
type: historical-analysis
created: 2026-07-05
status: archival
source: agent-generated
---

This archival query set captures the sample prompts used for the 2026-07-05 Evelyn query-agent prompt-iteration evaluation.

# Query Agent Sample Queries

| Query | Category | Why it was included |
| --- | --- | --- |
| Who do I know who's into AI? | topic-interest | Core use case from `USECASES.md`; validates `Topic` attribute semantics and fallback behavior. |
| Who is interested in music? | topic-interest | Validates music-topic lookup beyond the AI example and catches incorrect invented attribute types. |
| I'm gonna be in London next week, who could I have lunch with? | location-ranking | Core use case from `USECASES.md`; validates location evidence, relationship strength, and ranking. |
| Who should I reach out to? | default-heuristic | Validates whether the agent can answer a vague but useful query with a sensible default heuristic. |
| Who have I contacted recently? | recent-history | Validates distinct-contact recency ranking instead of repeated raw interaction rows. |
| What is my history with Charles? | ambiguous-name-history | Validates ambiguity handling and prevention of accidental cross-contact history merging. |
| When did I meet Charles? | ambiguous-name-first-meeting | Validates ambiguous contact resolution plus earliest-interaction reasoning. |
| Where do I know Joel from? | ambiguous-name-origin | Core use case from `USECASES.md`; validates generic-name handling when multiple contacts match. |
| Who are my most important recruiters? | relationship-ranking | Validates recruiter signals across relationship, occupation, and imported labels. |
| I need a DJ for our wedding, who should I ask for contacts? | fuzzy-recommendation | Core use case from `USECASES.md`; validates fuzzy multi-signal recommendation behavior. |
