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

- DO use inline comments for code blocks to explain *intent*, *rationale*, invariants, and non-obvious protocol decisions, not to restate what the code already says clearly. If a reader could reasonably ask what a block is doing, why it is there, why it is safe, or why it happens in that order, add a comment above that block.
- DO break longer methods into commented phases, especially in service, builder, orchestration, or heuristic-heavy code.
- DO NOT add comments that simply repeat the method name or the type of statement being executed.
- DO judge whether code is commented appropriately by the comment density, but do not treat it as a quota. For non-trivial production files, roughly 10 percent comment lines is a useful floor, and longer methods should usually have some comment guidance at least every 10 or so lines of non-obvious code.
