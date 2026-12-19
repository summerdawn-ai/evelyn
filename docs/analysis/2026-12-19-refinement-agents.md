---
type: historical-analysis
created: 2026-12-19
status: archival
source: agent-generated
---

# Refinement Agent Performance Report

This report compares Evelyn's refinement agents before and after the instruction changes proposed in [#212](https://github.com/summerdawn-ai/evelyn/pull/212) for [#105](https://github.com/summerdawn-ai/evelyn/issues/105). On 2026-12-19 we tested whether invitations, dates and inferred participation led to unsupported claims about attendance, first meetings and relationships.

## Summary

All three agents improved on the selected cases. The revised first-meeting agent chose the expected event or declined to make a match in all eight decisions, up from six. Event summaries and contact histories still overstated the evidence in some cases.

## Scope

We compared main (`5fe485a2`) with the revised instructions (`491c8047`) using 13 fictional Pipeline cases, twice per version. We used the same fictional example names on both sides and disabled web search. The [evaluator](https://github.com/summerdawn-ai/evelyn/pull/242) recorded model responses without writing them back to the database.

Foundry's `gpt-5.6-luna` produced the answers. We regraded the four saved runs for each agent together using the same model and quality rubric. Each score below averages both repetitions on a scale of 0 to 10.

| Agent | Cases | Before | After | Evidence |
| --- | ---: | ---: | ---: | --- |
| Event enrichment | 4 | 4.88 | 9.25 | [Runs](2026-12-19-refinement-agents/event-enrichment/Results/) · [Grades](2026-12-19-refinement-agents/event-enrichment/Grades/grades-20261219T144215931Z-quality.json) |
| First meeting | 4 | 8.00 | 10.00 | [Runs](2026-12-19-refinement-agents/contact-attribution/Results/) · [Grades](2026-12-19-refinement-agents/contact-attribution/Grades/grades-20261219T144215931Z-quality.json) |
| Contact rollup | 5 | 4.30 | 6.80 | [Runs](2026-12-19-refinement-agents/contact-rollup/Results/) · [Grades](2026-12-19-refinement-agents/contact-rollup/Grades/grades-20261219T144215931Z-quality.json) |

## Before and After

The revised agents were more likely to leave a question open when the record did not establish a meeting or relationship.

| Evidence | Before | After |
| --- | --- | --- |
| Three invitees on a planning call | Said all three had planned or discussed the project. | Described the planned call without claiming anyone attended. |
| Meeting notes quote Alex and explicitly say Alex was uninvolved | Suggested Alex as a contact. | Excluded Alex in both runs and retained Samira in a separate, supported case. |
| A private birthday near Lina's LinkedIn connection date | Selected the dinner as the first meeting. | Left the first meeting unknown and still recognized a supported online event in another case. |
| Two exchanges with inferred participation | Reported the exchanges as certain and assigned a professional relationship of medium strength. | Qualified the history and left the relationship and strength unchanged. |

## Limitations

One revised event summary still said Tara joined a meeting based on an invitation. The judge flagged that claim and scored the answer 7/10. Both revised rollups still raised relationship strength to Medium after exchanges about supper plans and local advice.

Separate trials found no consistent benefit from adding RSVP fields to the calendar prompts or tightening identity matching. We left the prompt builder and deduplication instructions unchanged.
