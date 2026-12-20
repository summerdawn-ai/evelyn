# Agent Instructions

## Working Style

- When you get a task, DO be diligent about it and do a build, run tests, get a code review etc. if appropriate.
- DO NOT, however, start making additional changes that are outside the scope of the task because of unrelated code review feedback or because
  the change inadvertently breaks all test cases. Instead, DO stop and ask for guidance, UNLESS you were explicitly instructed to keep going.
  The scope of your work should be proportional to the scope of the given task - if it grows, ask if that is intended.
- DO NOT attempt to fix a substantial bug or regression without investigating first. Reproduce the problem, inspect the current implementation, compare with the last known-good behavior or prior version when possible, and isolate the likely cause before changing code. Do not jump straight to speculative fixes.
- DO read the existing implementation before changing it. Prefer the smallest change that fits the current design, conventions, and responsibilities instead of rewriting or redesigning the area prematurely.
- When the user asks how you would change something, what you think, or what you recommend, DO stay in discussion mode and do not modify files unless the user explicitly asks you to implement the change.
- DO prefer the simplest change that fits the existing design. Do not introduce new helpers, abstractions, or utility types unless they are clearly justified by reuse or complexity.

## Planning and Communication

- DO confirm the goal, non-goals, done criteria, constraints, and validation checks before implementing a medium or large feature. Do not start coding until that is clear.
- DO propose a concise implementation checklist after architecture discussion and before implementation. Recommend continuing in a fresh chat, or explicitly confirm staying in the current chat.

## Architecture

- DO start small and compose. A type should own one primary responsibility and one main reason to change. Prefer extracting collaborators early instead of letting orchestration, transport, mapping, formatting, validation, and persistence logic accumulate in one type.
- DO use file size as a review trigger, not as the rule itself. If a production type grows beyond roughly 300 lines, re-examine whether it is still one coherent thing and be able to justify keeping it together. Files above 500 lines should be rare and should have a clear cohesion argument.
- DO consult `docs/DECISIONS.md` before making significant changes, to understand durable repository-specific decisions.

## Documentation

- DO update documentation when explicitly requested or when a change makes a documented contract, usage instruction or architectural description materially inaccurate.
- DO keep documentation changes within scope. Checking related documents does not require editing them. Report unrelated inaccuracies separately.
- DO maintain a repository overview in the root `README.md` and a separate `README.md` for each project, package or equivalent unit under `src`.
- DO record consequential, durable design choices with non-obvious rationale in `docs/DECISIONS.md`. Omit routine implementation details and development history.

## Validation and Formatting

- DO follow the code style preferences and rules defined in [.editorconfig](.editorconfig).
- DO run `dotnet build` and fix any reported code style (and other) warnings.
- DO run `dotnet format` with `--include` scoped to changed C# files after the build succeeds and before submitting your changes, but treat it as necessary but not sufficient, and keep following the scoped instructions below to ensure full style compliance.

## GitHub

- When creating an issue, DO follow the [issue template](.github/issue_template.md), set the issue type, apply the appropriate `area:` label and set Priority and Status in the Evelyn project.
- When creating a pull request, DO follow the [pull request template](.github/pull_request_template.md), assign it to the responsible person and apply the appropriate [release notes label](.github/release.yml). DO NOT use `area:` labels on pull requests.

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
