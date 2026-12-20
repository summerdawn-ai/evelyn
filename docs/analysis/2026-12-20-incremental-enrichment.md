---
type: historical-analysis
created: 2026-12-20
status: archival
source: agent-generated
---

# Enrichment After Raw Data Cleanup

On 2026-12-20 we tested whether Evelyn could update [conversations](https://github.com/summerdawn-ai/evelyn/issues/230), [contacts](https://github.com/summerdawn-ai/evelyn/issues/237) and calendar events without losing earlier facts when only part of the original evidence remained.

## Summary

The revised prompts met the full expectation in **8 of 8 cases**, up from **1 of 8**. All four unchanged records came back exactly as saved. When a contact changed jobs, only the job description in the opening sentence changed. The old role and employer became historical attributes.

The agents received the saved fields they replace as JSON, separate from the available evidence. The instructions asked them to carry facts forward unless the evidence clearly contradicted them. This allowed us to keep full replacement and retire outdated attributes.

## Scope

We ran the same eight fictional cases once on main (`05f36c29`) and once with the revised prompts (`e87a815b`). The Agent Evaluator used GPT-5.6 Luna through OpenRouter with low reasoning effort and no tools. Both runs used identical database snapshots. We simulated cleanup by removing source records while keeping derived profiles, summaries and topics. The contact with neither raw record still had a LinkedIn URL and qualified for enrichment.

We manually compared each answer with the saved record and the intended change. **Pass** means an exact return for unchanged fields or a correct update retaining unrelated facts. **Partial** means some of the intended result survived alongside omissions or unnecessary edits. **Miss** means the main context was lost. We graded the meaning of new wording, allowing differences in capitalization and phrasing.

## Before and After

| Case | Baseline | Final |
| --- | --- | --- |
| Both contact records missing | **Partial.** Rewrote the biography, losing the annual editing work and watch restoration. Added four tags. | **Pass.** Returned both paragraphs, all 11 attributes, the profile excerpt and canonical details unchanged. |
| LinkedIn supplied only a name and connection date | **Partial.** Dropped the profile excerpt and rewrote the summary. | **Pass.** Returned the entire profile unchanged. |
| New job on LinkedIn | **Partial.** Updated the primary job but left both employers and roles current. | **Pass.** Changed “Research lead at Common Thread Studio” to “Design director at Juniper Transit”. Kept Zürich and the rest of the biography verbatim. Used `formerly-worked-at` and `formerly-worked-as` for the old job. |
| Microsoft note said a marriage ended in 2025 | **Partial.** Removed the marriage and the unrelated public-profile excerpt. | **Pass.** Replaced only the marriage attribute with `formerly-married-to` and marked it permanent. |
| Only “Thanks, got it.” remained in email | **Miss.** Replaced the workshop and prototype test with “Follow-up with Mira.” | **Pass.** Kept both sentences and both topics verbatim. |
| Only a pilot funding approval remained on LinkedIn | **Partial.** Reported the approval but lost the reusable packaging study and return metric. | **Pass.** Kept the first sentence and extended the second with the approval. Added `pilot funding` to the two saved topics. |
| Unchanged Open Data Forum invitation | **Partial.** Reworded the invitation, added a topic and suggested the organizer from metadata alone. | **Pass.** Preserved the invitation and topics exactly. Suggested nobody and inferred no attendance. |
| Civic Tech Supper replaced its agenda | **Pass.** Removed cycling and route planning and suggested Samira Bell once. | **Pass.** Also replaced the agenda with accessible public-interest technology and suggested Samira once. Two new tags overlap in meaning. |

We separately replayed the four final contact responses through the contact worker against temporary databases. The saved summaries, attributes, job fields and profile excerpts matched the intended updates.

## Evidence

Each run produced one result file per agent. The files include the actual instructions, prompts and answers. The manual grades are in the table above.

| Agent | Before | After |
| --- | --- | --- |
| Contact | [Baseline](2026-12-20-incremental-enrichment/contact-enrichment/Results/results-20261220T181250383Z-contact.json) | [Final](2026-12-20-incremental-enrichment/contact-enrichment/Results/results-20261220T182019776Z-contact.json) |
| Conversation | [Baseline](2026-12-20-incremental-enrichment/conversation-enrichment/Results/results-20261220T181320339Z-conversation.json) | [Final](2026-12-20-incremental-enrichment/conversation-enrichment/Results/results-20261220T182042655Z-conversation.json) |
| Event | [Baseline](2026-12-20-incremental-enrichment/event-enrichment/Results/results-20261220T181323380Z-event.json) | [Final](2026-12-20-incremental-enrichment/event-enrichment/Results/results-20261220T182047240Z-event.json) |

The final evaluator binary was built just before the implementation commit, so its build version still names the base commit. We verified both sets of embedded instructions against their respective commits and checked the database hashes.

## Limitations

One pass per case cannot establish how often the model will preserve every detail. Full replacement still permits a future omission to erase data. These cases simulate missing evidence and do not exercise the cleanup job or web search.

Earlier contact-only trials with GPT-6 Luna and GPT-6.3 Astra also preserved unchanged summaries and made a targeted Zürich-to-Bern correction. Those trials used different prompts and did not cover all three agents.
