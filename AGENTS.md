# Agent Instructions

## General

- When the user asks for an opinion or recommendation, DO NOT implement the proposed change unless requested.
- DO discuss consequential architectural choices with the user before implementation when multiple viable approaches have materially different trade-offs and the user has not already expressed a preference.
- DO keep changes proportional to the requested task. Explicitly disclose incidental bug fixes, refactoring, and documentation changes, and explain why they were necessary.
- DO NOT attempt to fix a substantial bug or regression without investigating first. Reproduce the problem, inspect the current implementation, compare with the last known-good behavior or prior version when possible, and isolate the likely cause before changing code. Do not jump straight to speculative fixes.

## Architecture

- DO consult `docs/DECISIONS.md` before making significant changes, to understand durable repository-specific decisions.
- DO read the existing implementation before changing it. Prefer the smallest change that fits the current design, conventions, and responsibilities instead of rewriting or redesigning the area prematurely.
- DO check how the repository handles comparable functionality before introducing a different approach. Explain intentional deviations.
- DO prefer the simplest change that fits the existing design. Do not introduce new helpers, abstractions, or utility types unless they are clearly justified by reuse or complexity.
- DO start small and compose. A type should own one primary responsibility and one main reason to change. Prefer extracting collaborators early instead of letting orchestration, transport, mapping, formatting, validation, and persistence logic accumulate in one type.
- DO use file size as a review trigger, not as the rule itself. If a production type grows beyond roughly 300 lines, re-examine whether it is still one coherent thing and be able to justify keeping it together. Files above 500 lines should be rare and should have a clear cohesion argument.

## Documentation

- DO update documentation when explicitly requested or when a change makes a documented contract, usage instruction or architectural description materially inaccurate.
- DO keep documentation changes within scope. Checking related documents does not require editing them. Report unrelated inaccuracies separately.
- DO preserve existing wording and structure wherever possible. Match the surrounding documentation's level of detail and specificity.
- DO use only straight ASCII quotes (`"` and `'`) and apostrophes (`'`) in comments, documentation, and sample data. Never use curly quotes or substitute backticks, accent marks, or prime symbols for apostrophes.
- DO maintain a repository overview in the root `README.md` and a separate `README.md` for each project, package or equivalent unit under `src`.
- DO record consequential, durable design choices with non-obvious rationale in `docs/DECISIONS.md`. Omit routine implementation details and development history.

## Validation and Formatting

- DO follow the code style preferences and rules defined in [.editorconfig](.editorconfig).
- DO run `dotnet build` and fix any reported code style (and other) warnings.
- DO run `dotnet format` with `--include` scoped to changed C# files after the build succeeds and before submitting your changes, but treat it as necessary but not sufficient, and keep following the scoped instructions below to ensure full style compliance.
- DO run appropriate automated tests for the changed behavior.
- DO review the complete diff before finishing. Check comments, documentation, unintended changes, and compliance with the applicable instructions.
- DO distinguish automated test results, live verification, and unverified assumptions when reporting results.

## Commits

- DO separate independent concerns into individual commits wherever practical. When unrelated work arises during development, suggest handling it in a separate worktree and pull request.
- DO follow the repository's established commit style. Use present tense and start with a concise, imperative subject on its own line without a trailing period.
- DO use the subject alone for small, self-explanatory changes. For larger changes, leave a blank line after the subject and describe what changes, why it matters, and how it affects users. Explain important decisions and trade-offs that are hard to infer from the diff.
- DO prefer short paragraphs separated by blank lines over bullet lists.
- DO NOT insert line breaks to meet a character limit. Let the editor or Git UI wrap each paragraph for display.

## Issues and Pull Requests

- When creating an issue, DO follow the [issue template](.github/issue_template.md), set the issue type and apply the appropriate `area:` label.
- DO estimate size using the field descriptions and set both size and priority as GitHub issue fields. Clarify priority with the user during discussion if unclear.
- When creating a pull request, DO follow the [pull request template](.github/pull_request_template.md), assign it to the responsible person and apply the appropriate [release notes label](.github/release.yml). DO NOT use `area:` labels on pull requests.
- DO verify the saved title, description, labels, assignees, and applicable issue fields after creating or updating an issue or pull request.

## Scoped Rules

Read the instructions in these files if, based on the description, they are relevant to the current task.

| File | Description | `applyTo` |
| --- | --- | --- |
| [.github/instructions/csharp-style.instructions.md](.github/instructions/csharp-style.instructions.md) | Use when writing or editing C# code and C# style guidance matters. | `**/*.cs` |
| [.github/instructions/csharp-comments.instructions.md](.github/instructions/csharp-comments.instructions.md) | Use when writing or editing C# code and XML documentation or inline comments matter. | `**/*.cs` |
| [.github/instructions/csharp-types.instructions.md](.github/instructions/csharp-types.instructions.md) | Use when creating, moving, renaming, or refactoring C# types, files, and folders, or deciding member visibility. | `**/*.cs` |
| [.github/instructions/dependency-injection.instructions.md](.github/instructions/dependency-injection.instructions.md) | Use when composing services, registering dependencies, or wiring configuration in C# code. | `**/*.cs` |
| [.github/instructions/logging.instructions.md](.github/instructions/logging.instructions.md) | Use when adding or adjusting logging in code. | `**/*.cs` |
| [.github/instructions/tests.instructions.md](.github/instructions/tests.instructions.md) | Use when writing or changing automated tests. | `tests/**/*.cs` |
| [.github/instructions/markdown.instructions.md](.github/instructions/markdown.instructions.md) | Use when writing or editing Markdown files. | `**/*.md` |
| [.github/instructions/tooling.instructions.md](.github/instructions/tooling.instructions.md) | Use when running shell commands or local tools from the agent. | - |
| [.github/instructions/custom.instructions.md](.github/instructions/custom.instructions.md) | Use always because it contains repository-specific items for this repository. | - |
