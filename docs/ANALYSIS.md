# Analysis

This document contains an index of historical investigations made during the course of Evelyn's development.

## Overview

Investigation details and evaluation artifacts live in [`docs/analysis`](analysis/). They record their scope and date; they are not current architecture specifications.

## Index

| Date | Analysis | Status | Summary |
| --- | --- | --- | --- |
| 2026-07-05 | [Query Agent Prompt Iteration Report](analysis/2026-07-05-query-agent-prompt-iteration-report.md) | Archival | Query-agent prompt evaluation, observed failures, improvements, and follow-up recommendations. |
| 2026-07-05 | [Query Agent Sample Queries](analysis/2026-07-05-query-agent-sample-queries.md) | Archival | Query set used for the prompt-iteration evaluation. |
| 2026-12-19 | [Assistant Agent Performance Report](analysis/2026-12-19-assistant-agent.md) | Archival | Answer quality and tool use for unsaved notes, referrals and employment questions. |
| 2026-12-19 | [Refinement Agent Performance Report](analysis/2026-12-19-refinement-agents.md) | Archival | How refinement agents interpret invitations, infer first meetings and update relationship histories. |
| 2026-12-20 | [Enrichment After Raw Data Cleanup](analysis/2026-12-20-incremental-enrichment.md) | Archival | How saved profiles, conversations and events change when source records are missing or superseded. |
| 2026-12-20 | [Contact Rollup With Partial History](analysis/2026-12-20-contact-rollup.md) | Archival | How recent and full reviews preserve a relationship history, correct a venue and incorporate a new project. |
| 2026-12-27 | [Dashboard Conversations with Live Federation](analysis/2026-12-27-dashboard-federation.md) | Archival | Comparing two mobile chats with a multi-turn evaluation that called Nathan’s and Lea’s agents. |
| 2026-12-29 | [Dashboard Packaging and Startup](analysis/2026-12-29-dashboard.md) | Archival | Single-file size, browser startup, cache upgrades and macOS cross-publishing with an embedded TypeScript dashboard. |

## Format

Add each report to the [index](#index) in the same commit as the report.

Start each report with the archival metadata used in the [query agent report](analysis/2026-07-05-query-agent-prompt-iteration-report.md) and a descriptive title. In the opening paragraph, name the component, the question you investigated, the date and the related issue or pull request.

- **Summary** — State the main finding and the decision it supports.
- **Scope** — Identify the versions, data, cases and evaluation method. For model comparisons, include the model and number of runs.
- **Before and After** — Compare the same cases side by side. Show what changed in representative answers alongside the scores and any trade-offs.
- **Limitations** — Explain remaining failures and what the evidence cannot establish.

Adapt the sections to the investigation. Link to the evidence from the report. For agent comparisons, keep only the relevant baseline and final runs and their grades in a folder named after the report. Use the evaluator's original `Results/` and `Grades/` JSON files and check them for private data before committing.
