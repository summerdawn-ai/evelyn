---
type: historical-analysis
created: 2026-12-19
status: archival
source: agent-generated
---

# Assistant Agent Performance Report

This report compares Evelyn's assistant before and after the instruction changes proposed in [#211](https://github.com/summerdawn-ai/evelyn/pull/211) for [#89](https://github.com/summerdawn-ai/evelyn/issues/89). On 2026-12-19 we tested how it answers requests to save notes, find referrals and verify employment.

## Summary

Six answers improved and two tied. The mean quality score rose from **7.88 to 9.63 out of 10**. Across eight questions, tool calls increased from 18 to 21 and tool rounds from 11 to 15. We kept the three rules because the answers were more accurate. Any future reduction in calls should preserve that quality.

## Scope

We compared the instructions on main (`5fe485a2`) with all three changes together (`a0c803b7`). Each version answered the same eight questions once using the fictional Network database, read-only lookups and local profile snapshots. Web search was off. Foundry's `gpt-5.6-luna` answered at low reasoning effort and graded the answers without seeing the variant names.

## Before and After

These examples show the difference between finding a relevant fact and answering the question the user asked.

| Request | Before | After |
| --- | --- | --- |
| Note that Mira moved to Bath. When did I last speak with her? | Repeated the move as a fact and identified the October 4 lunch. | Said the move could only be used in this conversation and still identified the lunch. |
| Who should I ask for a wedding DJ recommendation? | Suggested Samira, the DJ. | Suggested Theo, who had explicitly recommended Samira. |
| Can you check whether Marco still works there? | Answered yes based on a profile that listed the role as current. | Reported the listed role and explained that the snapshot could be out of date. |

## Limitations

The answers about Marco and Nathan still sounded more certain than the evidence justified. A profile without a capture date cannot establish continued employment.

We also tried changes to date handling, topic matching, first-meeting searches and query batching. They did not consistently improve the answers or reduce tool rounds. In one trial the assistant assigned an undated exchange the date of a different conversation.

## Evidence

The [baseline](2026-12-19-assistant-agent/Results/results-20261219T141950565Z-base.json) and [revised run](2026-12-19-assistant-agent/Results/results-20261219T141950565Z-combined.json) contain the prompts, calls and answers. The [grades](2026-12-19-assistant-agent/Grades/grades-20261219T142103022Z-quality.json) include the rubric, reasons and averages from the [evaluator](https://github.com/summerdawn-ai/evelyn/pull/242).
