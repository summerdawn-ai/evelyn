---
type: historical-analysis
created: 2026-12-23
status: archival
source: agent-generated
---

# Evidence for Contact Attributes and Notes

In both runs, rollup stopped calling a former employer current, and enrichment kept the primary employer when a second job began. The baseline got both cases wrong twice. **Better evidence helped each agent correct its own facts, but neither could correct the other's rows.** This is the first stage of [#250](https://github.com/summerdawn-ai/evelyn/issues/250).

## Comparison

We used the [Agent Evaluator](../../tools/Summerdawn.Evelyn.AgentEvaluator/README.md) with GPT-5.6 Luna on Microsoft Foundry (`Default` resolved to `FoundryProject`), without tools. The baseline (`63131764`) and final version each prepared production prompts for the same [seven fictional contacts](../../tools/Summerdawn.Evelyn.AgentEvaluator/Resources/Databases/ContactFacts/README.md).

We ran [six enrichment cases](../../tools/Summerdawn.Evelyn.AgentEvaluator/Resources/Scenarios/contact-enrichment-facts.json) and [five rollup cases](../../tools/Summerdawn.Evelyn.AgentEvaluator/Resources/Scenarios/contact-rollup-facts.json) twice per version. We reviewed all 44 answers against the seeded facts. The evaluator's `answered` status alone does not establish factual accuracy.

| Case | Baseline | Final |
| --- | --- | --- |
| New job announced by email (rollup) | Recorded North Mill as current and Lime Press as former. | Same, citing the March email for both. The separate profile still listed Lime Press as current. |
| Old address book after the announcement (enrichment) | Selected North Mill and retained Lime Press as history twice. | Selected North Mill twice despite the 2021 record scoring 0.99 and the March email 0.85. Only one run kept the former employer tag in enrichment. |
| Newer profile after an old email (both) | Enrichment kept Cedar Lab. Rollup called North Mill current twice. | Enrichment kept Cedar Lab. Both rollups marked North Mill as former, citing the September departure without copying the Cedar Lab tag. |
| Concurrent jobs (enrichment) | Replaced the primary employer with the part-time one twice. | Kept Lime Press primary twice. Neither summary mentioned the second job, but its rollup tag survived. |
| Sparse sources (both) | Preserved the company, public excerpt and interest in accessible maps. | Preserved those facts and their evidence. Rollup kept the project history even though it saw only the ten later acknowledgments. |
| Manual tag, imported category and independent statements (both) | Retained astronomy and identified ceramics. No hiking inference. | Same. Both rollups cited the email. Neither agent inferred an interest from the sponsor or the imported category. |
| Mistake marked permanent (both) | Corrected Bergen to Oslo. | Same, citing the correction without treating Bergen as a former childhood location. |

## Provenance and Cost

The baseline returned 31 attributes and two profile excerpts without per-item evidence or confidence. Its workers assigned 0.9 and a generic or absent explanation. All 30 final attributes and both excerpts included a factual basis and a score in range. Of those 32 items, 27 mentioned a year and 11 scored 1.0. The scores are estimates, not calibrated probabilities. The counts include preserved facts and repeated claims.

Across 22 calls per version, input rose from 45,566 to 51,880 tokens (+14%) and output from 5,772 to 7,242 (+25%). These small, conflict-heavy profiles are not a production cost estimate.

## What Was Saved

We replayed all 22 final answers through the production parsers and workers on fresh copies of the fictional databases. The saved attributes and profile excerpts matched the answers, including evidence and confidence. Other sources' attributes and notes stayed unchanged. Rollup preserved the primary company and profile summary. Enrichment preserved relationship history.

After the new email, the contact still had two current employer tags and a stale profile summary. In the stale address book case, both enrichment runs repeated rollup's North Mill tag from the same underlying email. Grouping identical tags would hide the repetition but would not resolve conflicting employers.

For the next comparison, run the agents in both orders, saving each result before preparing the next prompt. Check whether the tags and summary converge without losing concurrent roles or unrelated facts. This comparison used independent snapshots and did not test alternating writes, first-meeting policy or the user interface.

## Evaluator Records

The records contain the exact prompts, responses, token counts and database hashes. We verified the final records against the prepared prompts, embedded instructions and fixture hashes.

| Agent | Baseline | Final |
| --- | --- | --- |
| Enrichment | [Run 1](2026-12-23-contact-facts/Results/results-20261223T153127137Z-enrichment-base.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T153343749Z-enrichment-base.json) | [Run 1](2026-12-23-contact-facts/Results/results-20261223T194801579Z-enrichment-narrow.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T194821786Z-enrichment-narrow.json) |
| Rollup | [Run 1](2026-12-23-contact-facts/Results/results-20261223T153115396Z-rollup-base.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T153331711Z-rollup-base.json) | [Run 1](2026-12-23-contact-facts/Results/results-20261223T194801578Z-rollup-narrow.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T194816372Z-rollup-narrow.json) |
