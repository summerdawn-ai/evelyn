---
description: "Use when writing or editing Markdown files."
applyTo: "**/*.md"
---

# Markdown

Read the document in context before drafting. Match its audience, purpose, hierarchy and level of detail.

## Writing and Structure

- DO keep edits focused on what the reader needs. Avoid implementation narration, assumed background knowledge and unnecessary sections or emphasis.
- DO keep each explanation in the document that owns it. Link to existing explanations and authoritative setup guides to avoid duplication.
- DO use Title Case for headings, e.g. `Planning and Communication`.
- DO prefer a short introduction after `#` and `##` headings before subsections. Skip it if it would only restate the heading or announce what follows.
- DO check accuracy, audience fit, examples and links before finishing. Remove unnecessary detail and repetition.

## README Files

Use the following section order where applicable. Include only the sections that help the reader.

- **Repository README** — Overview, Features or Purpose, Repository Structure, Getting Started or Development, Configuration, Usage or Running, and related documentation or reference sections.
- **Project README** — Overview, Architecture or Structure, Configuration, Usage or Running, Dependencies, and Development.

## Design Decisions

- DO append each decision as the final row of `docs/DECISIONS.md`. Never modify or reorder historical rows. Verify the diff and file tail after editing.
- DO use the columns `Date`, `Area`, `Subarea` and `Decision and Notes`. Leave `Subarea` blank when it adds no useful distinction.
- DO state the choice and why in one or two short sentences. Mention a rejected alternative only when it clarifies the trade-off.
