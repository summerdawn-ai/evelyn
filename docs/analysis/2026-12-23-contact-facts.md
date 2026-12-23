---
type: historical-analysis
created: 2026-12-23
status: archival
source: agent-generated
---

# Evidence for Contact Attributes and Notes

The first stage of [#250](https://github.com/summerdawn-ai/evelyn/issues/250) lets both agents read the evidence behind contact attributes without giving either permission to replace the other's rows. In two runs, rollup stopped treating an old job as current and enrichment kept two concurrent jobs. Both changes fixed errors seen in both baseline runs. **This improves individual decisions, not consistency across the whole contact.**

## Comparison

We used the [Agent Evaluator](../../tools/Summerdawn.Evelyn.AgentEvaluator/README.md) with GPT-5.6 Luna on Microsoft Foundry (`Default` resolved to `FoundryProject`), without tools. We built the baseline from `63131764` and the candidate from this change. Each version prepared its own production prompts against the same [seven fictional contacts](../../tools/Summerdawn.Evelyn.AgentEvaluator/Resources/Databases/ContactFacts/README.md). We verified all three database hashes and both instruction texts per version.

We ran [six enrichment cases](../../tools/Summerdawn.Evelyn.AgentEvaluator/Resources/Scenarios/contact-enrichment-facts.json) and [five rollup cases](../../tools/Summerdawn.Evelyn.AgentEvaluator/Resources/Scenarios/contact-rollup-facts.json) twice per version. We reviewed the 44 answers against the factual expectations below. The evaluator's `answered` status confirms parsing, not factual accuracy. These are development cases: during prompt iteration one variant copied a category and another dropped an independently supported interest. The comparison uses both runs of the final prompts, not the best answer per case.

| Case | Baseline | Stage 1 |
| --- | --- | --- |
| New job announced by email (rollup) | Recorded North Mill as current and Lime Press as former. | Same, with the March email as evidence for both. Neither version can retire the separate profile tag. |
| Old address book after the announcement (enrichment) | Selected North Mill in both runs, despite the old record. | Also selected North Mill and retired Lime Press. The March statement at 0.85 outweighed the 2021 record at 0.99. |
| Newer profile after an old email (both) | Enrichment kept Cedar Lab. Rollup still called North Mill current twice. | Enrichment kept Cedar Lab. Rollup changed North Mill to former twice, citing the September update. Both rollups also copied the Cedar Lab tag from the profile. |
| Concurrent jobs (enrichment) | Replaced the primary employer with the part-time one twice. | Kept Lime Press primary and described both roles twice. |
| Sparse sources (both) | Preserved the company, public excerpt and map interest. | Preserved those facts and their original evidence and scores. Rollup saw ten acknowledgments, not the earlier project. |
| Manual tag, imported category and independent statements (both) | Retained astronomy and identified ceramics; no hiking inference. | Same. Both rollups cited the email. Neither agent promoted the sponsor or imported category to an interest. |
| Mistake marked permanent (both) | Corrected Bergen to Oslo. | Same, citing the correction. Neither agent represented Bergen as a former childhood location. |

## Provenance and Cost

Each version returned 31 attributes and two profile excerpts across both runs. The baseline supplied no per-item evidence or confidence; its workers assigned 0.9 and a generic or absent explanation. All 33 candidate items included a factual basis and a score in range. Of these, 28 mentioned a year and 14 scored 1.0. The scores are self-assessments, not calibrated probabilities. The sample includes preserved evidence and repeated claims, not 33 independent discoveries.

Input rose from 45,566 to 52,820 tokens (+16%) and output from 5,772 to 7,247 (+26%). These are totals for the same 22 calls per version. The added context and response fields have a cost; this mix of small, conflict-heavy profiles is not a production estimate.

## What Was Saved

We separately replayed all 22 candidate answers through the production parsers and workers on fresh copies of the synthetic databases. We checked the saved attributes and profile excerpt against the responses, including evidence and confidence, and verified that other sources' attributes and notes were unchanged. Rollup preserved the primary company and profile summary; enrichment preserved the relationship history.

That isolation explains the remaining conflict. After the new email, rollup stored North Mill as current and Lime Press as former, but the profile still said “Works at Lime Press” and retained a current Lime Press tag. Conversely, a correct enrichment pass could not remove rollup's stale North Mill claim. In one of two stale-address-book reviews enrichment repeated the North Mill tag from rollup. Repeated evidence is not corroboration, and grouping identical tags cannot resolve two different current employers.

For the next comparison, use the same snapshots to test whether a single pass can reconcile both the tags and the summary, then run the opposite agent against that saved result. Check that concurrent roles and unrelated facts survive. The present runs tested independent snapshots, not alternating writes, first-meeting policy or user-interface rendering.

## Evaluator Records

The records contain the exact prompts, responses, token counts and database hashes. Both builds identify the same underlying commit because the candidate was tested before committing. The embedded instructions and messages distinguish them.

| Agent | Baseline | Stage 1 |
| --- | --- | --- |
| Enrichment | [Run 1](2026-12-23-contact-facts/Results/results-20261223T153127137Z-enrichment-base.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T153343749Z-enrichment-base.json) | [Run 1](2026-12-23-contact-facts/Results/results-20261223T153750365Z-enrichment-release.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T153810437Z-enrichment-release.json) |
| Rollup | [Run 1](2026-12-23-contact-facts/Results/results-20261223T153115396Z-rollup-base.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T153331711Z-rollup-base.json) | [Run 1](2026-12-23-contact-facts/Results/results-20261223T153713597Z-rollup-release.json), [Run 2](2026-12-23-contact-facts/Results/results-20261223T153729066Z-rollup-release.json) |
