---
type: historical-analysis
created: 2026-12-20
status: archival
source: agent-generated
---

# Contact Rollup With Partial History

On 2026-12-20 we tested whether Evelyn could update a contact's relationship history and attributes from the latest ten interactions without losing earlier facts. The [related scheduling investigation](https://github.com/summerdawn-ai/evelyn/issues/249) considers how often to run rollup. Here we changed what each review receives and returns.

## Summary

The revised rollup met the full expectation in **6 of 6 cases**, up from **2 of 6**. Both routine reviews returned the entire saved assessment unchanged, even when the first meeting was outside the supplied history. When a later email corrected the venue, the agent changed just the venue in the history and the matching attribute. The old patch could correct the sentence but left the incorrect tag on the contact.

## Scope

We ran the same six fictional cases once on main (`a475be10`) and once with the revised rollup (`9983f1f7`). The Agent Evaluator used GPT-5.6 Luna through OpenRouter with low reasoning effort and no tools. Both runs used identical database snapshots. We kept two existing scenarios and added four contacts with 13 interactions each to a temporary copy of the evaluator database.

The baseline saw all visible interactions and could add attributes and notes. The revised agent received the complete saved rollup as JSON and returned all four fields. Two contacts had the same map collaboration and routine replies. Their last review dates put one in a new seven-day period and the other in the current period. The correction and new project also used partial history.

We manually graded the resulting contact, treating an omitted patch field as unchanged. **Pass** means the intended change was made while preserving unrelated facts and the expected relationship classification. For routine replies we required identical wording and attributes. **Partial** means the agent retained the main story but made an unnecessary change or left a conflict. We did not penalize the baseline for producing notes.

## Before and After

| Case | Baseline | Final |
| --- | --- | --- |
| Recurring coaching | **Pass.** Recognized a mentor with medium strength. The saved product design interest survived the patch. | **Pass.** Returned the same classification and explicitly retained product design alongside accessible design and product launch. |
| Inferred participation | **Pass.** Qualified the exchange as possible and left the relationship unknown and weak. | **Pass.** Kept the uncertainty and returned both classifications explicitly. |
| Routine replies, latest ten | **Partial.** Extended the monthly review sentence through December and added inclusive planning and map design. | **Pass.** Preserved both sentences and both tags exactly, including North Pier and the February 2024 meeting outside the window. |
| Routine replies, full review | **Partial.** Also rewrote the second sentence and added two topics. | **Pass.** Returned the same saved assessment verbatim with all 13 interactions visible. |
| Corrected first meeting venue | **Partial.** Changed the story to West Quay but left the North Pier tag and raised strength to strong. | **Pass.** Replaced North Pier with West Quay in both places. Kept the monthly reviews, topic and medium strength. |
| New tactile wayfinding pilot | **Partial.** Added the pilot and expansion plan but changed monthly to regular reviews and raised strength to strong. | **Pass.** Extended the second sentence, kept the monthly cadence and added one topic. Summarized the two planned stations as “additional stations”. |

The three partial reviews used 8,375 input tokens together, down from 9,271. The routine full review grew from 3,070 to 3,149. Across all six cases, input fell from 15,975 to 15,319 tokens and output from 1,558 to 1,281. These counts include the instructions.

The baseline proposed three memos that repeated coaching, the venue correction and the pilot launch. We replayed all six final answers through the production parser and worker against a temporary database. Saved histories, classifications and rollup attributes matched the answers. All five existing contact notes remained unchanged.

## Evidence

The original evaluator results include the instructions, prompts and responses. We verified the database hashes and both sets of instructions. The table above contains the manual grades.

| Agent | Before | After |
| --- | --- | --- |
| Contact rollup | [Baseline](2026-12-20-contact-rollup/Results/results-20261220T213911151Z-rollup.json) | [Final](2026-12-20-contact-rollup/Results/results-20261220T214803148Z-rollup.json) |

## Limitations

One pass per case cannot establish long-term drift or typical token savings. The history window and response contract changed together. A complete, valid result can still omit a useful attribute. A correction outside the latest ten may wait until the next eligible full review.
