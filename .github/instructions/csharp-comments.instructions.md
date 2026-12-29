---
description: "Use when writing or editing C# code and XML documentation or inline comments matter."
applyTo: "**/*.cs"
---

# C# Comments

## General

- DO keep all comments accurate, concise, and non-redundant.
- DO update comments whenever the behavior they describe changes.
- DO NOT leave comments describing old behavior after a refactor.

## XML Documentation Comments

- DO add XML summary tags to public types, public members, and public enum members in production code.
- DO add XML summary tags to non-public members when they are especially central, reused, non-obvious, or implement substantial domain logic.
- DO answer "What does this member do?" in the first sentence of the summary. Describe the operation and its result before discussing constraints, exceptions, special cases, or implementation details.
- DO use multi-line XML doc tags for longer text elements such as `<summary>`, `<remarks>`, and `<example>`. Use `<param>`, `<returns>`, and `<exception>` tags without a line break immediately after the opening tag or immediately before the closing tag.
- DO follow standard wording conventions in summary text:
  - Data/model types: **Represents ...**
  - Enums and enum members: **Specifies ...** or **Indicates ...**
  - Mutable properties: **Gets or sets the ...**
  - Read-only properties: **Gets the ...**
  - Methods and behavioral types: a concise verb that matches their role (e.g. *Computes ...*, *Fetches ...*, *Determines whether ...*)
- DO use third-person, present tense, complete sentences that describe purpose rather than implementation. Avoid repeating the member name or obvious type information.
- DO add `<param>` and `<returns>` when they add meaningful value. Avoid documenting parameters on non-public members unless especially useful; avoid documenting exceptions unless they are particularly relevant to callers.
- DO use `<remarks>` when the summary alone is not enough to explain important behavior, constraints, ordering, side effects, or multi-step protocols. Keep the summary concise and put the extra operational detail into remarks.
- DO NOT duplicate inherited documentation. Prefer automatic inheritance where available; use `<inheritdoc>` only when required by build warnings or tooling.

## Inline Comments

- DO explain what each non-obvious code block does in plain English. If the reason is unclear from the code, explain why the step is necessary.
- DO explain the condition and intended outcome of non-obvious branches. A reader should understand when something happens and what happens without deciphering the condition.
- DO write complete sentences that describe the code immediately following the comment.
- DO use comments to structure longer methods into logical steps. A reader should be able to follow the overall algorithm by reading the comments alone.
- DO NOT substitute background information, implementation history, unrelated callers, or speculative rationale for an explanation of the code.
- DO NOT comment trivial or self-explanatory statements.
- DO review every added or modified comment against the code it describes. Check for accuracy, relevance, completeness, and consistency with surrounding comments.
